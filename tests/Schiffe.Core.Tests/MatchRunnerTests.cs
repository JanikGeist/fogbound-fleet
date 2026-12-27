using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

[TestClass]
public class MatchRunnerTests
{
	private static ISeatController RandomShooter( ulong seed )
	{
		var rng = new DeterministicRng( seed );
		return DelegateSeatController.FromSingle( board =>
		{
			var cells = new List<Coord>();
			foreach ( var c in board.Shape.AllCells )
			{
				if ( board.CanTarget( c ) )
				{
					cells.Add( c );
				}
			}

			return cells[rng.NextInt( cells.Count )];
		} );
	}

	private static MatchRunner Build( RuleSet rules, GridShape grid, ulong seed, List<MatchEvent>? events = null )
	{
		var rng = new DeterministicRng( seed, 7 );
		var keepers = new IFleetKeeper[2];
		for ( var i = 0; i < 2; i++ )
		{
			Assert.IsTrue( RandomPlacer.TryPlace( grid, rules, rng, out var fleet ) );
			keepers[i] = new LocalFleetKeeper( grid, rules, fleet );
		}

		var match = new MatchEngine( new MatchSettings( rules, grid, seed, "run-" + seed ) );
		return new MatchRunner( match, keepers, new[] { RandomShooter( seed * 2 + 1 ), RandomShooter( seed * 2 + 2 ) }, events is null ? null : events.Add );
	}

	[TestMethod]
	public void AllPresetsFinishWithRandomShootersAndReplayIdentically()
	{
		var finished = 0;
		var winners = new int[2];
		foreach ( var map in MapPresets.All() )
		{
			foreach ( var rules in RuleSetPresets.All() )
			{
				for ( ulong seed = 1; seed <= 40; seed++ )
				{
					var runner = Build( rules, map, seed );
					runner.RunToEnd();
					var m = runner.Match;
					Assert.AreEqual( MatchPhase.Finished, m.Phase );
					Assert.AreEqual( FinishReason.FleetDestroyed, m.Reason );
					Assert.AreEqual( 0, m.ShipsAfloat( 1 - m.Winner ) );
					Assert.IsTrue( m.ShipsAfloat( m.Winner ) > 0 );
					finished++;
					winners[m.Winner]++;

					var json = m.ToRecord().ToJson();
					var parsed = MatchRecord.FromJson( json );
					Assert.AreEqual( json, parsed.ToJson() );
					var replay = MatchReplayer.Replay( parsed );
					Assert.IsTrue( replay.Success );
					Assert.AreEqual( m.Winner, replay.Match.Winner );
					Assert.AreEqual( m.TurnNumber, replay.Match.TurnNumber );
					Assert.AreEqual( m.ToRecord().ToJson(), replay.Match.ToRecord().ToJson() );
					for ( var s = 0; s < 2; s++ )
					{
						Assert.AreEqual( m.ShipsAfloat( s ), replay.Match.ShipsAfloat( s ) );
						Assert.AreEqual( m.TargetBoardOf( s ).ShotsFired, replay.Match.TargetBoardOf( s ).ShotsFired );
					}
				}
			}
		}

		Assert.AreEqual( 24 * 40, finished );
		Assert.IsTrue( winners[0] > 0 && winners[1] > 0 );
	}

	[TestMethod]
	public void EveryRevealModeAndShotPolicyFinishes()
	{
		foreach ( var reveal in new[] { RevealOnSunk.ClassAndPosition, RevealOnSunk.ClassOnly, RevealOnSunk.Nothing } )
		{
			foreach ( var policy in new[] { ShotPolicy.One, ShotPolicy.Salvo, ShotPolicy.Fixed( 3 ) } )
			{
				for ( ulong seed = 1; seed <= 10; seed++ )
				{
					var rules = RuleSetPresets.Classic();
					rules.RevealOnSunk = reveal;
					rules.ShotPolicy = policy;
					rules.ExtraShotOnHit = policy.Kind == ShotPolicyKind.One && seed % 2 == 0;
					var runner = Build( rules, MapPresets.OpenSea, seed );
					runner.RunToEnd();
					Assert.AreEqual( MatchPhase.Finished, runner.Match.Phase );
				}
			}
		}
	}

