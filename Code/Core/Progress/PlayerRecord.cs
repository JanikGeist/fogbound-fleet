#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Progress;

/// <summary>The local player's numbers in one mode, for one rule set or in total. Null means there is nothing to show yet.</summary>
/// <param name="RulesId">The rule set, or null for the total.</param>
/// <param name="Played">Matches played.</param>
/// <param name="Won">Matches won.</param>
/// <param name="Accuracy">Hits per shot, 0 to 1.</param>
/// <param name="ShipsSunk">Enemy ships sunk.</param>
/// <param name="AverageShotsToWin">Average shots of the wins by fleet destruction.</param>
/// <param name="FewestShots">Fewest shots of such a win on <see cref="Leaderboards.BestShotsMap"/>.</param>
/// <param name="HitStreak">Longest run of hits in a match.</param>
/// <param name="Seconds">Time played.</param>
/// <param name="MapWins">Wins per map, in the order of <see cref="MapPresets.AllIds"/>.</param>
public sealed record RecordColumn( string? RulesId, long Played, long Won, double? Accuracy, long ShipsSunk, double? AverageShotsToWin,
	long? FewestShots, long? HitStreak, long Seconds, IReadOnlyList<long> MapWins )
{
	/// <summary>Wins per match, 0 to 1.</summary>
	public double? WinRate => Played > 0 ? Won / (double)Played : null;
}

/// <summary>
/// The service record: a player's numbers in one mode, the total first and then every shipped rule set. The total is read from the
/// mode's own stats, so it also has the matches from before the stats per rule set existed.
/// </summary>
public static class PlayerRecord
{
	/// <summary>The rule sets that have single best values: fleet orders cover many cells per turn, so they don't compare.</summary>
	public static IReadOnlyList<string> RulesWithBests { get; } = RuleSetPresets.All().Where( r => !r.FleetOrders ).Select( r => r.Id ).ToArray();

	/// <summary>The columns of a mode, from the confirmed <paramref name="sums"/> and the <paramref name="bests"/> read from the leaderboards, by stat name.</summary>
	public static IReadOnlyList<RecordColumn> Columns( MatchMode mode, ServiceRecord sums, IReadOnlyDictionary<string, double> bests )
	{
		ArgumentNullException.ThrowIfNull( sums );
		ArgumentNullException.ThrowIfNull( bests );
		var columns = RuleSetPresets.AllIds.Select( id => Column( id, m => StatKeys.RulesKey( mode, id, m ), sums, bests ) ).ToList();
		columns.Insert( 0, Column( null, m => StatKeys.Key( mode, m ), sums, bests ) with
		{
			HitStreak = columns.Max( c => c.HitStreak ),
			Seconds = columns.Sum( c => c.Seconds ),
		} );
		return columns;
	}

	private static RecordColumn Column( string? rulesId, Func<string, string> key, ServiceRecord sums, IReadOnlyDictionary<string, double> bests )
	{
		long Sum( string metric ) => (long)Math.Clamp( sums.Sum( key( metric ) ), 0, 1e15 );
		long? Best( string metric ) => bests.TryGetValue( key( metric ), out var v ) && v >= 1 && v < 1e15 ? (long)v : null;
		double? Ratio( string of, string per ) => Sum( per ) > 0 ? Sum( of ) / (double)Sum( per ) : null;

		return new RecordColumn( rulesId, Sum( StatKeys.GamesPlayed ), Sum( StatKeys.GamesWon ), Ratio( StatKeys.Hits, StatKeys.ShotsFired ), Sum( StatKeys.ShipsSunk ),
			Ratio( StatKeys.ShotsToWinSum, StatKeys.ShotsToWinCount ), Best( StatKeys.BestShots + "." + Leaderboards.BestShotsMap ), Best( StatKeys.HitStreak ),
			Sum( StatKeys.Playtime ), MapPresets.AllIds.Select( id => Sum( StatKeys.MapWins + "." + id ) ).ToArray() );
	}
}
