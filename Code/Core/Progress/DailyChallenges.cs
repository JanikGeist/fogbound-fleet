#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Progress;

/// <summary>What a daily challenge counts.</summary>
public enum ChallengeKind
{
	/// <summary>Matches won.</summary>
	Win,

	/// <summary>Matches fought to the end.</summary>
	Play,

	/// <summary>Enemy ships sunk, over the day's matches.</summary>
	SinkShips,

	/// <summary>Shots that hit, over the day's matches.</summary>
	LandHits,

	/// <summary>The longest run of hits within one match.</summary>
	HitStreak,

	/// <summary>Matches fought to the end on the map <see cref="ChallengeDef.Subject"/>.</summary>
	PlayMap,

	/// <summary>Matches fought to the end with the rule set <see cref="ChallengeDef.Subject"/>.</summary>
	PlayRules,
}

/// <summary>One daily challenge.</summary>
/// <param name="Kind">What it counts.</param>
/// <param name="Target">The count that completes it.</param>
/// <param name="Subject">The map or rule set id for <see cref="ChallengeKind.PlayMap"/> and <see cref="ChallengeKind.PlayRules"/>, otherwise null.</param>
public sealed record ChallengeDef( ChallengeKind Kind, int Target, string? Subject = null )
{
	/// <summary>Localization token of the challenge text.</summary>
	public string TextToken => Kind switch
	{
		ChallengeKind.Win => "challenges.win",
		ChallengeKind.Play => "challenges.play",
		ChallengeKind.SinkShips => "challenges.sink_ships",
		ChallengeKind.LandHits => "challenges.land_hits",
		ChallengeKind.HitStreak => "challenges.hit_streak",
		ChallengeKind.PlayMap => "challenges.play_map",
		_ => "challenges.play_rules",
	};

	/// <summary>Localization token of <see cref="Subject"/>, or null when the challenge has none.</summary>
	public string? SubjectToken => Kind switch
	{
		ChallengeKind.PlayMap => $"map.{Subject}.name",
		ChallengeKind.PlayRules => $"rules.{Subject}.name",
		_ => null,
	};

	/// <summary>The count after a finished match, from <paramref name="before"/>; never above <see cref="Target"/>.</summary>
	public int Advance( int before, MatchOutcome outcome, MatchStats stats )
	{
		var mine = stats.Seat( outcome.LocalSeat );
		// Surrendering must not be a quick way through a challenge; an opponent who gives up is not the player's fault.
		var fought = outcome.LocalWon || stats.Reason == FinishReason.FleetDestroyed;
		var after = Kind switch
		{
			ChallengeKind.Win => before + (outcome.LocalWon ? 1 : 0),
			ChallengeKind.Play => before + (fought ? 1 : 0),
			ChallengeKind.SinkShips => before + mine.ShipsSunk,
			ChallengeKind.LandHits => before + mine.Hits,
			ChallengeKind.HitStreak => Math.Max( before, mine.LongestHitStreak ),
			ChallengeKind.PlayMap => before + (fought && outcome.MapId == Subject ? 1 : 0),
			_ => before + (fought && outcome.Record.Settings.Rules.Id == Subject ? 1 : 0),
		};
		return Math.Clamp( after, 0, Target );
	}
}

/// <summary>The challenges of one account on one UTC day.</summary>
/// <param name="Day">The day as <c>yyyyMMdd</c>.</param>
/// <param name="AccountId">The Steam ID they belong to.</param>
/// <param name="Challenges">Exactly <see cref="DailyChallenges.PerDay"/> challenges; the index is the slot.</param>
public sealed record DailySet( string Day, long AccountId, IReadOnlyList<ChallengeDef> Challenges )
{
	/// <summary>Identifies the saved counts: another day or another account on the same PC starts at zero.</summary>
	public string Key => Day + "-" + AccountId.ToString( CultureInfo.InvariantCulture );
}

/// <summary>
/// The daily challenges: which three an account gets on a day, and how finished ones are written to the stats service. The choice
/// is worked out from the account and the UTC date, so it is the same on every PC and nothing has to be stored for it.
/// </summary>
public static class DailyChallenges
{
	/// <summary>Challenges per day.</summary>
	public const int PerDay = 3;

	/// <summary>Anchors one finished challenge pays. It counts for past days too, so never lower it after release (ADR-0047).</summary>
	public const int Reward = 15;

	/// <summary>
	/// The first day that pays anchors (<c>yyyyMMdd</c>). It limits what a modified client can claim, so set it to the release
	/// day before publishing and never move it afterwards.
	/// </summary>
	public const string FirstDay = "20261227";

	/// <summary>Prefix of the per-day stats: <c>daily.20261222</c>.</summary>
	public const string StatPrefix = "daily.";

	private const string DayFormat = "yyyyMMdd";

	// Each slot owns three decimal digits of the day's stat. The stat then says which challenges are done, not only how many, so
	// a second PC knows them too, and sending one twice cannot be mistaken for another one.
	private const long SlotRange = 1000;

	/// <summary>The day of a UTC time as <c>yyyyMMdd</c>.</summary>
	public static string DayOf( DateTime utc ) => utc.ToString( DayFormat, CultureInfo.InvariantCulture );

