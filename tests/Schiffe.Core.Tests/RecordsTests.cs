using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Progress;
using Schiffe.Core.Rules;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

/// <summary>The stats per rule set, the leaderboards made from them and the service record.</summary>
[TestClass]
public class RecordsTests
{
	private static readonly ShipClassId Destroyer = new( "destroyer" );

	/// <summary>Seat 0 misses once and then sinks the one-ship fleet with two hits, or seat 1 gives up before that.</summary>
	private static MatchOutcome Win( string rules, MatchMode mode, bool orders = false, bool forfeit = false, double seconds = 90, int seat = 0, bool verified = true )
	{
		var set = orders ? RuleSetPresets.FleetOrders() : new RuleSet { Fleet = new List<FleetEntry> { new( new ShipClassDef( "destroyer", 2 ), 1 ) }, RevealOnSunk = RevealOnSunk.ClassOnly };
		set.Id = rules;
		var m = new MatchEngine( new MatchSettings( set, new GridShape( 10, 10 ), 7, "records" ) );
		m.Start();
		m.CommitFleet( 0, set.ShipCount );
		m.CommitFleet( 1, set.ShipCount );
		m.SetStartingSeat( 0 );
		var results = new[] { ShotResult.Miss, ShotResult.Hit, ShotResult.Sunk( Destroyer ) };
		for ( var i = 0; i < (forfeit ? 2 : 3); i++ )
		{
			if ( i > 0 )
			{
				m.Fire( 1, new Coord( i, 5 ) );
				m.Resolve( 0, new Coord( i, 5 ), ShotResult.Miss );
			}

			m.Fire( 0, new Coord( i, 0 ) );
			m.Resolve( 1, new Coord( i, 0 ), results[i] );
		}

		if ( forfeit )
		{
			m.Forfeit( 1 );
		}

		Assert.AreEqual( MatchPhase.Finished, m.Phase );
		return new MatchOutcome( m.ToRecord(), mode, "open_sea", seat, verified, seconds );
	}

	private static BoardEntry E( long id, long rank, double value ) => new( id, "p" + id, "de", rank, value );

	[TestMethod]
	public void AWinIsSentForTheModeAndAgainForItsRuleSet()
	{
		var delta = StatDelta.From( Win( "salvo", MatchMode.Online ) );
		foreach ( var metric in new[] { "games_played", "games_won", "shots_fired", "hits", "ships_sunk", "shots_to_win_sum", "shots_to_win_count", "map_wins.open_sea" } )
		{
			Assert.IsTrue( delta.Get( "online." + metric ) > 0, metric );
			Assert.AreEqual( delta.Get( "online." + metric ), delta.Get( "online.salvo." + metric ), metric );
		}

		Assert.AreEqual( 90, delta.Get( "online.salvo.playtime" ) );
		CollectionAssert.AreEquivalent( new[] { new StatIncrement( "online.salvo.hit_streak", 2, true ), new StatIncrement( "online.salvo.best_shots.open_sea", 3, true ) },
			delta.Increments.Where( i => i.Single ).ToArray(), "only bests stand on their own" );
		Assert.AreEqual( delta.Increments.Count, delta.Increments.Select( i => i.Key ).Distinct().Count() );
	}

	[TestMethod]
	public void OnlyWinsBySinkingOnlineOrAgainstHardHaveBestShots()
	{
		static bool HasBest( MatchOutcome o ) => StatDelta.From( o ).Increments.Any( i => i.Key.Contains( ".best_shots." ) );
		Assert.IsTrue( HasBest( Win( "classic", MatchMode.Online ) ) );
		Assert.IsTrue( HasBest( Win( "classic", MatchMode.VsAiHard ) ) );
		Assert.IsFalse( HasBest( Win( "classic", MatchMode.VsAiNormal ) ) );
		Assert.IsFalse( HasBest( Win( "classic", MatchMode.VsAiHard, forfeit: true ) ) );
		Assert.IsFalse( HasBest( Win( "classic", MatchMode.VsAiHard, seat: 1 ) ), "a loss" );
	}

	[TestMethod]
	public void FleetOrdersHaveNoBests()
	{
		var delta = StatDelta.From( Win( "fleet_orders", MatchMode.Online, orders: true, forfeit: true ) );
		Assert.AreEqual( 1, delta.Get( "online.fleet_orders.games_won" ) );
		Assert.AreEqual( 90, delta.Get( "online.fleet_orders.playtime" ) );
		Assert.IsFalse( delta.Increments.Any( i => i.Single ) );
	}

	[TestMethod]
	public void OtherRuleSetsAndUnverifiedMatchesHaveNoStatsPerRuleSet()
	{
		Assert.IsFalse( StatDelta.From( Win( "custom", MatchMode.VsAiHard ) ).Increments.Any( i => i.Key.Contains( "custom" ) ) );
		Assert.IsTrue( StatDelta.From( Win( "classic", MatchMode.Online, verified: false ) ).IsEmpty );
	}

	[TestMethod]
	public void PlayTimeIsLimited()
	{
		Assert.AreEqual( MatchOutcome.MaxSeconds, Win( "classic", MatchMode.Online, seconds: 1e9 ).Seconds );
		Assert.AreEqual( 0, Win( "classic", MatchMode.Online, seconds: -5 ).Seconds );
		Assert.AreEqual( 0, Win( "classic", MatchMode.Online, seconds: double.NaN ).Seconds );
	}

