using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Schiffe.Core.Progress;
using ServiceBoards = Sandbox.Services.Leaderboards;

namespace Schiffe.Game;

/// <summary>A leaderboard as it is shown.</summary>
/// <param name="Sort">Index of the column that ranks.</param>
/// <param name="Period">The period shown, also when it was picked automatically.</param>
public sealed record BoardView( Leaderboard Board, BoardScope Scope, BoardPeriod Period, int Sort, IReadOnlyList<BoardRow> Rows );

/// <summary>
/// Reads the leaderboards and the player's best values from the s&amp;box backend. The service ranks by one stat at a time, so a table
/// takes one request for the ranking column and then one for each other column, asking for the same players (ADR-0041). Answers are kept
/// for a minute. Best values come from here too, because the lowest and highest value in <c>Services.Stats</c> are not reliable (ADR-0038).
/// Nothing here throws.
/// </summary>
public static class RecordBoards
{
	/// <summary>Players in a table, besides the local one.</summary>
	public const int MaxRows = 10;

	private const int SpareRows = 10; // impossible results are hidden, the next ones take their place
	private const int EnoughForAWeek = 5;
	private const float KeepSeconds = 60f;

	private static readonly Dictionary<string, (float At, IReadOnlyList<BoardEntry> Entries)> _answers = new();
	private static readonly Dictionary<MatchMode, IReadOnlyDictionary<string, double>> _bests = new();
	private static readonly Dictionary<string, double> _none = new();
	private static int _request;

	/// <summary>The table to show, or null while there is none. Stays while another one loads.</summary>
	public static BoardView Current { get; private set; }

	/// <summary>True while a table is on its way.</summary>
	public static bool Loading { get; private set; }

	/// <summary>Goes up whenever something here changes, for UI hashes.</summary>
	public static int Version { get; private set; }

	private static long Me => (long)Sandbox.Utility.Steam.SteamId;

	/// <summary>
	/// Loads a table into <see cref="Current"/>; a later call wins. Without a <paramref name="period"/> it shows this week, or all time
	/// while fewer than five players have a result this week.
	/// </summary>
	public static async Task Show( Leaderboard board, BoardScope scope, BoardPeriod? period, int sort )
	{
		var request = ++_request;
		Loading = true;
		Version++;

		var shown = period ?? BoardPeriod.Week;
		var listed = await List( board, scope, shown, sort );
		if ( period is null && listed.Count < EnoughForAWeek )
		{
			shown = BoardPeriod.AllTime;
			listed = await List( board, scope, shown, sort );
		}

		var players = listed.Select( e => e.SteamId ).ToArray();
		var answers = players.Length == 0
			? board.Columns.Select( _ => listed ).ToArray()
			: await All( board.Columns.Select( ( c, i ) => i == sort ? Task.FromResult( listed ) : Load( board, c, scope, shown, 1, players ) ) );
		if ( request != _request )
		{
			return;
		}

		Current = new BoardView( board, scope, shown, sort, Leaderboards.Table( board, listed, answers, Me ) );
		Loading = false;
		Version++;
	}

	/// <summary>The local player's best values in a mode by stat name, as far as they are known. <see cref="LoadBests"/> fetches them.</summary>
	public static IReadOnlyDictionary<string, double> Bests( MatchMode mode ) => _bests.TryGetValue( mode, out var bests ) ? bests : _none;

	/// <summary>Reads the best values of a mode: fewest shots of a win and longest hit streak, for every rule set that has them.</summary>
	public static async Task LoadBests( MatchMode mode )
	{
		var me = new[] { Me };
		var wanted = PlayerRecord.RulesWithBests.Select( id => (Stat: StatKeys.RulesKey( mode, id, StatKeys.HitStreak ), Lowest: false) ).ToList();
		if ( mode is MatchMode.Online or MatchMode.VsAiHard )
		{
			wanted.AddRange( PlayerRecord.RulesWithBests.Select( id => (Leaderboards.BestShotsKey( mode, id ), true) ) );
		}

		var found = await All( wanted.Select( w => Ask( w.Stat, BoardScope.World, BoardPeriod.AllTime, 1, me, b =>
		{
			if ( w.Lowest )
			{
				Lowest( b );
			}
			else
			{
				b.SetAggregationMax();
			}
		} ) ) );

		var bests = new Dictionary<string, double>();
		for ( var i = 0; i < wanted.Count; i++ )
		{
			foreach ( var e in found[i].Where( e => e.SteamId == me[0] ) )
			{
				bests[wanted[i].Stat] = e.Value;
			}
		}

		_bests[mode] = bests;
		Version++;
	}

	/// <summary>Runs requests at the same time (the sandbox has no <c>Task.WhenAll</c>). None of them throws.</summary>
	private static async Task<IReadOnlyList<BoardEntry>[]> All( IEnumerable<Task<IReadOnlyList<BoardEntry>>> requests )
	{
		var running = requests.ToArray(); // starts them all
		var answers = new IReadOnlyList<BoardEntry>[running.Length];
		for ( var i = 0; i < running.Length; i++ )
		{
			answers[i] = await running[i];
		}

		return answers;
	}

	private static async Task<IReadOnlyList<BoardEntry>> List( Leaderboard board, BoardScope scope, BoardPeriod period, int sort )
	{
		var column = board.Columns[sort];
		return Leaderboards.List( column, await Load( board, column, scope, period, MaxRows + SpareRows, new[] { Me } ), Me, MaxRows );
	}

	private static Task<IReadOnlyList<BoardEntry>> Load( Leaderboard board, BoardColumn column, BoardScope scope, BoardPeriod period, int max, long[] players ) =>
		Ask( column.Stat, scope, period, max, players, board.FewestFirst ? Lowest : null );

	private static void Lowest( ServiceBoards.Board2 board )
	{
		board.SetAggregationMin();
		board.SetSortAscending();
	}

	/// <summary>One request, or its answer from the last minute. A failed one gives no entries.</summary>
	private static async Task<IReadOnlyList<BoardEntry>> Ask( string stat, BoardScope scope, BoardPeriod period, int max, long[] players, Action<ServiceBoards.Board2> ranking )
	{
		var key = $"{stat}|{scope}|{period}|{max}|{string.Join( ",", players )}";
		if ( _answers.TryGetValue( key, out var known ) && RealTime.Now >= known.At && RealTime.Now - known.At < KeepSeconds )
		{
			return known.Entries;
		}

		try
		{
			var board = ServiceBoards.GetFromStat( stat );
			board.MaxEntries = max;
			board.IncludeSteamIds( players );
			ranking?.Invoke( board );
			if ( scope == BoardScope.Friends )
			{
				board.SetFriendsOnly( true );
			}
			else if ( scope == BoardScope.Country )
			{
				board.SetCountryAuto();
			}

			if ( period == BoardPeriod.Week )
			{
				board.FilterByWeek();
			}

			await board.Refresh( CancellationToken.None );
			IReadOnlyList<BoardEntry> entries = (board.Entries ?? Array.Empty<ServiceBoards.Board2.Entry>())
				.Select( e => new BoardEntry( e.SteamId, e.DisplayName ?? "", (e.CountryCode ?? "").ToUpperInvariant(), e.Rank, e.Value ) ).ToArray();
			if ( entries.Count > 0 )
			{
				_answers[key] = (RealTime.Now, entries); // an empty answer may be a failed one
			}

			return entries;
		}
		catch ( Exception e )
		{
			Log.Info( $"Records: {stat} could not be read ({e.Message})" );
			return Array.Empty<BoardEntry>();
		}
	}
}