	/// <summary>Time from <paramref name="utc"/> until the next challenges.</summary>
	public static TimeSpan UntilNext( DateTime utc ) => utc.Date.AddDays( 1 ) - utc;

	/// <summary>
	/// The challenges of an account on the day of <paramref name="utc"/>. At most one asks for a certain map or rule set. Slots the
	/// player replaced that day (<see cref="ProgressState.Refresh"/>) hold one of the kinds that were not picked.
	/// </summary>
	public static DailySet For( long accountId, DateTime utc, ProgressState? progress = null )
	{
		var dayNumber = (ulong)(utc.Date - DateTime.UnixEpoch).Days;
		var rng = new DeterministicRng( unchecked((ulong)accountId), dayNumber );
		var maps = MapPresets.AllIds;
		var rules = RuleSetPresets.AllIds;
		var subject = rng.NextInt( maps.Count + rules.Count );
		var pool = new List<ChallengeDef>
		{
			new( ChallengeKind.Win, 1 ),
			new( ChallengeKind.Play, 2 ),
			new( ChallengeKind.SinkShips, 10 ),
			new( ChallengeKind.LandHits, 30 ),
			new( ChallengeKind.HitStreak, 3 ),
			subject < maps.Count
				? new( ChallengeKind.PlayMap, 1, maps[subject] )
				: new( ChallengeKind.PlayRules, 1, rules[subject - maps.Count] ),
		};

		var picked = new ChallengeDef[PerDay];
		for ( var slot = 0; slot < PerDay; slot++ )
		{
			var i = rng.NextInt( pool.Count );
			picked[slot] = pool[i];
			pool.RemoveAt( i );
		}

		var daily = new DailySet( DayOf( utc ), accountId, picked );
		if ( progress?.DailyKey != daily.Key )
		{
			return daily;
		}

		for ( var slot = 0; slot < PerDay; slot++ )
		{
			var i = rng.NextInt( pool.Count ); // always drawn, so a slot's replacement doesn't depend on the other slots
			if ( progress.DailyReplaced[slot] )
			{
				picked[slot] = pool[i];
			}

			pool.RemoveAt( i );
		}

		return daily;
	}

	/// <summary>The stat increment that records the challenge in <paramref name="slot"/> as finished.</summary>
	public static StatIncrement Completion( string day, int slot )
	{
		var amount = slot switch
		{
			0 => 1L,
			1 => SlotRange,
			2 => SlotRange * SlotRange,
			_ => throw new ArgumentOutOfRangeException( nameof( slot ) ),
		};
		return new StatIncrement( StatPrefix + day, amount );
	}

	/// <summary>
	/// Challenges of <paramref name="daily"/> that are finished on this PC but not confirmed, to be sent again. Only that one day:
	/// the counts come from a file the player can edit, and this keeps an edit from paying more than one day.
	/// </summary>
	public static IReadOnlyList<int> Unconfirmed( ProgressState local, DailySet daily, ServiceRecord confirmed )
	{
		var slots = new List<int>();
		for ( var slot = 0; slot < daily.Challenges.Count; slot++ )
		{
			if ( !confirmed.IsChallengeDone( daily.Day, slot ) && local.ChallengeCount( daily, slot, null ) >= daily.Challenges[slot].Target )
			{
				slots.Add( slot );
			}
		}

		return slots;
	}

	/// <summary>Whether the sum of a day's stat says that the challenge in <paramref name="slot"/> is finished.</summary>
	public static bool IsDone( double statSum, int slot )
	{
		if ( !(statSum >= 1 && statSum < 1e15) ) // also false for NaN
		{
			return false;
		}

		return (long)statSum / Completion( FirstDay, slot ).Amount % SlotRange > 0;
	}

	/// <summary>
	/// Reads the day from a stat name. False for any other stat, for something that is not a date, and for days before
	/// <see cref="FirstDay"/> or after <paramref name="today"/>: those never pay.
	/// </summary>
	public static bool TryGetPaidDay( string statName, DateTime today, out string day )
	{
		day = "";
		if ( !statName.StartsWith( StatPrefix, StringComparison.OrdinalIgnoreCase ) )
		{
			return false;
		}

		var text = statName.Substring( StatPrefix.Length );
		if ( !DateTime.TryParseExact( text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _ )
			|| string.CompareOrdinal( text, FirstDay ) < 0 || string.CompareOrdinal( text, DayOf( today ) ) > 0 )
		{
			return false;
		}

		day = text;
		return true;
	}
}

/// <summary>What one match did to one daily challenge.</summary>
/// <param name="Slot">The slot in <see cref="DailySet.Challenges"/>.</param>
/// <param name="Challenge">The challenge.</param>
/// <param name="Before">The count before the match.</param>
/// <param name="After">The count after the match.</param>
public sealed record ChallengeUpdate( int Slot, ChallengeDef Challenge, int Before, int After )
{
	/// <summary>True when the match brought it forward.</summary>
	public bool Moved => After > Before;

	/// <summary>True when the match finished it.</summary>
	public bool NewlyDone => Moved && After >= Challenge.Target;
}
