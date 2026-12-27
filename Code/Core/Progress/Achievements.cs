#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Progress;

/// <summary>What an achievement rule can look at: the outcome, its stats and the progress state already updated with this match.</summary>
public sealed class AchievementContext
{
	/// <summary>Creates the context.</summary>
	public AchievementContext( MatchOutcome outcome, MatchStats stats, ProgressState progress )
	{
		Outcome = outcome;
		Stats = stats;
		Progress = progress;
	}

	/// <summary>The finished match.</summary>
	public MatchOutcome Outcome { get; }

	/// <summary>Statistics of the finished match.</summary>
	public MatchStats Stats { get; }

	/// <summary>The progress after this match was added (wins per map, sunk ships).</summary>
	public ProgressState Progress { get; }

	/// <summary>The local player's statistics.</summary>
	public SeatStats Local => Stats.Seat( Outcome.LocalSeat );

	/// <summary>The opponent's statistics.</summary>
	public SeatStats Opponent => Stats.Seat( 1 - Outcome.LocalSeat );

	/// <summary>True when the local player won.</summary>
	public bool Won => Outcome.LocalWon;

	/// <summary>True when the match was fought to the end: won, or lost with the whole fleet. The player giving up does not count.</summary>
	public bool Fought => Won || Outcome.Record.Reason == FinishReason.FleetDestroyed;

	/// <summary>True when the local player won by sinking the whole enemy fleet (not by a forfeit).</summary>
	public bool WonByFleet => Won && Outcome.Record.Reason == FinishReason.FleetDestroyed;

	/// <summary>Fleet cells of the local player still afloat at the end: every cell the opponent hit is gone.</summary>
	public int LocalCellsLeft
	{
		get
		{
			var cells = 0;
			foreach ( var entry in Outcome.Record.Settings.Rules.Fleet )
			{
				cells += entry.Class.Length * entry.Count;
			}

			return cells - Opponent.Hits;
		}
	}
}

/// <summary>One achievement: a stable id, two localization tokens (name and description) and the unlock rule.</summary>
/// <param name="Id">Stable id (also the key in the save file). Never rename one after release.</param>
/// <param name="NameToken">Localization token of the name.</param>
/// <param name="DescriptionToken">Localization token of the description.</param>
/// <param name="Anchors">Anchors it pays. Players' balances are added up from this, so never lower it after release.</param>
/// <param name="Unlocks">The rule: true when this match unlocks the achievement.</param>
public sealed record AchievementDef( string Id, string NameToken, string DescriptionToken, int Anchors, Func<AchievementContext, bool> Unlocks );

/// <summary>
/// The achievement catalogue. The rules, precisely:
/// <list type="bullet">
/// <item><description><b>first_win</b>: the local player wins a counted match (any reason).</description></item>
/// <item><description><b>perfect_admiral</b>: the local player wins by fleet destruction, has at least one hit, and none of their shots
/// missed after their first hit. Ship identity is not in the public record, so this is the match-wide version: a miss after the first
/// hit on any ship breaks it. It is stricter than the per-ship wording in the design.</description></item>
/// <item><description><b>close_call</b>: the local player wins by fleet destruction with exactly one fleet cell left.</description></item>
/// <item><description><b>lighthouse_keeper</b>: the local player has won on every map in <see cref="Schiffe.Core.Rules.MapPresets.AllIds"/>
/// (counting this match).</description></item>
/// <item><description><b>hard_win</b>: a win against the Hard AI.</description></item>
/// <item><description><b>online_win</b>: a win in a verified online match.</description></item>
/// <item><description><b>salvo_win</b>: a win in a match with the Salvo shot policy.</description></item>
/// <item><description><b>hundred_hulls</b>: the local player has sunk 100 enemy ships in total (counting this match).</description></item>
/// <item><description><b>first_match</b>: a match fought to the end, won or lost.</description></item>
/// <item><description><b>hit_streak</b>: <see cref="HitStreakTarget"/> hits in a row in one match.</description></item>
/// <item><description><b>ten_hulls</b>, <b>five_hundred_hulls</b>: like hundred_hulls, with other targets.</description></item>
/// <item><description><b>fleet_orders_win</b>: a win in a match with fleet orders.</description></item>
/// <item><description><b>all_rules</b>: a win with every rule set in <see cref="RuleSetPresets.AllIds"/>.</description></item>
/// <item><description><b>untouched</b>: a win by fleet destruction without losing a ship.</description></item>
/// <item><description><b>tutorial</b>: all lessons of the Fleet Orders tutorial are done. No match unlocks it: <see cref="ProgressReport.ForTutorial"/>.</description></item>
/// <item><description><b>ten_wins</b>, <b>fifty_wins</b>: wins in total. <b>hard_ten</b>, <b>online_ten</b>: ten wins in that mode.</description></item>
/// </list>
/// </summary>
public static class Achievements
{
	/// <summary>Id of the first win achievement.</summary>
	public const string FirstWinId = "first_win";

	/// <summary>Id of the Perfect Admiral achievement.</summary>
	public const string PerfectAdmiralId = "perfect_admiral";

	/// <summary>Id of the Close Call achievement.</summary>
	public const string CloseCallId = "close_call";

