#nullable enable

using System;

namespace Schiffe.Core.Progress;

/// <summary>
/// Stat names for the s&amp;box Stats service. Every name starts with the mode token, so offline AI results and online
/// results are kept apart: <c>vs_ai_hard.games_won</c>, <c>online.hits</c>, <c>online.map_wins.atoll</c>. The same metrics exist once
/// more for every shipped rule set (<see cref="RulesKey"/>), because the service can't split a stat.
/// </summary>
public static class StatKeys
{
	/// <summary>Matches started and finished (wins and losses).</summary>
	public const string GamesPlayed = "games_played";

	/// <summary>Matches won.</summary>
	public const string GamesWon = "games_won";

	/// <summary>Shots fired by the local player. Accuracy is <see cref="Hits"/> divided by this.</summary>
	public const string ShotsFired = "shots_fired";

	/// <summary>Shots by the local player that hit or sank a ship.</summary>
	public const string Hits = "hits";

	/// <summary>Enemy ships sunk by the local player.</summary>
	public const string ShipsSunk = "ships_sunk";

	/// <summary>Sum of the shots the local player needed in the matches they won by fleet destruction.</summary>
	public const string ShotsToWinSum = "shots_to_win_sum";

	/// <summary>Number of matches won by fleet destruction (the divisor of <see cref="ShotsToWinSum"/>).</summary>
	public const string ShotsToWinCount = "shots_to_win_count";

	/// <summary>Prefix of the per-map win counters: <c>&lt;mode&gt;.map_wins.&lt;mapId&gt;</c>.</summary>
	public const string MapWins = "map_wins";

	/// <summary>Longest run of hits in a match, one value per match (rule sets without fleet orders).</summary>
	public const string HitStreak = "hit_streak";

	/// <summary>Seconds from the start of a match to its result.</summary>
	public const string Playtime = "playtime";

	/// <summary>Prefix of the shots each win by fleet destruction took, one value per win: <c>&lt;mode&gt;.&lt;rules&gt;.best_shots.&lt;mapId&gt;</c>.</summary>
	public const string BestShots = "best_shots";

	/// <summary>The stat-name token of a mode.</summary>
	public static string ModeToken( MatchMode mode ) => mode switch
	{
		MatchMode.VsAiEasy => "vs_ai_easy",
		MatchMode.VsAiNormal => "vs_ai_normal",
		MatchMode.VsAiHard => "vs_ai_hard",
		MatchMode.Online => "online",
		_ => throw new ArgumentOutOfRangeException( nameof( mode ) ),
	};

	/// <summary>A stat name for a metric in a mode, for example <c>online.games_won</c>.</summary>
	public static string Key( MatchMode mode, string metric ) => ModeToken( mode ) + "." + metric;

	/// <summary>The per-map win counter of a mode, for example <c>vs_ai_normal.map_wins.open_sea</c>.</summary>
	public static string MapWinKey( MatchMode mode, string mapId )
	{
		if ( string.IsNullOrWhiteSpace( mapId ) )
		{
			throw new ArgumentException( "a map id is required", nameof( mapId ) );
		}

		return Key( mode, MapWins + "." + mapId );
	}

	/// <summary>A stat name for a metric in a mode with one rule set, for example <c>online.salvo.games_won</c> (ADR-0041).</summary>
	public static string RulesKey( MatchMode mode, string rulesId, string metric )
	{
		if ( string.IsNullOrWhiteSpace( rulesId ) )
		{
			throw new ArgumentException( "a rule set id is required", nameof( rulesId ) );
		}

		return Key( mode, rulesId + "." + metric );
	}
}
