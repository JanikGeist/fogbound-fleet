using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

[TestClass]
public class MatchStatsTests
{
	private static readonly GridShape Grid = new( 10, 10 );
	private static readonly ShipClassId Destroyer = new( "destroyer" );

	private static Coord C( string s )
	{
		Assert.IsTrue( Coord.TryParse( s, out var c ) );
		return c;
	}

	/// <summary>A small fleet of destroyers, so that scripted matches stay short.</summary>
	private static RuleSet Rules( int ships, RevealOnSunk reveal = RevealOnSunk.ClassOnly, ShotPolicy? policy = null, bool extraShot = false, int? turnTimer = null ) => new()
	{
		Id = "stats-test",
		Fleet = new List<FleetEntry> { new( new ShipClassDef( "destroyer", 2 ), ships ) },
		ShotPolicy = policy ?? ShotPolicy.One,
		ExtraShotOnHit = extraShot,
		RevealOnSunk = reveal,
		TurnTimerSeconds = turnTimer,
	};

	private static MatchEngine Battle( RuleSet rules, int first = 0 )
	{
		var m = new MatchEngine( new MatchSettings( rules, Grid, 7, "stats" ) );
		Assert.IsTrue( m.Start().IsAccepted );
		Assert.IsTrue( m.CommitFleet( 0, rules.ShipCount ).IsAccepted );
		Assert.IsTrue( m.CommitFleet( 1, rules.ShipCount ).IsAccepted );
		Assert.IsTrue( m.SetStartingSeat( first ).IsAccepted );
		return m;
	}

	/// <summary>The attacker fires the given targets; the defender answers each one in firing order.</summary>
	private static void Volley( MatchEngine m, int attacker, params (string Target, ShotResult Result)[] shots )
	{
		Assert.IsTrue( m.FireSalvo( attacker, shots.Select( s => C( s.Target ) ).ToArray() ).IsAccepted );
		foreach ( var (target, result) in shots )
		{
			Assert.IsTrue( m.Resolve( 1 - attacker, C( target ), result ).IsAccepted, target );
		}
	}

	private static ShotResult Sunk() => ShotResult.Sunk( Destroyer );

	private static MatchStats Finish( MatchEngine m )
	{
		Assert.AreEqual( MatchPhase.Finished, m.Phase );
		return MatchStats.From( m.ToRecord() );
	}

	[TestMethod]
	public void CountsShotsHitsAccuracyStreakTurnsAndSinksPerSeat()
	{
		var m = Battle( Rules( 2 ) );
		Volley( m, 0, ("A1", ShotResult.Miss) );
		Volley( m, 1, ("B1", ShotResult.Hit) );
		Volley( m, 0, ("A2", ShotResult.Hit) );
		Volley( m, 1, ("B2", Sunk()) );
		Volley( m, 0, ("C3", ShotResult.Hit) );
		Volley( m, 1, ("B3", Sunk()) );

		var stats = Finish( m );

		Assert.AreEqual( 1, stats.Winner );
		Assert.AreEqual( FinishReason.FleetDestroyed, stats.Reason );
		Assert.AreEqual( 6, stats.TotalTurns );

		var s0 = stats.Seat( 0 );
		Assert.AreEqual( 3, s0.ShotsFired );
		Assert.AreEqual( 2, s0.Hits );
		Assert.AreEqual( 2.0 / 3.0, s0.Accuracy, 1e-9 );
		Assert.AreEqual( 2, s0.LongestHitStreak, "A2 and C3 are consecutive own shots that hit" );
		Assert.AreEqual( 3, s0.TurnsTaken );
		Assert.AreEqual( 0, s0.ShipsSunk );
		Assert.AreEqual( 2, s0.ShipsLost );

		var s1 = stats.Seat( 1 );
		Assert.AreEqual( 3, s1.ShotsFired );
		Assert.AreEqual( 3, s1.Hits );
		Assert.AreEqual( 1.0, s1.Accuracy, 1e-9 );
		Assert.AreEqual( 3, s1.LongestHitStreak );
		Assert.AreEqual( 3, s1.TurnsTaken );
		Assert.AreEqual( 2, s1.ShipsSunk );
		Assert.AreEqual( 0, s1.ShipsLost );
	}