	/// <summary>Id of the Lighthouse Keeper achievement.</summary>
	public const string LighthouseKeeperId = "lighthouse_keeper";

	/// <summary>Id of the Hard AI win achievement.</summary>
	public const string HardWinId = "hard_win";

	/// <summary>Id of the verified online win achievement.</summary>
	public const string OnlineWinId = "online_win";

	/// <summary>Id of the Salvo win achievement.</summary>
	public const string SalvoWinId = "salvo_win";

	/// <summary>Id of the hundred sunk ships achievement.</summary>
	public const string HundredHullsId = "hundred_hulls";

	/// <summary>Ships to sink over all matches for <see cref="HundredHullsId"/>.</summary>
	public const long HundredHullsTarget = 100;

	/// <summary>Id of the achievement for the first match fought to the end.</summary>
	public const string FirstMatchId = "first_match";

	/// <summary>Id of the hit streak achievement.</summary>
	public const string HitStreakId = "hit_streak";

	/// <summary>Id of the ten sunk ships achievement.</summary>
	public const string TenHullsId = "ten_hulls";

	/// <summary>Id of the Fleet Orders win achievement.</summary>
	public const string FleetOrdersWinId = "fleet_orders_win";

	/// <summary>Id of the achievement for a win with every rule set.</summary>
	public const string AllRulesId = "all_rules";

	/// <summary>Id of the achievement for a win without losing a ship.</summary>
	public const string UntouchedId = "untouched";

	/// <summary>Id of the ten wins achievement.</summary>
	public const string TenWinsId = "ten_wins";

	/// <summary>Id of the fifty wins achievement.</summary>
	public const string FiftyWinsId = "fifty_wins";

	/// <summary>Id of the achievement for ten wins against the Hard AI.</summary>
	public const string HardTenId = "hard_ten";

	/// <summary>Id of the achievement for ten verified online wins.</summary>
	public const string OnlineTenId = "online_ten";

	/// <summary>Id of the five hundred sunk ships achievement.</summary>
	public const string FiveHundredHullsId = "five_hundred_hulls";

	/// <summary>Id of the achievement for the Fleet Orders tutorial.</summary>
	public const string TutorialId = "tutorial";

	/// <summary>Hits in a row for <see cref="HitStreakId"/>.</summary>
	public const int HitStreakTarget = 4;

	/// <summary>
	/// Every achievement, in display order: the ones a new player gets first, then the ones that take skill, then the long ones. What
	/// they pay sets how fast the shop opens up (ADR-0047).
	/// </summary>
	public static IReadOnlyList<AchievementDef> All { get; } = new[]
	{
		Def( TutorialId, 50, _ => false ), // the tutorial is not a counted match
		Def( FirstMatchId, 50, c => c.Fought ),
		Def( FirstWinId, 100, c => c.Won ),
		Def( HitStreakId, 50, c => c.Local.LongestHitStreak >= HitStreakTarget ),
		Def( TenHullsId, 75, c => c.Progress.TotalShipsSunk >= 10 ),
		Def( SalvoWinId, 100, c => c.Won && c.Outcome.Record.Settings.Rules.ShotPolicy.Kind == ShotPolicyKind.Salvo ),
		Def( FleetOrdersWinId, 100, c => c.Won && c.Outcome.Record.Settings.Rules.FleetOrders ),
		Def( HardWinId, 100, c => c.Won && c.Outcome.Mode == MatchMode.VsAiHard ),
		Def( OnlineWinId, 100, c => c.Won && c.Outcome.IsOnline ),
		Def( AllRulesId, 100, c => RuleSetPresets.AllIds.All( c.Progress.WonRules.Contains ) ),
		Def( LighthouseKeeperId, 150, c => c.Won && WonOnEveryMap( c.Progress ) ),
		Def( UntouchedId, 150, c => c.WonByFleet && c.Local.ShipsLost == 0 ),
		Def( CloseCallId, 150, c => c.WonByFleet && c.LocalCellsLeft == 1 ),
		Def( PerfectAdmiralId, 250, c => c.WonByFleet && c.Local.Hits > 0 && c.Local.MissesAfterFirstHit == 0 ),
		Def( TenWinsId, 100, c => c.Progress.TotalWins >= 10 ),
		Def( FiftyWinsId, 250, c => c.Progress.TotalWins >= 50 ),
		Def( HardTenId, 200, c => c.Progress.WinsIn( MatchMode.VsAiHard ) >= 10 ),
		Def( OnlineTenId, 200, c => c.Progress.WinsIn( MatchMode.Online ) >= 10 ),
		Def( HundredHullsId, 150, c => c.Progress.TotalShipsSunk >= HundredHullsTarget ),
		Def( FiveHundredHullsId, 300, c => c.Progress.TotalShipsSunk >= 500 ),
	};

	private static AchievementDef Def( string id, int anchors, Func<AchievementContext, bool> unlocks ) =>
		new( id, $"achievements.{id}.name", $"achievements.{id}.desc", anchors, unlocks );

	private static bool WonOnEveryMap( ProgressState progress )
	{
		foreach ( var id in MapPresets.AllIds )
		{
			if ( !progress.WonMaps.Contains( id ) )
			{
				return false;
			}
		}

		return true;
	}
}
