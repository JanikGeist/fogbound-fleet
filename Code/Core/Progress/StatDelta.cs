#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Progress;

/// <summary>One increment of a stat, to be added to the stat named <see cref="Key"/>.</summary>
/// <param name="Key">Stat name, from <see cref="StatKeys"/>.</param>
/// <param name="Amount">Amount to add; always positive.</param>
/// <param name="Single">
/// True for a value that stands on its own (<c>Stats.SetValue</c>) and is read back as the lowest or highest one, such as the shots a win took.
/// </param>
public readonly record struct StatIncrement( string Key, long Amount, bool Single = false );

/// <summary>
/// The increments one finished match adds to the stats of the local player. Empty for an unverified online result.
/// Accuracy is not sent: the service sums <see cref="StatKeys.Hits"/> and <see cref="StatKeys.ShotsFired"/>.
/// </summary>
public sealed class StatDelta
{
	private readonly StatIncrement[] _increments;

	private StatDelta( StatIncrement[] increments )
	{
		_increments = increments;
	}

	/// <summary>The non-zero increments, in a fixed order.</summary>
	public IReadOnlyList<StatIncrement> Increments => _increments;

	/// <summary>True when nothing is to be sent.</summary>
	public bool IsEmpty => _increments.Length == 0;

	/// <summary>The amount for a stat name, 0 when this delta does not touch it.</summary>
	public long Get( string key )
	{
		foreach ( var i in _increments )
		{
			if ( i.Key == key )
			{
				return i.Amount;
			}
		}

		return 0;
	}

	/// <summary>
	/// Computes the increments of a finished match. Every match adds games played, shots, hits and ships sunk. A win adds games won and the
	/// map win. A win by fleet destruction also adds the shots it took to win. All of it is sent a second time for the rule set, if it is a
	/// shipped one, together with play time, the longest hit streak and the shots of a win. Throws the errors of
	/// <see cref="MatchStats.From"/> for an unfinished or tampered record.
	/// </summary>
	public static StatDelta From( MatchOutcome outcome )
	{
		ArgumentNullException.ThrowIfNull( outcome );
		if ( !outcome.Counts )
		{
			return new StatDelta( Array.Empty<StatIncrement>() );
		}

		var stats = MatchStats.From( outcome.Record );
		var mine = stats.Seat( outcome.LocalSeat );
		var mode = outcome.Mode;

		var list = new List<StatIncrement>();
		Add( list, StatKeys.Key( mode, StatKeys.GamesPlayed ), 1 );
		Add( list, StatKeys.Key( mode, StatKeys.ShotsFired ), mine.ShotsFired );
		Add( list, StatKeys.Key( mode, StatKeys.Hits ), mine.Hits );
		Add( list, StatKeys.Key( mode, StatKeys.ShipsSunk ), mine.ShipsSunk );

		if ( outcome.LocalWon )
		{
			Add( list, StatKeys.Key( mode, StatKeys.GamesWon ), 1 );
			Add( list, StatKeys.MapWinKey( mode, outcome.MapId ), 1 );
			// With fleet orders one turn covers many cells, so these wins would not compare with the average.
			if ( stats.Reason == FinishReason.FleetDestroyed && !outcome.Record.Settings.Rules.FleetOrders )
			{
				Add( list, StatKeys.Key( mode, StatKeys.ShotsToWinSum ), mine.ShotsFired );
				Add( list, StatKeys.Key( mode, StatKeys.ShotsToWinCount ), 1 );
			}
		}

		AddRuleSet( list, outcome, stats );
		return new StatDelta( list.ToArray() );
	}

	/// <summary>Repeats the mode's increments for the rule set and adds the stats that only exist per rule set.</summary>
	private static void AddRuleSet( List<StatIncrement> list, MatchOutcome outcome, MatchStats stats )
	{
		var rules = outcome.Record.Settings.Rules;
		if ( !RuleSetPresets.AllIds.Contains( rules.Id ) )
		{
			return;
		}

		var prefix = StatKeys.ModeToken( outcome.Mode ) + ".";
		foreach ( var i in list.ToArray() )
		{
			list.Add( i with { Key = StatKeys.RulesKey( outcome.Mode, rules.Id, i.Key[prefix.Length..] ) } );
		}

		Add( list, StatKeys.RulesKey( outcome.Mode, rules.Id, StatKeys.Playtime ), outcome.Seconds );
		if ( rules.FleetOrders )
		{
			return; // one turn covers many cells, so shots and streaks would not compare
		}

		var mine = stats.Seat( outcome.LocalSeat );
		Add( list, StatKeys.RulesKey( outcome.Mode, rules.Id, StatKeys.HitStreak ), mine.LongestHitStreak, single: true );
		if ( outcome.LocalWon && stats.Reason == FinishReason.FleetDestroyed && outcome.Mode is MatchMode.Online or MatchMode.VsAiHard )
		{
			Add( list, StatKeys.RulesKey( outcome.Mode, rules.Id, StatKeys.BestShots + "." + outcome.MapId ), mine.ShotsFired, single: true );
		}
	}

	private static void Add( List<StatIncrement> list, string key, long amount, bool single = false )
	{
		if ( amount > 0 )
		{
			list.Add( new StatIncrement( key, amount, single ) );
		}
	}
}
