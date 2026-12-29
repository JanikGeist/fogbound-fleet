#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace Schiffe.Core.Progress;

/// <summary>
/// What the s&amp;box backend has confirmed about the local player: unlocked achievements and stat sums. This, never the file on the
/// PC, decides the anchor balance (ADR-0035). The balance is not stored anywhere: it is added up from sources that each have a
/// fixed maximum, so sending something twice or inventing it can never pay more than playing everything would.
/// </summary>
public sealed class ServiceRecord
{
	private readonly HashSet<string> _unlocked;
	private readonly Dictionary<string, double> _stats;
	private readonly Dictionary<string, int> _bought = new();
	private readonly int _extra;
	private readonly HashSet<string> _withheld = new();

	/// <summary>
	/// Creates a record from the ids of the unlocked achievements and the sum of every stat. <paramref name="extra"/> anchors come on top: those of a
	/// test balance (ADR-0057) or given by the author (ADR-0058). The backend knows nothing like them.
	/// </summary>
	public ServiceRecord( IEnumerable<string> unlocked, IEnumerable<KeyValuePair<string, double>> statSums, int extra = 0 )
	{
		_extra = extra;
		ArgumentNullException.ThrowIfNull( unlocked );
		ArgumentNullException.ThrowIfNull( statSums );
		_unlocked = new HashSet<string>( unlocked, StringComparer.OrdinalIgnoreCase );
		_stats = new Dictionary<string, double>( StringComparer.OrdinalIgnoreCase );
		foreach ( var (name, sum) in statSums )
		{
			_stats[name] = sum;
			if ( sum >= 1 && ShopCatalogue.TryGetPurchase( name, out var item, out var paid ) )
			{
				// Bought at two prices can only come from a purchase that seemed lost: the cheaper one counts.
				_bought[item] = _bought.TryGetValue( item, out var other ) ? Math.Min( other, paid ) : paid;
			}
		}
	}

	/// <summary>True when the backend has the achievement as unlocked.</summary>
	public bool IsUnlocked( string achievementId ) => _unlocked.Contains( achievementId );

	/// <summary>True when the backend has the challenge as finished.</summary>
	public bool IsChallengeDone( string day, int slot ) => DailyChallenges.IsDone( Sum( DailyChallenges.StatPrefix + day ), slot );

	/// <summary>True when the backend has the shop item as bought.</summary>
	public bool Owns( string itemId ) => _bought.ContainsKey( itemId );

	/// <summary>
	/// This record as it will be once <paramref name="purchases"/> have arrived (ADR-0050): they are owned and paid. What is owned already stays
	/// as it is.
	/// </summary>
	public ServiceRecord With( IEnumerable<ShopItem> purchases )
	{
		ArgumentNullException.ThrowIfNull( purchases );
		var stats = new Dictionary<string, double>( _stats, StringComparer.OrdinalIgnoreCase );
		foreach ( var item in purchases.Where( i => !Owns( i.Id ) ) )
		{
			stats[ShopCatalogue.Purchase( item ).Key] = 1;
		}

		return Copy( stats, _extra );
	}

	/// <summary>
	/// This record with what the author changed (<see cref="AccountChanges"/>): <paramref name="anchors"/> on top, items <paramref name="given"/> for nothing
	/// or <paramref name="withheld"/>, and more <paramref name="achievements"/>, which pay their anchors. A withheld item gives back its price.
	/// </summary>
	internal ServiceRecord WithGrants( int anchors, IEnumerable<string> given, IReadOnlyCollection<string> withheld, IEnumerable<string> achievements )
	{
		var record = new ServiceRecord( _unlocked.Concat( achievements ), _stats, _extra + anchors );
		record._withheld.UnionWith( withheld );
		foreach ( var id in given )
		{
			record._bought.TryAdd( id, 0 ); // one that was bought stays paid
		}

		foreach ( var id in record._withheld )
		{
			record._bought.Remove( id );
		}

		return record;
	}

	/// <summary>A copy with other stats, which keeps what was given and withheld.</summary>
	private ServiceRecord Copy( Dictionary<string, double> stats, int extra ) =>
		new ServiceRecord( _unlocked, stats ).WithGrants( extra, _bought.Where( b => b.Value == 0 ).Select( b => b.Key ), _withheld, Array.Empty<string>() );

	/// <summary>This record with <paramref name="anchors"/> more to spend, for a test balance.</summary>
	public ServiceRecord WithExtra( int anchors ) => Copy( _stats, _extra + anchors );

	/// <summary>This record with every achievement and shop item, and the same balance or more, for a test balance.</summary>
	public ServiceRecord WithEverything()
	{
		var all = With( ShopCatalogue.All );
		return new ServiceRecord( Achievements.All.Select( a => a.Id ), all._stats, _extra + ShopCatalogue.All.Where( i => !Owns( i.Id ) ).Sum( i => i.Price ) );
	}