	[TestMethod]
	public void RunnerForwardsEventsInOrder()
	{
		var events = new List<MatchEvent>();
		var runner = Build( RuleSetPresets.FullFleet(), MapPresets.OpenSea, 3, events );
		runner.RunToEnd();
		Assert.IsInstanceOfType<PhaseChanged>( events[0] );
		Assert.IsInstanceOfType<MatchFinished>( events[^1] );
		var fired = events.OfType<ShotFired>().Count();
		Assert.AreEqual( fired, events.OfType<ShotResolved>().Count() );
		Assert.AreEqual( runner.Match.TargetBoardOf( 0 ).ShotsFired + runner.Match.TargetBoardOf( 1 ).ShotsFired, fired );
		Assert.AreEqual( 10, events.OfType<ShipSunk>().Count( e => e.Defender == 1 - runner.Match.Winner ) );
	}

	[TestMethod]
	public void RunnerGuards()
	{
		var runner = Build( RuleSetPresets.Classic(), MapPresets.OpenSea, 5 );
		Assert.ThrowsExactly<InvalidOperationException>( () => runner.PlayTurn() );
		var match = runner.Match;
		Assert.ThrowsExactly<ArgumentException>( () => new MatchRunner( match, new IFleetKeeper[1], new ISeatController[2] ) );
		runner.Begin();
		Assert.AreEqual( SeatKind.Ai, RandomShooter( 1 ).Kind );
		Assert.ThrowsExactly<InvalidOperationException>( () => runner.RunToEnd( 2 ) );

		// a controller that cheats is a driver bug: rejected, reported by exception
		var cheat = new DelegateSeatController( ( b, r, n ) => new[] { new Coord( 99, 99 ) }, SeatKind.LocalHuman );
		var bad = new MatchRunner( new MatchEngine( new MatchSettings( RuleSetPresets.Classic(), MapPresets.OpenSea, 1, "x" ) ), new IFleetKeeper[]
		{
			Keeper(), Keeper(),
		}, new[] { cheat, cheat } );
		Assert.ThrowsExactly<InvalidOperationException>( () => bad.RunToEnd() );
	}

	private static IFleetKeeper Keeper()
	{
		Assert.IsTrue( RandomPlacer.TryPlace( MapPresets.OpenSea, RuleSetPresets.Classic(), new DeterministicRng( 4 ), out var f ) );
		return new LocalFleetKeeper( MapPresets.OpenSea, RuleSetPresets.Classic(), f );
	}

	[TestMethod]
	public void FromSingleGivesDistinctPicksForSalvo()
	{
		var calls = 0;
		var ctrl = DelegateSeatController.FromSingle( b =>
		{
			var cell = b.Shape.AllCells.First( b.CanTarget );
			calls++;
			return cell;
		}, SeatKind.LocalHuman );
		var rules = RuleSetPresets.Salvo();
		var board = new TargetBoard( MapPresets.OpenSea, rules );
		var picks = ctrl.ChooseTargets( board, rules, 4 );
		Assert.AreEqual( 4, picks.Distinct().Count() );
		Assert.AreEqual( 4, calls );
		Assert.AreEqual( 0, board.ShotsFired );
		Assert.AreEqual( SeatKind.LocalHuman, ctrl.Kind );
		// a picker that repeats itself is passed through (the match rejects it)
		var dumb = DelegateSeatController.FromSingle( _ => new Coord( 0, 0 ) );
		Assert.AreEqual( 2, dumb.ChooseTargets( board, rules, 2 ).Count );
	}