	[TestMethod]
	public void SalvoCountsEveryFiredShotAndDroppedShotsAreNotHits()
	{
		// Three ships each: seat 0 fires three shots. Seat 1 is down to one ship, and seat 0's second volley ends the match on
		// its first shot, so the last two shots of that volley are fired but never answered.
		var m = Battle( Rules( 3, policy: ShotPolicy.Salvo ) );
		Volley( m, 0, ("A1", Sunk()), ("A2", Sunk()), ("A3", ShotResult.Miss) );
		Volley( m, 1, ("B1", ShotResult.Miss) );
		Assert.IsTrue( m.FireSalvo( 0, new[] { C( "C1" ), C( "C2" ), C( "C3" ) } ).IsAccepted );
		Assert.IsTrue( m.Resolve( 1, C( "C1" ), Sunk() ).IsAccepted );

		var stats = Finish( m );

		Assert.AreEqual( 0, stats.Winner );
		var s0 = stats.Seat( 0 );
		Assert.AreEqual( 6, s0.ShotsFired, "the dropped C2 and C3 left the barrel" );
		Assert.AreEqual( 3, s0.Hits );
		Assert.AreEqual( 0.5, s0.Accuracy, 1e-9 );
		Assert.AreEqual( 2, s0.LongestHitStreak, "A1 and A2 hit, A3 missed, C1 hit" );
		Assert.AreEqual( 2, s0.TurnsTaken );
		Assert.AreEqual( 3, s0.ShipsSunk );
		Assert.AreEqual( 0, s0.ShipsLost );

		var s1 = stats.Seat( 1 );
		Assert.AreEqual( 1, s1.ShotsFired, "one ship afloat, one shot" );
		Assert.AreEqual( 0, s1.Hits );
		Assert.AreEqual( 0.0, s1.Accuracy );
		Assert.AreEqual( 0, s1.LongestHitStreak );
		Assert.AreEqual( 1, s1.TurnsTaken );
		Assert.AreEqual( 3, s1.ShipsLost );
	}

	[TestMethod]
	public void ExtraShotContinuesTheTurnAndTheStreak()
	{
		var m = Battle( Rules( 2, extraShot: true ) );
		Volley( m, 0, ("A1", ShotResult.Hit) );          // hit: extra shot, same turn
		Volley( m, 0, ("A2", ShotResult.Miss) );         // miss: the turn passes
		Volley( m, 1, ("B1", ShotResult.Hit) );          // extra shot for seat 1
		Volley( m, 1, ("B2", ShotResult.Miss) );
		Volley( m, 0, ("A3", Sunk()) );                  // sunk keeps the turn too
		Volley( m, 0, ("A4", ShotResult.Hit) );
		Volley( m, 0, ("A5", Sunk()) );                  // second ship: match over

		var stats = Finish( m );

		var s0 = stats.Seat( 0 );
		Assert.AreEqual( 5, s0.ShotsFired );
		Assert.AreEqual( 4, s0.Hits );
		Assert.AreEqual( 0.8, s0.Accuracy, 1e-9 );
		Assert.AreEqual( 3, s0.LongestHitStreak, "A3, A4, A5 after the miss, across an extra shot" );
		Assert.AreEqual( 2, s0.TurnsTaken, "extra shots don't start new turns" );
		Assert.AreEqual( 2, s0.ShipsSunk );

		var s1 = stats.Seat( 1 );
		Assert.AreEqual( 2, s1.ShotsFired );
		Assert.AreEqual( 1, s1.Hits );
		Assert.AreEqual( 1, s1.TurnsTaken );
		Assert.AreEqual( 2, s1.ShipsLost );
	}