	[TestMethod]
	public void EveryBoardRanksStatsThatMatchesSend()
	{
		var sent = new HashSet<string>();
		foreach ( var mode in new[] { MatchMode.Online, MatchMode.VsAiHard } )
		{
			foreach ( var rules in RuleSetPresets.AllIds )
			{
				sent.UnionWith( StatDelta.From( Win( rules, mode ) ).Increments.Select( i => i.Key ) );
			}
		}

		foreach ( var column in Leaderboards.All.SelectMany( b => b.Columns ) )
		{
			Assert.IsTrue( sent.Contains( column.Stat ), column.Stat );
		}

		var shots = Leaderboards.All.Single( b => b.FewestFirst );
		CollectionAssert.AreEqual( new[] { 17, 30, 17 }, shots.Columns.Select( c => c.Minimum ).ToArray(), "classic, full fleet, salvo" );
	}

	[TestMethod]
	public void TheListHasTheBestAndTheLocalPlayerWithoutImpossibleResults()
	{
		var column = Leaderboards.All.Single( b => b.FewestFirst ).Columns[0];
		var listed = Leaderboards.List( column, new[] { E( 9, 40, 60 ), E( 1, 1, 1 ), E( 3, 3, 25 ), E( 2, 2, 24 ), E( 4, 4, 30 ), E( 5, 5, double.NaN ), E( 3, 3, 25 ) }, me: 9, max: 2 );
		CollectionAssert.AreEqual( new long[] { 2, 3, 9 }, listed.Select( e => e.SteamId ).ToArray() );
		CollectionAssert.AreEqual( new long[] { 1, 2, 38 }, listed.Select( e => e.Rank ).ToArray(), "two impossible results are skipped" );
		Assert.AreEqual( 2, Leaderboards.List( column, new[] { E( 2, 1, 24 ), E( 3, 2, 25 ) }, me: 2, max: 5 ).Count, "the local player is not listed twice" );
	}

	[TestMethod]
	public void TheTableFillsEveryColumnForTheListedPlayers()
	{
		var board = Leaderboards.All[0];
		var answers = board.Columns.Select( _ => Enumerable.Empty<BoardEntry>() ).ToArray();
		answers[0] = new[] { E( 1, 1, 9 ), E( 2, 2, 7 ) };
		answers[1] = new[] { E( 7, 1, 50 ), E( 2, 4, 6 ) };
		var rows = Leaderboards.Table( board, Leaderboards.List( board.Columns[0], answers[0], 2, 10 ), answers, 2 );
		Assert.AreEqual( 2, rows.Count );
		CollectionAssert.AreEqual( new long?[] { 9, null, null, null, null }, rows[0].Values.ToArray() );
		CollectionAssert.AreEqual( new long?[] { 7, 6, null, null, null }, rows[1].Values.ToArray() );
		Assert.IsTrue( rows[1].Mine && !rows[0].Mine );
		Assert.ThrowsExactly<System.ArgumentException>( () => Leaderboards.Table( board, rows.Select( _ => default( BoardEntry ) ).ToArray(), answers.Take( 2 ).ToArray(), 2 ) );
	}

	[TestMethod]
	public void TheRecordHasATotalAndAColumnPerRuleSet()
	{
		var sums = new ServiceRecord( new string[0], new Dictionary<string, double>
		{
			["online.games_played"] = 10,
			["online.games_won"] = 4,
			["online.shots_fired"] = 200,
			["online.hits"] = 50,
			["online.map_wins.atoll"] = 1,
			["online.salvo.games_played"] = 2,
			["online.salvo.shots_to_win_sum"] = 70,
			["online.salvo.shots_to_win_count"] = 2,
			["online.salvo.playtime"] = 60,
			["online.classic.playtime"] = 30,
		} );
		var bests = new Dictionary<string, double> { ["online.salvo.hit_streak"] = 5, ["online.classic.hit_streak"] = 3, ["online.classic.best_shots.open_sea"] = 28 };
		var columns = PlayerRecord.Columns( MatchMode.Online, sums, bests );
		CollectionAssert.AreEqual( new[] { null, "classic", "full_fleet", "salvo", "fleet_orders" }, columns.Select( c => c.RulesId ).ToArray() );

		var total = columns[0];
		Assert.AreEqual( 10, total.Played, "also matches from before the stats per rule set" );
		Assert.AreEqual( 0.4, total.WinRate );
		Assert.AreEqual( 0.25, total.Accuracy );
		Assert.AreEqual( 5, total.HitStreak );
		Assert.AreEqual( 90, total.Seconds );
		Assert.IsNull( total.FewestShots, "fleets differ" );
		CollectionAssert.AreEqual( new long[] { 0, 0, 1, 0, 0, 0 }, total.MapWins.ToArray() );

		Assert.AreEqual( 28, columns[1].FewestShots );
		Assert.IsNull( columns[1].WinRate, "nothing played" );
		Assert.AreEqual( 35.0, columns[3].AverageShotsToWin );
		Assert.IsNull( columns[2].HitStreak );
		CollectionAssert.AreEqual( new[] { "classic", "full_fleet", "salvo" }, PlayerRecord.RulesWithBests.ToArray() );
	}
}
