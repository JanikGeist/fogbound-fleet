using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Progress;
using Schiffe.Core.Rules;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

/// <summary>Stat deltas, achievement rules, the evaluator and the progress serializer, on hand-built finished matches.</summary>
[TestClass]
public class ProgressTests
{
	private static readonly GridShape Grid = new( 10, 10 );
	private static readonly ShipClassId Destroyer = new( "destroyer" );

	/// <summary>One turn: the attacker fires these targets and the defender answers each one in firing order.</summary>
	private sealed record Turn( int Attacker, (string Target, ShotResult Result)[] Shots );

	private static Turn T( int attacker, params (string Target, ShotResult Result)[] shots ) => new( attacker, shots );

	private static Coord C( string s )
	{
		Assert.IsTrue( Coord.TryParse( s, out var c ) );
		return c;
	}

	private static ShotResult Sunk() => ShotResult.Sunk( Destroyer );

	private static RuleSet Rules( int ships = 2, ShotPolicy? policy = null ) => new()
	{
		Id = "progress-test",
		Fleet = new List<FleetEntry> { new( new ShipClassDef( "destroyer", 2 ), ships ) },
		ShotPolicy = policy ?? ShotPolicy.One,
		RevealOnSunk = RevealOnSunk.ClassOnly,
	};

	/// <summary>Plays the turns from seat 0 and stops at the end of the match (dropped salvo shots are never resolved).</summary>
	private static MatchRecord Play( RuleSet rules, params Turn[] turns )
	{
		var m = new MatchEngine( new MatchSettings( rules, Grid, 7, "progress" ) );
		Assert.IsTrue( m.Start().IsAccepted );
		Assert.IsTrue( m.CommitFleet( 0, rules.ShipCount ).IsAccepted );
		Assert.IsTrue( m.CommitFleet( 1, rules.ShipCount ).IsAccepted );
		Assert.IsTrue( m.SetStartingSeat( 0 ).IsAccepted );
		foreach ( var turn in turns )
		{
			Assert.AreEqual( MatchPhase.Battle, m.Phase, "a turn was played after the match ended" );
			Assert.IsTrue( m.FireSalvo( turn.Attacker, turn.Shots.Select( s => C( s.Target ) ).ToArray() ).IsAccepted );
			foreach ( var (target, result) in turn.Shots )
			{
				if ( m.Phase == MatchPhase.Finished )
				{
					break;
				}

				Assert.IsTrue( m.Resolve( 1 - turn.Attacker, C( target ), result ).IsAccepted, target );
			}
		}

		Assert.AreEqual( MatchPhase.Finished, m.Phase, "the scripted match did not finish" );
		return m.ToRecord();
	}

	/// <summary>Seat 0 wins with two sinks: its first shot misses, then it hits and sinks. Seat 1 only misses. Seat 0 fired 4 shots, 3 of them hits.</summary>
	private static MatchRecord PlainWinBySeat0() => Play( Rules(),
		T( 0, ("A1", ShotResult.Miss) ),
		T( 1, ("B1", ShotResult.Miss) ),
		T( 0, ("A2", ShotResult.Hit) ),
		T( 1, ("B2", ShotResult.Miss) ),
		T( 0, ("A3", Sunk()) ),
		T( 1, ("B3", ShotResult.Miss) ),
		T( 0, ("A4", Sunk()) ) );

	private static MatchOutcome Outcome( MatchRecord record, MatchMode mode = MatchMode.VsAiEasy, string map = "open_sea", int seat = 0, bool verified = true ) =>
		new( record, mode, map, seat, verified );

	private static AchievementResult Evaluate( MatchOutcome outcome, ProgressState state ) => AchievementEvaluator.Evaluate( outcome, state );