	/// <summary>
	/// Which of the purchases this PC has sent are still on their way at <paramref name="utcNow"/>, in order. Left out: what has arrived, and what
	/// this record can't pay for or lacks the scheme for (bought on another PC meanwhile, or written into the file by hand).
	/// </summary>
	public IReadOnlyList<ShopItem> StillOpen( IEnumerable<string> sentIds, DateTime utcNow )
	{
		ArgumentNullException.ThrowIfNull( sentIds );
		var open = new List<ShopItem>();
		var after = this;
		foreach ( var id in sentIds )
		{
			if ( ShopCatalogue.Find( id ) is { } item && after.CanBuy( item, utcNow ) )
			{
				open.Add( item );
				after = after.With( new[] { item } );
			}
		}

		return open;
	}

	/// <summary>True when the item is not owned or withheld, the balance covers it, and the scheme an extra colour belongs to is owned.</summary>
	public bool CanBuy( ShopItem item, DateTime utcNow )
	{
		ArgumentNullException.ThrowIfNull( item );
		return !Owns( item.Id ) && !_withheld.Contains( item.Id ) && Balance( utcNow ) >= item.Price && (item.Parent is not { } parent || Owns( parent ));
	}

	/// <summary>Anchors from achievements.</summary>
	public int AchievementAnchors => Achievements.All.Where( a => IsUnlocked( a.Id ) ).Sum( a => a.Anchors );

	/// <summary>
	/// The anchor balance on the UTC day of <paramref name="utcNow"/>: everything earned minus what was paid for every bought item. Never
	/// below zero, and a player whose purchases exceed the income keeps them.
	/// </summary>
	public int Balance( DateTime utcNow )
	{
		var total = AchievementAnchors + _extra;
		foreach ( var (name, sum) in _stats )
		{
			if ( !DailyChallenges.TryGetPaidDay( name, utcNow, out _ ) )
			{
				continue;
			}

			for ( var slot = 0; slot < DailyChallenges.PerDay; slot++ )
			{
				total += DailyChallenges.IsDone( sum, slot ) ? DailyChallenges.Reward : 0;
			}
		}

		return (int)Math.Max( 0L, total - _bought.Values.Sum( paid => (long)paid ) );
	}

	/// <summary>
	/// The progress achievements are judged on: <paramref name="local"/> with everything that can earn something replaced by what
	/// the backend knows. What only matters on this PC (hints, today's counts) stays.
	/// </summary>
	public ProgressState ApplyTo( ProgressState local )
	{
		ArgumentNullException.ThrowIfNull( local );
		var state = local.Copy();
		state.UnlockedAchievements.Clear();
		state.UnlockedAchievements.UnionWith( Achievements.All.Where( a => IsUnlocked( a.Id ) ).Select( a => a.Id ) );
		state.WonMaps.Clear();
		state.WonRules.Clear();
		state.Wins.Clear();
		var sunk = 0.0;
		foreach ( var mode in Enum.GetValues<MatchMode>() )
		{
			sunk += Math.Max( 0, Sum( StatKeys.Key( mode, StatKeys.ShipsSunk ) ) );
			state.WonMaps.UnionWith( Rules.MapPresets.AllIds.Where( id => Sum( StatKeys.MapWinKey( mode, id ) ) >= 1 ) );
			state.WonRules.UnionWith( Rules.RuleSetPresets.AllIds.Where( id => Sum( StatKeys.RulesKey( mode, id, StatKeys.GamesWon ) ) >= 1 ) );
			state.Wins[StatKeys.ModeToken( mode )] = (long)Math.Clamp( Sum( StatKeys.Key( mode, StatKeys.GamesWon ) ), 0, 1e15 );
		}

		state.TotalShipsSunk = (long)Math.Min( sunk, 1e15 );
		return state;
	}

	/// <summary>The confirmed sum of a stat, 0 when there is none.</summary>
	public double Sum( string stat ) => _stats.TryGetValue( stat, out var sum ) && !double.IsNaN( sum ) ? sum : 0;
}

/// <summary>What one match pays: the achievements and challenges it finished. Paid once the backend has confirmed all of it.</summary>
/// <param name="AchievementIds">Ids of the newly unlocked achievements.</param>
/// <param name="Day">Day of the challenges, <c>yyyyMMdd</c>.</param>
/// <param name="Slots">Slots of the challenges the match finished.</param>
public sealed record Payout( IReadOnlyList<string> AchievementIds, string Day, IReadOnlyList<int> Slots )
{
	/// <summary>True when the match pays nothing.</summary>
	public bool IsEmpty => AchievementIds.Count == 0 && Slots.Count == 0;

	/// <summary>Anchors in total.</summary>
	public int Amount => Achievements.All.Where( a => AchievementIds.Contains( a.Id ) ).Sum( a => a.Anchors ) + Slots.Count * DailyChallenges.Reward;

	/// <summary>True when the backend has confirmed everything in it.</summary>
	public bool IsConfirmedBy( ServiceRecord record ) => AchievementIds.All( record.IsUnlocked ) && Slots.All( s => record.IsChallengeDone( Day, s ) );
}
