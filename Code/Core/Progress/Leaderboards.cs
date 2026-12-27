#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Progress;

/// <summary>Whose results a leaderboard shows.</summary>
public enum BoardScope
{
	/// <summary>Everyone.</summary>
	World,

	/// <summary>Results from the local player's country.</summary>
	Country,

	/// <summary>The local player's friends.</summary>
	Friends,
}

/// <summary>The time a leaderboard covers.</summary>
public enum BoardPeriod
{
	/// <summary>The backend's current week.</summary>
	Week,

	/// <summary>Everything ever sent.</summary>
	AllTime,
}

/// <summary>One column of a leaderboard: a stat of its own, because the service can only rank by a single stat.</summary>
/// <param name="RulesId">The rule set, or null for the total over all of them.</param>
/// <param name="Stat">Stat name on the service.</param>
/// <param name="Minimum">The lowest value that is possible; anything below was not played and is not shown.</param>
public sealed record BoardColumn( string? RulesId, string Stat, int Minimum );

/// <summary>A leaderboard: what it ranks, with a column per rule set. Any column can be the one that ranks.</summary>
/// <param name="Id">Id, also in its tokens <c>records.board.&lt;id&gt;</c>.</param>
/// <param name="FewestFirst">True when a player's lowest single value ranks, lowest first; else the sum, highest first.</param>
/// <param name="Columns">The columns; the first one ranks unless the player picks another.</param>
public sealed record Leaderboard( string Id, bool FewestFirst, IReadOnlyList<BoardColumn> Columns );

/// <summary>A result as the service returns it.</summary>
public readonly record struct BoardEntry( long SteamId, string Name, string Country, long Rank, double Value );

/// <summary>One player in a finished table. <paramref name="Values"/> has one value per column, null where the player has none.</summary>
public sealed record BoardRow( long Rank, long SteamId, string Name, string Country, bool Mine, IReadOnlyList<long?> Values );

/// <summary>The leaderboards of the game, and how the answers of the service become a table (ADR-0041).</summary>
public static class Leaderboards
{
	/// <summary>The map that the fewest-shots board counts: the size of the grid changes how many shots a win takes.</summary>
	public const string BestShotsMap = "open_sea";

	/// <summary>All leaderboards in menu order.</summary>
	public static IReadOnlyList<Leaderboard> All { get; } = new[]
	{
		Totals( "online_wins", MatchMode.Online, StatKeys.GamesWon ),
		new Leaderboard( "fewest_shots", true, RuleSetPresets.All().Where( r => !r.FleetOrders )
			.Select( r => new BoardColumn( r.Id, BestShotsKey( MatchMode.Online, r.Id ), r.Fleet.Sum( e => e.Class.Length * e.Count ) ) ).ToArray() ),
		Totals( "ships_sunk", MatchMode.Online, StatKeys.ShipsSunk ),
		Totals( "hard_wins", MatchMode.VsAiHard, StatKeys.GamesWon ),
	};

	/// <summary>The stat behind the fewest shots of a mode and rule set.</summary>
	public static string BestShotsKey( MatchMode mode, string rulesId ) => StatKeys.RulesKey( mode, rulesId, StatKeys.BestShots + "." + BestShotsMap );

	/// <summary>
	/// The players to show: the best <paramref name="max"/> by rank, plus <paramref name="me"/> when further down. Values below the
	/// column's minimum are left out and the ranks behind them move up.
	/// </summary>
	public static IReadOnlyList<BoardEntry> List( BoardColumn column, IEnumerable<BoardEntry> entries, long me, int max )
	{
		ArgumentNullException.ThrowIfNull( column );
		ArgumentNullException.ThrowIfNull( entries );
		var listed = new List<BoardEntry>();
		var hidden = 0;
		foreach ( var e in entries.DistinctBy( e => e.SteamId ).OrderBy( e => e.Rank ) )
		{
			if ( !IsPossible( column, e.Value ) )
			{
				hidden++;
			}
			else if ( listed.Count < max || e.SteamId == me )
			{
				listed.Add( e with { Rank = e.Rank - hidden } );
			}
		}

		return listed;
	}

	/// <summary>
	/// The table of <paramref name="listed"/>. <paramref name="answers"/> has what the service returned for each column of
	/// <paramref name="board"/>, in any order and with any other players in it.
	/// </summary>
	public static IReadOnlyList<BoardRow> Table( Leaderboard board, IReadOnlyList<BoardEntry> listed, IReadOnlyList<IEnumerable<BoardEntry>> answers, long me )
	{
		ArgumentNullException.ThrowIfNull( board );
		ArgumentNullException.ThrowIfNull( listed );
		ArgumentNullException.ThrowIfNull( answers );
		if ( answers.Count != board.Columns.Count )
		{
			throw new ArgumentException( "one answer per column is required", nameof( answers ) );
		}

		var values = board.Columns.Select( ( c, i ) => answers[i].Where( e => IsPossible( c, e.Value ) )
			.DistinctBy( e => e.SteamId ).ToDictionary( e => e.SteamId, e => (long)e.Value ) ).ToArray();
		return listed.Select( e => new BoardRow( e.Rank, e.SteamId, e.Name, e.Country, e.SteamId == me,
			values.Select( v => v.TryGetValue( e.SteamId, out var value ) ? value : (long?)null ).ToArray() ) ).ToArray();
	}

	private static bool IsPossible( BoardColumn column, double value ) => value >= column.Minimum && value < 1e15; // false for NaN too

	private static Leaderboard Totals( string id, MatchMode mode, string metric ) => new( id, false,
		RuleSetPresets.AllIds.Select( r => new BoardColumn( r, StatKeys.RulesKey( mode, r, metric ), 1 ) )
			.Prepend( new BoardColumn( null, StatKeys.Key( mode, metric ), 1 ) ).ToArray() );
}