	[TestMethod]
	public void MatchOutcomeRejectsBadInput()
	{
		var record = PlainWinBySeat0();
		Assert.ThrowsExactly<ArgumentNullException>( () => new MatchOutcome( null!, MatchMode.VsAiEasy, "open_sea", 0, true ) );
		Assert.ThrowsExactly<ArgumentException>( () => new MatchOutcome( record, MatchMode.VsAiEasy, " ", 0, true ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => new MatchOutcome( record, MatchMode.VsAiEasy, "open_sea", 2, true ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => new MatchOutcome( record, (MatchMode)99, "open_sea", 0, true ) );
	}

	[TestMethod]
	public void CountsOfflineAlwaysAndOnlineOnlyWhenVerified()
	{
		var record = PlainWinBySeat0();
		Assert.IsTrue( Outcome( record, MatchMode.VsAiHard, verified: false ).Counts, "offline results are local and always count" );
		Assert.IsTrue( Outcome( record, MatchMode.Online, verified: true ).Counts );
		Assert.IsFalse( Outcome( record, MatchMode.Online, verified: false ).Counts );
		Assert.IsTrue( Outcome( record, MatchMode.Online, seat: 0 ).LocalWon );
		Assert.IsFalse( Outcome( record, MatchMode.Online, seat: 1 ).LocalWon );
	}

	[TestMethod]
	public void MatchModesMapAiDifficulty()
	{
		Assert.AreEqual( MatchMode.VsAiEasy, MatchModes.VsAi( AiDifficulty.Easy ) );
		Assert.AreEqual( MatchMode.VsAiNormal, MatchModes.VsAi( AiDifficulty.Normal ) );
		Assert.AreEqual( MatchMode.VsAiHard, MatchModes.VsAi( AiDifficulty.Hard ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => MatchModes.VsAi( (AiDifficulty)7 ) );
	}

	[TestMethod]
	public void StatKeysAreSplitByModeAndMap()
	{
		Assert.AreEqual( "vs_ai_easy", StatKeys.ModeToken( MatchMode.VsAiEasy ) );
		Assert.AreEqual( "vs_ai_normal", StatKeys.ModeToken( MatchMode.VsAiNormal ) );
		Assert.AreEqual( "vs_ai_hard", StatKeys.ModeToken( MatchMode.VsAiHard ) );
		Assert.AreEqual( "online", StatKeys.ModeToken( MatchMode.Online ) );
		Assert.AreEqual( "online.games_won", StatKeys.Key( MatchMode.Online, StatKeys.GamesWon ) );
		Assert.AreEqual( "vs_ai_hard.map_wins.atoll", StatKeys.MapWinKey( MatchMode.VsAiHard, "atoll" ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => StatKeys.ModeToken( (MatchMode)9 ) );
		Assert.ThrowsExactly<ArgumentException>( () => StatKeys.MapWinKey( MatchMode.Online, "" ) );
	}

	[TestMethod]
	public void StatDeltaForAWinCountsShotsHitsWinsAndMapWins()
	{
		var delta = StatDelta.From( Outcome( PlainWinBySeat0(), MatchMode.VsAiNormal, "archipelago" ) );

		Assert.IsFalse( delta.IsEmpty );
		Assert.AreEqual( 1, delta.Get( "vs_ai_normal.games_played" ) );
		Assert.AreEqual( 1, delta.Get( "vs_ai_normal.games_won" ) );
		Assert.AreEqual( 4, delta.Get( "vs_ai_normal.shots_fired" ) );
		Assert.AreEqual( 3, delta.Get( "vs_ai_normal.hits" ), "the hit and the two sinks" );
		Assert.AreEqual( 2, delta.Get( "vs_ai_normal.ships_sunk" ) );
		Assert.AreEqual( 4, delta.Get( "vs_ai_normal.shots_to_win_sum" ) );
		Assert.AreEqual( 1, delta.Get( "vs_ai_normal.shots_to_win_count" ) );
		Assert.AreEqual( 1, delta.Get( "vs_ai_normal.map_wins.archipelago" ) );
		Assert.AreEqual( 0, delta.Get( "online.games_played" ), "an AI match never touches the online names" );
		Assert.AreEqual( 0, delta.Get( "vs_ai_normal.games_lost" ) );
		Assert.IsTrue( delta.Increments.All( i => i.Amount > 0 ), "zero increments are left out" );
	}

	[TestMethod]
	public void StatDeltaForALossCountsOnlyPlayAndShots()
	{
		// Seat 1 is the loser here: the local player is seat 1.
		var delta = StatDelta.From( Outcome( PlainWinBySeat0(), MatchMode.VsAiHard, seat: 1 ) );

		Assert.AreEqual( 1, delta.Get( "vs_ai_hard.games_played" ) );
		Assert.AreEqual( 0, delta.Get( "vs_ai_hard.games_won" ) );
		Assert.AreEqual( 0, delta.Get( "vs_ai_hard.map_wins.open_sea" ) );
		Assert.AreEqual( 0, delta.Get( "vs_ai_hard.shots_to_win_count" ) );
		Assert.AreEqual( 3, delta.Get( "vs_ai_hard.shots_fired" ) );
		Assert.AreEqual( 0, delta.Get( "vs_ai_hard.hits" ), "seat 1 only missed" );
	}

	[TestMethod]
	public void StatDeltaForAForfeitWinCountsTheWinButNoShotsToWin()
	{
		var m = new MatchEngine( new MatchSettings( Rules(), Grid, 7, "forfeit" ) );
		m.Start();
		m.CommitFleet( 0, 2 );
		m.CommitFleet( 1, 2 );
		m.SetStartingSeat( 0 );
		m.Fire( 0, C( "A1" ) );
		m.Resolve( 1, C( "A1" ), ShotResult.Hit );
		m.Forfeit( 1 );

		var delta = StatDelta.From( Outcome( m.ToRecord() ) );

		Assert.AreEqual( 1, delta.Get( "vs_ai_easy.games_won" ) );
		Assert.AreEqual( 1, delta.Get( "vs_ai_easy.map_wins.open_sea" ) );
		Assert.AreEqual( 0, delta.Get( "vs_ai_easy.shots_to_win_count" ), "a forfeit has no meaningful shots-to-win" );
	}

	[TestMethod]
	public void StatDeltaForAnUnverifiedOnlineResultIsEmpty()
	{
		var delta = StatDelta.From( Outcome( PlainWinBySeat0(), MatchMode.Online, verified: false ) );
		Assert.IsTrue( delta.IsEmpty );
		Assert.AreEqual( 0, delta.Get( "online.games_played" ) );
		Assert.IsFalse( delta.Increments.Any() );
	}

	[TestMethod]
	public void StatDeltaForAVerifiedOnlineResultUsesOnlineNames()
	{
		var delta = StatDelta.From( Outcome( PlainWinBySeat0(), MatchMode.Online, verified: true ) );
		Assert.AreEqual( 1, delta.Get( "online.games_played" ) );
		Assert.AreEqual( 1, delta.Get( "online.games_won" ) );
		Assert.AreEqual( 0, delta.Get( "vs_ai_easy.games_played" ) );
	}

	[TestMethod]
	public void StatDeltaRefusesAnUnfinishedRecord()
	{
		var m = new MatchEngine( new MatchSettings( Rules(), Grid, 7, "open" ) );
		m.Start();
		Assert.ThrowsExactly<ArgumentException>( () => StatDelta.From( Outcome( m.ToRecord() ) ) );
	}

	[TestMethod]
	public void FirstWinUnlocksOnTheFirstWinOnly()
	{
		var result = Evaluate( Outcome( PlainWinBySeat0() ), new ProgressState() );
		CollectionAssert.Contains( result.Unlocked.ToList(), Achievements.FirstWinId );

		var again = Evaluate( Outcome( PlainWinBySeat0() ), result.Progress );
		Assert.IsFalse( again.Unlocked.Contains( Achievements.FirstWinId ), "an unlocked achievement is reported once" );
	}

	[TestMethod]
	public void ALossUnlocksOnlyTheFirstMatchAndStillCountsSunkShips()
	{
		var result = Evaluate( Outcome( PlainWinBySeat0(), seat: 1 ), new ProgressState() );
		CollectionAssert.AreEqual( new[] { Achievements.FirstMatchId }, result.Unlocked.ToList() );
		Assert.AreEqual( 0, result.Progress.TotalWins );
		Assert.AreEqual( 0, result.Progress.TotalShipsSunk, "seat 1 sank nothing" );
		Assert.AreEqual( 1, result.Progress.MatchesPlayed );
		Assert.AreEqual( 2, Evaluate( Outcome( PlainWinBySeat0() ), result.Progress ).Progress.MatchesPlayed );
		Assert.AreEqual( 0, result.Progress.WonMaps.Count );
	}

	[TestMethod]
	public void PerfectAdmiralUnlocksWhenNoMissFollowsTheFirstHit()
	{
		var unlocked = Evaluate( Outcome( PlainWinBySeat0() ), new ProgressState() ).Unlocked;
		CollectionAssert.Contains( unlocked.ToList(), Achievements.PerfectAdmiralId );
	}

	[TestMethod]
	public void PerfectAdmiralIsBrokenByAMissAfterTheFirstHit()
	{
		var record = Play( Rules(),
			T( 0, ("A1", ShotResult.Hit) ),
			T( 1, ("B1", ShotResult.Miss) ),
			T( 0, ("A2", ShotResult.Miss) ),
			T( 1, ("B2", ShotResult.Miss) ),
			T( 0, ("A3", Sunk()) ),
			T( 1, ("B3", ShotResult.Miss) ),
			T( 0, ("A4", Sunk()) ) );

		var unlocked = Evaluate( Outcome( record ), new ProgressState() ).Unlocked;
		Assert.IsFalse( unlocked.Contains( Achievements.PerfectAdmiralId ) );
		CollectionAssert.Contains( unlocked.ToList(), Achievements.FirstWinId );
	}

	[TestMethod]
	public void PerfectAdmiralNeedsAHitAndAFleetWin()
	{
		// A forfeit win without any hit: no fleet destruction, so not perfect.
		var m = new MatchEngine( new MatchSettings( Rules(), Grid, 7, "forfeit" ) );
		m.Start();
		m.CommitFleet( 0, 2 );
		m.CommitFleet( 1, 2 );
		m.SetStartingSeat( 0 );
		m.Forfeit( 1 );

		var unlocked = Evaluate( Outcome( m.ToRecord() ), new ProgressState() ).Unlocked;
		CollectionAssert.Contains( unlocked.ToList(), Achievements.FirstWinId );
		Assert.IsFalse( unlocked.Contains( Achievements.PerfectAdmiralId ) );
	}

	[TestMethod]
	public void CloseCallUnlocksWithExactlyOneCellLeft()
	{
		// Two destroyers are four cells. Seat 1 hits seat 0 three times, so one cell is left.
		var record = Play( Rules(),
			T( 0, ("A1", Sunk()) ),
			T( 1, ("B1", ShotResult.Hit) ),
			T( 0, ("A2", ShotResult.Miss) ),
			T( 1, ("B2", ShotResult.Hit) ),
			T( 0, ("A3", ShotResult.Miss) ),
			T( 1, ("B3", Sunk()) ),
			T( 0, ("A4", Sunk()) ) );

		var unlocked = Evaluate( Outcome( record ), new ProgressState() ).Unlocked;
		CollectionAssert.Contains( unlocked.ToList(), Achievements.CloseCallId );
	}

	[TestMethod]
	public void CloseCallDoesNotUnlockWithTwoCellsLeft()
	{
		var record = Play( Rules(),
			T( 0, ("A1", Sunk()) ),
			T( 1, ("B1", ShotResult.Hit) ),
			T( 0, ("A2", ShotResult.Miss) ),
			T( 1, ("B2", Sunk()) ),
			T( 0, ("A3", Sunk()) ) );

		var unlocked = Evaluate( Outcome( record ), new ProgressState() ).Unlocked;
		Assert.IsFalse( unlocked.Contains( Achievements.CloseCallId ) );
	}

	[TestMethod]
	public void CloseCallDoesNotUnlockOnAForfeit()
	{
		// Seat 1 hits three times, then forfeits: the win is not by fleet destruction.
		var m = new MatchEngine( new MatchSettings( Rules(), Grid, 7, "forfeit" ) );
		m.Start();
		m.CommitFleet( 0, 2 );
		m.CommitFleet( 1, 2 );
		m.SetStartingSeat( 1 );
		foreach ( var (fire, answer) in new[] { ("B1", "A1"), ("B2", "A2"), ("B3", "A3") } )
		{
			m.Fire( 1, C( fire ) );
			m.Resolve( 0, C( fire ), ShotResult.Hit );
			m.Fire( 0, C( answer ) );
			m.Resolve( 1, C( answer ), ShotResult.Miss );
		}

		m.Forfeit( 1 );
		var record = m.ToRecord();
		Assert.AreEqual( 0, record.Winner );

		Assert.IsFalse( Evaluate( Outcome( record ), new ProgressState() ).Unlocked.Contains( Achievements.CloseCallId ) );
	}

	[TestMethod]
	public void LighthouseKeeperNeedsEveryMapIncludingThisOne()
	{
		var record = PlainWinBySeat0();
		var allButAtoll = ProgressWith( "open_sea", "archipelago", "strait", "drift_ice", "three_brothers" );
		var full = Evaluate( Outcome( record, map: "atoll" ), allButAtoll );
		CollectionAssert.Contains( full.Unlocked.ToList(), Achievements.LighthouseKeeperId );

		var missingOne = Evaluate( Outcome( record, map: "archipelago" ), ProgressWith( "open_sea", "strait", "drift_ice", "three_brothers" ) );
		Assert.IsFalse( missingOne.Unlocked.Contains( Achievements.LighthouseKeeperId ), "atoll is still missing" );
		Assert.IsFalse( missingOne.Progress.UnlockedAchievements.Contains( Achievements.LighthouseKeeperId ) );
	}

	[TestMethod]
	public void LighthouseKeeperCountsTheMatchBeingEvaluated()
	{
		var record = PlainWinBySeat0();
		var result = Evaluate( Outcome( record, map: "open_sea" ), ProgressWith( "archipelago", "atoll", "strait", "drift_ice", "three_brothers" ) );
		Assert.IsTrue( result.Progress.WonMaps.Contains( "open_sea" ) );
		CollectionAssert.Contains( result.Unlocked.ToList(), Achievements.LighthouseKeeperId, "the win on this map completes the set" );
	}

	[TestMethod]
	public void LighthouseKeeperIsNotUnlockedByALoss()
	{
		var result = Evaluate( Outcome( PlainWinBySeat0(), seat: 1, map: "atoll" ), ProgressWith( "open_sea", "archipelago", "strait", "drift_ice", "three_brothers" ) );
		Assert.IsFalse( result.Unlocked.Contains( Achievements.LighthouseKeeperId ) );
	}

	[TestMethod]
	public void HardWinUnlocksOnlyAgainstTheHardAi()
	{
		var record = PlainWinBySeat0();
		CollectionAssert.Contains( Evaluate( Outcome( record, MatchMode.VsAiHard ), new ProgressState() ).Unlocked.ToList(), Achievements.HardWinId );
		Assert.IsFalse( Evaluate( Outcome( record, MatchMode.VsAiNormal ), new ProgressState() ).Unlocked.Contains( Achievements.HardWinId ) );
	}

	[TestMethod]
	public void OnlineWinNeedsAVerifiedOnlineMatch()
	{
		var record = PlainWinBySeat0();
		CollectionAssert.Contains( Evaluate( Outcome( record, MatchMode.Online ), new ProgressState() ).Unlocked.ToList(), Achievements.OnlineWinId );
		Assert.IsFalse( Evaluate( Outcome( record, MatchMode.VsAiHard ), new ProgressState() ).Unlocked.Contains( Achievements.OnlineWinId ) );
	}

	[TestMethod]
	public void UnverifiedOnlineMatchChangesNothing()
	{
		var before = ProgressWith( "open_sea" );
		before.TotalShipsSunk = 40;
		var result = Evaluate( Outcome( PlainWinBySeat0(), MatchMode.Online, verified: false ), before );

		Assert.AreEqual( 0, result.Unlocked.Count );
		Assert.AreEqual( 40, result.Progress.TotalShipsSunk );
		Assert.AreEqual( 1, result.Progress.WonMaps.Count );
		Assert.AreEqual( 0, result.Progress.UnlockedAchievements.Count );
		Assert.AreEqual( 0, result.Progress.MatchesPlayed );
		Assert.AreEqual( 40, before.TotalShipsSunk, "the input is never changed" );
	}

	[TestMethod]
	public void SalvoWinUnlocksOnlyWithTheSalvoPolicy()
	{
		var salvo = Play( Rules( policy: ShotPolicy.Salvo ),
			T( 0, ("A1", ShotResult.Miss), ("A2", ShotResult.Miss) ),
			T( 1, ("B1", ShotResult.Miss), ("B2", ShotResult.Miss) ),
			T( 0, ("A3", ShotResult.Hit), ("A4", Sunk()) ),
			T( 1, ("B3", ShotResult.Miss) ),
			T( 0, ("A5", Sunk()), ("A6", ShotResult.Miss) ) );

		Assert.AreEqual( 0, salvo.Winner );
		CollectionAssert.Contains( Evaluate( Outcome( salvo ), new ProgressState() ).Unlocked.ToList(), Achievements.SalvoWinId );
		Assert.IsFalse( Evaluate( Outcome( PlainWinBySeat0() ), new ProgressState() ).Unlocked.Contains( Achievements.SalvoWinId ) );
	}

	[TestMethod]
	public void HundredHullsCountsSinksAcrossMatches()
	{
		var record = PlainWinBySeat0(); // seat 0 sinks two ships
		var ninetyEight = new ProgressState();
		ninetyEight.TotalShipsSunk = 98;
		var reached = Evaluate( Outcome( record ), ninetyEight );
		CollectionAssert.Contains( reached.Unlocked.ToList(), Achievements.HundredHullsId );
		Assert.AreEqual( 100, reached.Progress.TotalShipsSunk );

		var ninetySeven = new ProgressState();
		ninetySeven.TotalShipsSunk = 97;
		Assert.IsFalse( Evaluate( Outcome( record ), ninetySeven ).Unlocked.Contains( Achievements.HundredHullsId ) );
	}

	[TestMethod]
	public void GivingUpIsNoFirstMatchButAnOpponentGivingUpIs()
	{
		foreach ( var loser in new[] { 0, 1 } )
		{
			var m = new MatchEngine( new MatchSettings( Rules(), Grid, 7, "forfeit" ) );
			m.Start();
			m.CommitFleet( 0, 2 );
			m.CommitFleet( 1, 2 );
			m.SetStartingSeat( 0 );
			m.Forfeit( loser );
			var unlocked = Evaluate( Outcome( m.ToRecord() ), new ProgressState() ).Unlocked;
			Assert.AreEqual( loser == 1, unlocked.Contains( Achievements.FirstMatchId ) );
			Assert.IsFalse( unlocked.Contains( Achievements.UntouchedId ), "needs a sunk fleet" );
		}
	}

	[TestMethod]
	public void HitStreakNeedsFourInARow()
	{
		MatchRecord Win( bool broken ) => Play( Rules(), new[]
		{
			T( 0, ("A1", ShotResult.Hit) ), T( 1, ("B1", ShotResult.Miss) ),
			T( 0, ("A2", Sunk()) ), T( 1, ("B2", ShotResult.Miss) ),
			T( 0, ("J9", broken ? ShotResult.Miss : ShotResult.Hit) ), T( 1, ("B3", ShotResult.Miss) ),
			T( 0, ("A4", broken ? ShotResult.Hit : Sunk()) ), T( 1, ("B4", ShotResult.Miss) ),
			T( 0, ("A5", Sunk()) ),
		}[..(broken ? 9 : 7)] );

		CollectionAssert.Contains( Evaluate( Outcome( Win( false ) ), new ProgressState() ).Unlocked.ToList(), Achievements.HitStreakId );
		CollectionAssert.DoesNotContain( Evaluate( Outcome( Win( true ) ), new ProgressState() ).Unlocked.ToList(), Achievements.HitStreakId );
	}

	[TestMethod]
	public void UntouchedIsBrokenByALostShipNotByAHit()
	{
		MatchRecord Win( ShotResult second ) => Play( Rules(),
			T( 0, ("A1", Sunk()) ),
			T( 1, ("B1", ShotResult.Hit) ),
			T( 0, ("A2", ShotResult.Miss) ),
			T( 1, ("B2", second) ),
			T( 0, ("A3", Sunk()) ) );

		CollectionAssert.Contains( Evaluate( Outcome( Win( ShotResult.Hit ) ), new ProgressState() ).Unlocked.ToList(), Achievements.UntouchedId );
		CollectionAssert.DoesNotContain( Evaluate( Outcome( Win( Sunk() ) ), new ProgressState() ).Unlocked.ToList(), Achievements.UntouchedId );
	}

	[TestMethod]
	public void CountedAchievementsUnlockAtTheirTargetIncludingThisMatch()
	{
		var record = PlainWinBySeat0(); // a win that sinks two ships
		void Check( string id, MatchMode mode, System.Action<ProgressState> justShort, System.Action<ProgressState> tooFew )
		{
			var (near, far) = (new ProgressState(), new ProgressState());
			justShort( near );
			tooFew( far );
			CollectionAssert.Contains( Evaluate( Outcome( record, mode ), near ).Unlocked.ToList(), id );
			CollectionAssert.DoesNotContain( Evaluate( Outcome( record, mode ), far ).Unlocked.ToList(), id );
		}

		Check( Achievements.TenHullsId, MatchMode.VsAiEasy, s => s.TotalShipsSunk = 8, s => s.TotalShipsSunk = 7 );
		Check( Achievements.FiveHundredHullsId, MatchMode.VsAiEasy, s => s.TotalShipsSunk = 498, s => s.TotalShipsSunk = 497 );
		Check( Achievements.TenWinsId, MatchMode.VsAiEasy, s => { s.Wins["online"] = 4; s.Wins["vs_ai_hard"] = 5; }, s => s.Wins["online"] = 8 );
		Check( Achievements.FiftyWinsId, MatchMode.VsAiEasy, s => s.Wins["online"] = 49, s => s.Wins["online"] = 48 );
		Check( Achievements.HardTenId, MatchMode.VsAiHard, s => s.Wins["vs_ai_hard"] = 9, s => s.Wins["vs_ai_normal"] = 30 );
		Check( Achievements.OnlineTenId, MatchMode.Online, s => s.Wins["online"] = 9, s => s.Wins["vs_ai_hard"] = 30 );
	}

	[TestMethod]
	public void RuleSetAchievementsNeedAWinWithThem()
	{
		var orders = RuleSetPresets.FleetOrders();
		var m = new MatchEngine( new MatchSettings( orders, Grid, 7, "orders" ) );
		m.Start();
		m.CommitFleet( 0, orders.ShipCount );
		m.CommitFleet( 1, orders.ShipCount );
		m.SetStartingSeat( 0 );
		m.Forfeit( 1 );
		var record = m.ToRecord();
		var others = new ProgressState();
		others.WonRules.UnionWith( RuleSetPresets.AllIds.Where( id => id != "fleet_orders" ) );

		var won = Evaluate( Outcome( record ), others ).Unlocked.ToList();
		CollectionAssert.Contains( won, Achievements.FleetOrdersWinId );
		CollectionAssert.Contains( won, Achievements.AllRulesId );
		var lost = Evaluate( Outcome( record, seat: 1 ), others ).Unlocked.ToList();
		CollectionAssert.DoesNotContain( lost, Achievements.FleetOrdersWinId );
		CollectionAssert.DoesNotContain( lost, Achievements.AllRulesId );
		Assert.AreEqual( 0, Evaluate( Outcome( PlainWinBySeat0() ), new ProgressState() ).Progress.WonRules.Count, "not a shipped rule set" );
	}

	[TestMethod]
	public void TheTutorialUnlocksOnlyItsAchievementAndOnlyOnce()
	{
		var id = new[] { Achievements.TutorialId };
		var state = new ProgressState { TotalShipsSunk = 9 };
		var first = ProgressReport.ForTutorial( state );
		CollectionAssert.AreEqual( id, first.NewlyUnlocked.ToList() );
		CollectionAssert.AreEqual( id, first.AchievementsToUnlock.ToList() );
		Assert.AreEqual( 50, first.Payout.Amount );
		Assert.AreEqual( 0, first.StatsToSubmit.Count );
		Assert.IsTrue( first.Persist );
		Assert.AreEqual( 9, first.Progress.TotalShipsSunk );
		Assert.AreEqual( 0, state.UnlockedAchievements.Count, "the input is not changed" );

		var offline = ProgressReport.ForTutorial( first.Progress );
		Assert.AreEqual( 0, offline.NewlyUnlocked.Count );
		CollectionAssert.AreEqual( id, offline.AchievementsToUnlock.ToList(), "the file alone never holds an unlock back" );

		var lost = ProgressReport.ForTutorial( first.Progress, new ServiceRecord( [], new Dictionary<string, double>() ) );
		CollectionAssert.AreEqual( id, lost.AchievementsToUnlock.ToList(), "the backend doesn't have it" );

		var again = ProgressReport.ForTutorial( new ProgressState(), new ServiceRecord( id, new Dictionary<string, double>() ) );
		Assert.AreEqual( 0, again.NewlyUnlocked.Count + again.AchievementsToUnlock.Count );
		Assert.IsTrue( again.Payout.IsEmpty );

		CollectionAssert.DoesNotContain( Evaluate( Outcome( PlainWinBySeat0() ), new ProgressState() ).Unlocked.ToList(), Achievements.TutorialId );
	}

	[TestMethod]
	public void AchievementsAlreadyUnlockedAreNotReportedAgain()
	{
		var state = new ProgressState();
		state.UnlockedAchievements.Add( Achievements.FirstWinId );
		var result = Evaluate( Outcome( PlainWinBySeat0() ), state );
		Assert.IsFalse( result.Unlocked.Contains( Achievements.FirstWinId ) );
		CollectionAssert.Contains( result.Progress.UnlockedAchievements.ToList(), Achievements.FirstWinId );
	}

	[TestMethod]
	public void EvaluatorRefusesAnUnfinishedRecord()
	{
		var m = new MatchEngine( new MatchSettings( Rules(), Grid, 7, "open" ) );
		m.Start();
		Assert.ThrowsExactly<ArgumentException>( () => Evaluate( Outcome( m.ToRecord() ), new ProgressState() ) );
	}

	[TestMethod]
	public void CatalogueHasUniqueIdsAndTokens()
	{
		var ids = Achievements.All.Select( a => a.Id ).ToList();
		Assert.AreEqual( ids.Count, ids.Distinct().Count() );
		Assert.IsTrue( Achievements.All.Count >= 8 );
		foreach ( var def in Achievements.All )
		{
			Assert.IsTrue( def.NameToken.StartsWith( "achievements." + def.Id + ".", System.StringComparison.Ordinal ), def.Id );
			Assert.IsTrue( def.DescriptionToken.StartsWith( "achievements." + def.Id + ".", System.StringComparison.Ordinal ), def.Id );
		}
	}

	[TestMethod]
	public void ReportForACountedHumanMatchSubmitsStatsAndPersists()
	{
		var state = new ProgressState();
		var report = ProgressReport.Build( Outcome( PlainWinBySeat0(), MatchMode.VsAiNormal ), state, automated: false );

		Assert.IsTrue( report.Counted );
		Assert.IsFalse( report.Automated );
		Assert.IsTrue( report.Persist );
		CollectionAssert.Contains( report.NewlyUnlocked.ToList(), Achievements.FirstWinId );
		Assert.IsTrue( report.StatsToSubmit.Any( s => s.Key == "vs_ai_normal.games_won" && s.Amount == 1 ) );
		CollectionAssert.AreEqual( report.NewlyUnlocked.ToList(), report.AchievementsToUnlock.ToList() );
		Assert.AreEqual( 2, report.Progress.TotalShipsSunk );
		Assert.AreEqual( 0, state.TotalShipsSunk, "the input is never changed" );
	}

	[TestMethod]
	public void AnEditedSaveFileUnlocksNothingOnTheService()
	{
		var edited = ProgressWith( MapPresets.AllIds.ToArray() );
		edited.TotalShipsSunk = 5000;
		foreach ( var def in Achievements.All )
		{
			edited.UnlockedAchievements.Add( def.Id );
		}

		var nothingConfirmed = new ServiceRecord( new string[0], new Dictionary<string, double>() );
		foreach ( var confirmed in new[] { null, nothingConfirmed } )
		{
			var report = ProgressReport.Build( Outcome( PlainWinBySeat0() ), edited, automated: false, confirmed );
			CollectionAssert.AreEqual( new[] { Achievements.FirstMatchId, Achievements.FirstWinId, Achievements.UntouchedId, Achievements.PerfectAdmiralId }, report.AchievementsToUnlock.ToList(), "only what this match proves" );
		}
	}

	[TestMethod]
	public void AnUnlockTheServiceNeverGotIsEarnedAgain()
	{
		var state = new ProgressState();
		state.UnlockedAchievements.Add( Achievements.FirstWinId );
		var confirmed = new ServiceRecord( new[] { Achievements.FirstMatchId, Achievements.UntouchedId, Achievements.PerfectAdmiralId }, new Dictionary<string, double>() );
		var report = ProgressReport.Build( Outcome( PlainWinBySeat0() ), state, automated: false, confirmed );
		CollectionAssert.AreEqual( new[] { Achievements.FirstWinId }, report.NewlyUnlocked.ToList() );
		CollectionAssert.AreEqual( new[] { Achievements.FirstWinId }, report.AchievementsToUnlock.ToList() );
	}

	[TestMethod]
	public void ReportForALossStillSubmitsAndPersists()
	{
		var report = ProgressReport.Build( Outcome( PlainWinBySeat0(), seat: 1 ), new ProgressState(), automated: false );

		Assert.IsTrue( report.Persist );
		CollectionAssert.AreEqual( new[] { Achievements.FirstMatchId }, report.NewlyUnlocked.ToList() );
		CollectionAssert.AreEqual( new[] { Achievements.FirstMatchId }, report.AchievementsToUnlock.ToList() );
		Assert.IsTrue( report.StatsToSubmit.Any( s => s.Key == "vs_ai_easy.games_played" ) );
	}

	[TestMethod]
	public void ReportForAnUnverifiedOnlineMatchDoesNothing()
	{
		var state = new ProgressState();
		state.UnlockedAchievements.Add( Achievements.FirstWinId );
		var report = ProgressReport.Build( Outcome( PlainWinBySeat0(), MatchMode.Online, verified: false ), state, automated: false );

		Assert.IsFalse( report.Counted );
		Assert.IsFalse( report.Persist );
		Assert.AreEqual( 0, report.NewlyUnlocked.Count );
		Assert.AreEqual( 0, report.StatsToSubmit.Count );
		Assert.AreEqual( 0, report.AchievementsToUnlock.Count, "an unverified result sends nothing, not even old unlocks" );
	}

	[TestMethod]
	public void ReportForAVerifiedOnlineWinSubmitsOnlineStats()
	{
		var report = ProgressReport.Build( Outcome( PlainWinBySeat0(), MatchMode.Online, verified: true ), new ProgressState(), automated: false );

		Assert.IsTrue( report.Persist );
		CollectionAssert.Contains( report.NewlyUnlocked.ToList(), Achievements.OnlineWinId );
		Assert.IsTrue( report.StatsToSubmit.All( s => s.Key.StartsWith( "online.", System.StringComparison.Ordinal ) ) );
	}

	[TestMethod]
	public void ReportForAnAutomatedMatchShowsUnlocksButNeitherSavesNorSends()
	{
		var report = ProgressReport.Build( Outcome( PlainWinBySeat0() ), new ProgressState(), automated: true );

		Assert.IsTrue( report.Automated );
		Assert.IsTrue( report.Counted );
		Assert.IsFalse( report.Persist );
		CollectionAssert.Contains( report.NewlyUnlocked.ToList(), Achievements.FirstWinId, "the result screen can still show what it would unlock" );
		Assert.AreEqual( 0, report.StatsToSubmit.Count );
		Assert.AreEqual( 0, report.AchievementsToUnlock.Count );
	}

	[TestMethod]
	public void ReportRefusesBadInput()
	{
		var outcome = Outcome( PlainWinBySeat0() );
		Assert.ThrowsExactly<ArgumentNullException>( () => ProgressReport.Build( null!, new ProgressState(), false ) );
		Assert.ThrowsExactly<ArgumentNullException>( () => ProgressReport.Build( outcome, null!, false ) );

		var m = new MatchEngine( new MatchSettings( Rules(), Grid, 7, "open" ) );
		m.Start();
		Assert.ThrowsExactly<ArgumentException>( () => ProgressReport.Build( Outcome( m.ToRecord() ), new ProgressState(), false ) );
	}

	private static ProgressState ProgressWith( params string[] wonMaps )
	{
		var state = new ProgressState();
		foreach ( var map in wonMaps )
		{
			state.WonMaps.Add( map );
		}

		return state;
	}
}