	[TestMethod]
	public void SinksHiddenByRevealNothingAreStillCounted()
	{
		var m = Battle( Rules( 2, RevealOnSunk.Nothing ) );
		Assert.IsTrue( m.Fire( 0, C( "A1" ) ).IsAccepted );
		Assert.IsTrue( m.Resolve( 1, C( "A1" ), ShotResult.Hit, 1 ).IsAccepted );
		Assert.IsTrue( m.Fire( 1, C( "B1" ) ).IsAccepted );
		Assert.IsTrue( m.Resolve( 0, C( "B1" ), ShotResult.Miss, 2 ).IsAccepted );
		Assert.IsTrue( m.Fire( 0, C( "A2" ) ).IsAccepted );
		Assert.IsTrue( m.Resolve( 1, C( "A2" ), ShotResult.Hit, 0 ).IsAccepted );

		var stats = Finish( m );

		Assert.AreEqual( 0, stats.Winner );
		var s0 = stats.Seat( 0 );
		Assert.AreEqual( 2, s0.Hits, "a sink is reported as a plain hit here" );
		Assert.AreEqual( 2, s0.ShipsSunk );
		Assert.AreEqual( 2, stats.Seat( 1 ).ShipsLost );
		Assert.AreEqual( 0, stats.Seat( 1 ).ShipsSunk );
	}

	[TestMethod]
	public void TimedOutTurnIsNotCountedAsTurnOrShot()
	{
		var m = Battle( Rules( 2, turnTimer: 30 ) );
		Assert.IsTrue( m.TimeOut( 0 ).IsAccepted );      // seat 0 loses its turn
		Volley( m, 1, ("B1", Sunk()) );
		Volley( m, 0, ("A1", ShotResult.Miss) );
		Volley( m, 1, ("B2", Sunk()) );

		var stats = Finish( m );

		Assert.AreEqual( 1, stats.Winner );
		var s0 = stats.Seat( 0 );
		Assert.AreEqual( 1, s0.ShotsFired, "the timed-out turn fired nothing" );
		Assert.AreEqual( 1, s0.TurnsTaken, "only the turn after the timeout" );
		Assert.AreEqual( 0.0, s0.Accuracy );
		Assert.AreEqual( 2, stats.Seat( 1 ).TurnsTaken );
		Assert.AreEqual( 1.0, stats.Seat( 1 ).Accuracy, 1e-9 );
	}

	[TestMethod]
	public void SeatThatNeverFiredHasZeroAccuracy()
	{
		var m = Battle( Rules( 1 ) );
		Volley( m, 0, ("A1", Sunk()) );

		var stats = Finish( m );

		var idle = stats.Seat( 1 );
		Assert.AreEqual( 0, idle.ShotsFired );
		Assert.AreEqual( 0.0, idle.Accuracy );
		Assert.AreEqual( 0, idle.TurnsTaken );
		Assert.AreEqual( 1, stats.TotalTurns );
	}

	[TestMethod]
	public void ForfeitIsReportedWithItsReason()
	{
		var m = Battle( Rules( 2 ) );
		Volley( m, 0, ("A1", ShotResult.Hit) );
		Assert.IsTrue( m.Forfeit( 1 ).IsAccepted );

		var stats = Finish( m );

		Assert.AreEqual( 0, stats.Winner );
		Assert.AreEqual( FinishReason.Forfeit, stats.Reason );
		Assert.AreEqual( 0, stats.Seat( 1 ).ShotsFired );
	}

	[TestMethod]
	public void RefusesAnUnfinishedMatch()
	{
		var m = Battle( Rules( 2 ) );
		Volley( m, 0, ("A1", ShotResult.Miss) );

		Assert.ThrowsExactly<ArgumentException>( () => MatchStats.From( m.ToRecord() ) );
	}

	[TestMethod]
	public void RefusesARecordThatDoesNotReplayToItsOutcome()
	{
		var m = Battle( Rules( 1 ) );
		Volley( m, 0, ("A1", Sunk()) );
		var record = m.ToRecord();
		var tampered = new MatchRecord( record.Settings, record.Commands, 1 - record.Winner, record.Reason );

		Assert.ThrowsExactly<ArgumentException>( () => MatchStats.From( tampered ) );
	}

	[TestMethod]
	public void RefusesNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>( () => MatchStats.From( null! ) );
	}
}