	[TestMethod]
	public void RecordRoundTripKeepsEverything()
	{
		var rules = RuleSetPresets.FullFleet();
		rules.TurnTimerSeconds = 20;
		rules.PlacementTimerSeconds = 90;
		var runner = Build( rules, MapPresets.Atoll, 11 );
		runner.Begin();
		runner.PlayTurn();
		runner.Match.TimeOut( runner.Match.CurrentSeat );
		runner.Match.Forfeit( 0 );
		var record = runner.Match.ToRecord();
		var parsed = MatchRecord.FromJson( record.ToJson() );
		Assert.AreEqual( "run-11", parsed.Settings.MatchId );
		Assert.AreEqual( 11UL, parsed.Settings.Seed );
		Assert.AreEqual( 20, parsed.Settings.Rules.TurnTimerSeconds );
		Assert.AreEqual( 90, parsed.Settings.Rules.PlacementTimerSeconds );
		Assert.AreEqual( rules.Id, parsed.Settings.Rules.Id );
		Assert.AreEqual( rules.ShipCount, parsed.Settings.Rules.ShipCount );
		Assert.AreEqual( MapPresets.Atoll.LandCount, parsed.Settings.Grid.LandCount );
		Assert.AreEqual( 1, parsed.Winner );
		Assert.AreEqual( FinishReason.Forfeit, parsed.Reason );
		Assert.AreEqual( record.Commands.Count, parsed.Commands.Count );
		Assert.IsTrue( MatchReplayer.Replay( parsed ).Success );

		var big = new MatchRecord( new MatchSettings( rules, MapPresets.OpenSea, ulong.MaxValue, "max" ), Array.Empty<MatchCommand>(), null, null );
		Assert.AreEqual( ulong.MaxValue, MatchRecord.FromJson( big.ToJson() ).Settings.Seed );
	}

	[TestMethod]
	public void ReplayDetectsTamperedRecords()
	{
		var runner = Build( RuleSetPresets.Classic(), MapPresets.OpenSea, 2 );
		runner.RunToEnd();
		var rec = runner.Match.ToRecord();

		var wrongWinner = rec with { Winner = 1 - rec.Winner };
		var r1 = MatchReplayer.Replay( wrongWinner );
		Assert.AreEqual( -1, r1.FailedIndex );
		Assert.IsFalse( r1.OutcomeMatches );
		Assert.IsFalse( r1.Success );

		var cmds = rec.Commands.ToList();
		cmds.Insert( 5, new StartCommand() );
		var r2 = MatchReplayer.Replay( rec with { Commands = cmds } );
		Assert.AreEqual( 5, r2.FailedIndex );
		Assert.AreEqual( RejectReason.WrongPhase, r2.Rejection );
		Assert.IsFalse( r2.Success );

		var unfinished = new MatchRecord( rec.Settings, rec.Commands.Take( 6 ).ToArray(), null, null );
		Assert.IsTrue( MatchReplayer.Replay( unfinished ).Success );
		Assert.IsFalse( MatchReplayer.Replay( unfinished with { Winner = 0, Reason = FinishReason.Forfeit } ).Success );
	}

	[TestMethod]
	public void BadJsonIsAFormatException()
	{
		var good = Build( RuleSetPresets.Classic(), MapPresets.OpenSea, 2 );
		good.Begin();
		var json = good.Match.ToRecord().ToJson();
		Assert.ThrowsExactly<FormatException>( () => MatchRecord.FromJson( "not json" ) );
		Assert.ThrowsExactly<FormatException>( () => MatchRecord.FromJson( "{}" ) );
		Assert.ThrowsExactly<FormatException>( () => MatchRecord.FromJson( json.Replace( "\"format\":1", "\"format\":2" ) ) );
		Assert.ThrowsExactly<FormatException>( () => MatchRecord.FromJson( json.Replace( "\"start\"", "\"bogus\"" ) ) );
		Assert.ThrowsExactly<FormatException>( () => MatchRecord.FromJson( json.Replace( "NoEdgeContact", "x" ).Replace( "Allowed", "x" ) ) );
	}
}
