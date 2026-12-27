#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace Schiffe.Core.Progress;

/// <summary>
/// The persistent progress of the local player: what achievements are unlocked, on which maps and with which rule sets they have won, how often, how many
/// enemy ships they have sunk in total, today's challenge counts and which one-time hints they have acknowledged. The player can edit
/// the file, so nothing in it may pay anchors beyond today's challenges (<see cref="ServiceRecord"/>). A plain mutable POCO; <see cref="ProgressSerializer"/> stores it as versioned JSON.
/// <see cref="AchievementEvaluator"/> never changes the instance it is given: it works on a <see cref="Copy"/>.
/// </summary>
public sealed class ProgressState
{
	/// <summary>Version of the progress layout written by this build.</summary>
	public const int CurrentProgressVersion = 1;

	private long _totalShipsSunk;

	/// <summary>Enemy ships the local player has sunk over all counted matches. Never negative.</summary>
	public long TotalShipsSunk
	{
		get => _totalShipsSunk;
		set => _totalShipsSunk = Math.Max( 0, value );
	}

	private long _matchesPlayed;

	/// <summary>Counted matches the local player has finished on this PC, won or lost. Files from before it was kept give the wins.</summary>
	public long MatchesPlayed
	{
		get => Math.Max( _matchesPlayed, TotalWins );
		set => _matchesPlayed = Math.Max( 0, value );
	}

	/// <summary>Ids of the maps the local player has won on (from counted matches).</summary>
	public SortedSet<string> WonMaps { get; } = new( StringComparer.Ordinal );

	/// <summary>Counted matches the local player has won, by <see cref="StatKeys.ModeToken"/>. Read them through <see cref="WinsIn"/>.</summary>
	public SortedDictionary<string, long> Wins { get; } = new( StringComparer.Ordinal );

	/// <summary>Ids of the shipped rule sets the local player has won with (from counted matches).</summary>
	public SortedSet<string> WonRules { get; } = new( StringComparer.Ordinal );

	/// <summary>Counted wins in one mode.</summary>
	public long WinsIn( MatchMode mode ) => Wins.TryGetValue( StatKeys.ModeToken( mode ), out var wins ) ? wins : 0;

	/// <summary>Counted wins over all modes.</summary>
	public long TotalWins => Enum.GetValues<MatchMode>().Sum( WinsIn );

	/// <summary>Ids of the unlocked achievements, from <see cref="Achievements"/>.</summary>
	public SortedSet<string> UnlockedAchievements { get; } = new( StringComparer.Ordinal );

	/// <summary>Ids of the one-time hints the player has acknowledged (<see cref="Hints"/>); an acknowledged hint is never shown again.</summary>
	public SortedSet<string> SeenHints { get; } = new( StringComparer.Ordinal );

	/// <summary>Which day and account <see cref="DailyCounts"/> belong to (<see cref="DailySet.Key"/>); empty before the first challenge.</summary>
	public string DailyKey { get; set; } = "";

	/// <summary>Counts of the daily challenges, by slot. Read them through <see cref="ChallengeCount"/>.</summary>
	public int[] DailyCounts { get; } = new int[DailyChallenges.PerDay];

	/// <summary>Slots whose challenge the player replaced on the day of <see cref="DailyKey"/>. Any true: the day's refresh is used.</summary>
	public bool[] DailyReplaced { get; } = new bool[DailyChallenges.PerDay];

	/// <summary>
	/// How far a challenge of <paramref name="daily"/> is, from 0 to its target. Finished when the backend says so (perhaps on
	/// another PC); otherwise the count of this PC, which is 0 for another day or account.
	/// </summary>
	public int ChallengeCount( DailySet daily, int slot, ServiceRecord? confirmed )
	{
		var target = daily.Challenges[slot].Target;
		if ( confirmed?.IsChallengeDone( daily.Day, slot ) == true )
		{
			return target;
		}

		return DailyKey == daily.Key ? Math.Clamp( DailyCounts[slot], 0, target ) : 0;
	}

	/// <summary>Stores the count of a challenge; the first one of a new day or account clears the old counts.</summary>
	public void SetChallengeCount( DailySet daily, int slot, int count )
	{
		BeginDay( daily );
		DailyCounts[slot] = count;
	}

	/// <summary>True once the player has used the refresh of this day.</summary>
	public bool HasRefreshed( DailySet daily ) => DailyKey == daily.Key && DailyReplaced.Any( r => r );

	/// <summary>True when the refresh of the day is unused and a challenge has no progress yet.</summary>
	public bool CanRefresh( DailySet daily, ServiceRecord? confirmed ) =>
		!HasRefreshed( daily ) && Enumerable.Range( 0, DailyChallenges.PerDay ).Any( slot => ChallengeCount( daily, slot, confirmed ) == 0 );

	/// <summary>
	/// Replaces every challenge without progress, once a day. <see cref="DailyChallenges.For"/> then gives the new ones. It can't pay
	/// more: a day pays per slot, whatever the slot asked for. False when there is nothing to do.
	/// </summary>
	public bool Refresh( DailySet daily, ServiceRecord? confirmed )
	{
		if ( !CanRefresh( daily, confirmed ) )
		{
			return false;
		}

		BeginDay( daily );
		for ( var slot = 0; slot < DailyChallenges.PerDay; slot++ )
		{
			DailyReplaced[slot] = ChallengeCount( daily, slot, confirmed ) == 0;
		}

		return true;
	}

	private void BeginDay( DailySet daily )
	{
		if ( DailyKey != daily.Key )
		{
			DailyKey = daily.Key;
			Array.Clear( DailyCounts );
			Array.Clear( DailyReplaced );
		}
	}

	/// <summary>True once the player has acknowledged the hint <paramref name="hint"/>.</summary>
	public bool HasSeen( string hint ) => SeenHints.Contains( hint );

	/// <summary>Records that the player acknowledged <paramref name="hint"/>. False if it was already recorded (nothing to save).</summary>
	public bool MarkSeen( string hint )
	{
		ArgumentException.ThrowIfNullOrWhiteSpace( hint );
		return SeenHints.Add( hint );
	}

	/// <summary>A deep copy: the sets are new, so changing the copy never changes this instance.</summary>
	public ProgressState Copy()
	{
		var copy = new ProgressState { TotalShipsSunk = TotalShipsSunk, MatchesPlayed = MatchesPlayed, DailyKey = DailyKey };
		DailyCounts.CopyTo( copy.DailyCounts, 0 );
		DailyReplaced.CopyTo( copy.DailyReplaced, 0 );
		copy.WonMaps.UnionWith( WonMaps );
		copy.WonRules.UnionWith( WonRules );
		foreach ( var (mode, wins) in Wins )
		{
			copy.Wins[mode] = wins;
		}

		copy.UnlockedAchievements.UnionWith( UnlockedAchievements );
		copy.SeenHints.UnionWith( SeenHints );
		return copy;
	}
}

/// <summary>Ids of the one-time hints stored in <see cref="ProgressState.SeenHints"/>.</summary>
public static class Hints
{
	/// <summary>The controls hint of the placement phase.</summary>
	public const string PlacementControls = "controls.placement";

	/// <summary>The controls hint of the battle phase.</summary>
	public const string BattleControls = "controls.battle";

	/// <summary>The briefing before the first match with fleet orders.</summary>
	public const string FleetOrders = "orders.briefing";

	/// <summary>The offer of the Fleet Orders tutorial: seen once the player has finished or skipped it.</summary>
	public const string FleetOrdersTutorial = "orders.tutorial";
}
