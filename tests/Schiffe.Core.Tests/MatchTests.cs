using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

[TestClass]
public class MatchTests
{
	private static readonly GridShape Grid = new( 10, 10, new[] { new Coord( 9, 9 ) } );

	private static Coord C( string s )
	{
		Assert.IsTrue( Coord.TryParse( s, out var c ) );
		return c;
	}

	private static MatchEngine NewMatch( RuleSet? rules = null, ulong seed = 1 ) => new( new MatchSettings( rules ?? RuleSetPresets.Classic(), Grid, seed, "m" ) );

	private static MatchEngine InBattle( RuleSet? rules = null, int first = 0 )
	{
		var m = NewMatch( rules );
		var n = m.Settings.Rules.ShipCount;
		Assert.IsTrue( m.Start().IsAccepted );
		Assert.IsTrue( m.CommitFleet( 0, n ).IsAccepted );
		Assert.IsTrue( m.CommitFleet( 1, n ).IsAccepted );
		Assert.IsTrue( m.SetStartingSeat( first ).IsAccepted );
		m.DrainEvents();
		return m;
	}

	private static void AssertRejected( CommandResult r, RejectReason reason ) => Assert.AreEqual( reason, r.Reason );

	private static void AssertNoChange( MatchEngine m, Func<CommandResult> command, RejectReason reason )
	{
		m.DrainEvents();
		var before = m.ToRecord().ToJson();
		var phase = m.Phase;
		var step = m.Step;
		AssertRejected( command(), reason );
		Assert.AreEqual( before, m.ToRecord().ToJson() );
		Assert.AreEqual( phase, m.Phase );
		Assert.AreEqual( step, m.Step );
		Assert.AreEqual( 0, m.DrainEvents().Count );
	}

	[TestMethod]
	public void WalksThroughPhasesAndEmitsEvents()
	{
		var m = NewMatch();
		Assert.AreEqual( MatchPhase.Setup, m.Phase );
		m.Start();
		m.CommitFleet( 1, 5 );
		Assert.IsTrue( m.IsCommitted( 1 ) );
		Assert.IsFalse( m.IsCommitted( 0 ) );
		Assert.AreEqual( MatchPhase.Placement, m.Phase );
		m.CommitFleet( 0, 5 );
		Assert.AreEqual( MatchPhase.CoinToss, m.Phase );
		m.TossCoin();
		Assert.AreEqual( MatchPhase.Battle, m.Phase );
		Assert.AreEqual( BattleStep.AwaitingShot, m.Step );
		Assert.AreEqual( m.StartingSeat, m.CurrentSeat );
		Assert.AreEqual( 1, m.TurnNumber );
		Assert.AreEqual( 1, m.ShotsRequired );
		var ev = m.DrainEvents();
		Assert.AreEqual( 0, m.DrainEvents().Count );
		CollectionAssert.AreEqual(
			new MatchEvent[]
			{
				new PhaseChanged( MatchPhase.Setup, MatchPhase.Placement ),
				new PhaseChanged( MatchPhase.Placement, MatchPhase.CoinToss ),
				new PhaseChanged( MatchPhase.CoinToss, MatchPhase.Battle ),
				new TurnStarted( m.StartingSeat, 1, 1, TurnCause.Start ),
			},
			ev.ToArray() );
	}

	[TestMethod]
	public void OfflineTossIsDeterministicPerSeed()
	{
		var seats = new HashSet<int>();
		for ( ulong seed = 0; seed < 20; seed++ )
		{
			var a = NewMatch( seed: seed );
			var b = NewMatch( seed: seed );
			foreach ( var m in new[] { a, b } )
			{
				m.Start();
				m.CommitFleet( 0, 5 );
				m.CommitFleet( 1, 5 );
				m.TossCoin();
			}

			Assert.AreEqual( a.StartingSeat, b.StartingSeat );
			Assert.AreEqual( new DeterministicRng( seed ).NextInt( 2 ), a.StartingSeat );
			seats.Add( a.StartingSeat );
		}

		Assert.AreEqual( 2, seats.Count );
	}

	[TestMethod]
	public void SetupAndPlacementRejections()
	{
		var m = NewMatch();
		AssertNoChange( m, () => m.CommitFleet( 0, 5 ), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.TossCoin(), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.SetStartingSeat( 0 ), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.Fire( 0, C( "A1" ) ), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.Forfeit( 0 ), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.TimeOut( 0 ), RejectReason.WrongPhase );
		m.Start();
		AssertNoChange( m, () => m.Start(), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.CommitFleet( 2, 5 ), RejectReason.InvalidSeat );
		AssertNoChange( m, () => m.CommitFleet( 0, 4 ), RejectReason.WrongShipCount );
		m.CommitFleet( 0, 5 );
		AssertNoChange( m, () => m.CommitFleet( 0, 5 ), RejectReason.AlreadyCommitted );
		m.CommitFleet( 1, 5 );
		AssertNoChange( m, () => m.CommitFleet( 1, 5 ), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.SetStartingSeat( 3 ), RejectReason.InvalidSeat );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => m.ShipsAfloat( 2 ) );
	}

	[TestMethod]
	public void FireRejections()
	{
		var m = InBattle();
		AssertNoChange( m, () => m.Fire( 5, C( "A1" ) ), RejectReason.InvalidSeat );
		AssertNoChange( m, () => m.Fire( 1, C( "A1" ) ), RejectReason.NotYourTurn );
		AssertNoChange( m, () => m.Fire( 0, new Coord( 10, 0 ) ), RejectReason.OutOfGrid );
		AssertNoChange( m, () => m.Fire( 0, new Coord( -1, 0 ) ), RejectReason.OutOfGrid );
		AssertNoChange( m, () => m.Fire( 0, new Coord( 9, 9 ) ), RejectReason.OnLand );
		AssertNoChange( m, () => m.FireSalvo( 0, new[] { C( "A1" ), C( "A2" ) } ), RejectReason.WrongShotCount );
		AssertNoChange( m, () => m.FireSalvo( 0, Array.Empty<Coord>() ), RejectReason.WrongShotCount );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), ShotResult.Miss ), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.TimeOut( 1 ), RejectReason.NotYourTurn );
		AssertNoChange( m, () => m.TimeOut( 7 ), RejectReason.InvalidSeat );
		AssertNoChange( m, () => m.TimeOut( 0 ), RejectReason.TimerDisabled );

		Assert.IsTrue( m.Fire( 0, C( "A1" ) ).IsAccepted );
		AssertNoChange( m, () => m.Fire( 0, C( "A2" ) ), RejectReason.WrongPhase );
		Assert.IsTrue( m.Resolve( 1, C( "A1" ), ShotResult.Miss ).IsAccepted );
		Assert.IsTrue( m.Fire( 1, C( "A1" ) ).IsAccepted );
		m.Resolve( 0, C( "A1" ), ShotResult.Miss );
		AssertNoChange( m, () => m.Fire( 0, C( "A1" ) ), RejectReason.AlreadyShot );
	}

	[TestMethod]
	public void ResolveRejections()
	{
		var m = InBattle();
		m.Fire( 0, C( "C3" ) );
		AssertNoChange( m, () => m.Resolve( 0, C( "C3" ), ShotResult.Miss ), RejectReason.WrongResolver );
		AssertNoChange( m, () => m.Resolve( 4, C( "C3" ), ShotResult.Miss ), RejectReason.InvalidSeat );
		AssertNoChange( m, () => m.Resolve( 1, C( "C4" ), ShotResult.Miss ), RejectReason.WrongTarget );
		AssertNoChange( m, () => m.Start(), RejectReason.WrongPhase );
		AssertNoChange( m, () => m.TimeOut( 0 ), RejectReason.WrongPhase );
		// reveal mode ClassAndPosition: a sunk result needs class + placement
		AssertNoChange( m, () => m.Resolve( 1, C( "C3" ), ShotResult.Sunk() ), RejectReason.InconsistentResult );
		AssertNoChange( m, () => m.Resolve( 1, C( "C3" ), ShotResult.Sunk( new ShipClassId( "destroyer" ) ) ), RejectReason.InconsistentResult );
		AssertNoChange( m, () => m.Resolve( 1, C( "C3" ), ShotResult.Sunk( new ShipClassId( "ghost" ), Ship( "ghost", "C3", Orientation.Horizontal, 2 ) ) ), RejectReason.InconsistentResult );
		// placement without recorded hits
		AssertNoChange( m, () => m.Resolve( 1, C( "C3" ), SunkResult( "destroyer", "C3", Orientation.Horizontal, 2 ) ), RejectReason.InconsistentResult );
		// wrong ships afloat claim
		AssertNoChange( m, () => m.Resolve( 1, C( "C3" ), ShotResult.Miss, 4 ), RejectReason.InconsistentResult );
		Assert.IsTrue( m.Resolve( 1, C( "C3" ), ShotResult.Hit, 5 ).IsAccepted );
	}

	private static ShipPlacement Ship( string id, string origin, Orientation o, int len ) => new( new ShipClassId( id ), C( origin ), o, len );

	private static ShotResult SunkResult( string id, string origin, Orientation o, int len ) => ShotResult.Sunk( new ShipClassId( id ), Ship( id, origin, o, len ) );

	[TestMethod]
	public void SunkPlacementIsCheckedAgainstTheBoard()
	{
		var m = InBattle( RuleSetPresets.Classic() );
		// seat 0 shoots A1 (hit), seat 1 wastes a shot, seat 0 shoots B1 — extra shot not in classic
		m.Fire( 0, C( "A1" ) );
		m.Resolve( 1, C( "A1" ), ShotResult.Hit );
		m.Fire( 1, C( "J1" ) );
		m.Resolve( 0, C( "J1" ), ShotResult.Miss );
		m.Fire( 0, C( "B1" ) );
		AssertNoChange( m, () => m.Resolve( 1, C( "B1" ), SunkResult( "destroyer", "B1", Orientation.Horizontal, 2 ) ), RejectReason.InconsistentResult ); // C1 unknown
		AssertNoChange( m, () => m.Resolve( 1, C( "B1" ), SunkResult( "destroyer", "A1", Orientation.Horizontal, 3 ) ), RejectReason.InconsistentResult ); // wrong length
		AssertNoChange( m, () => m.Resolve( 1, C( "B1" ), SunkResult( "destroyer", "A2", Orientation.Horizontal, 2 ) ), RejectReason.InconsistentResult ); // doesn't cover the shot
		AssertNoChange( m, () => m.Resolve( 1, C( "B1" ), ShotResult.Sunk( new ShipClassId( "destroyer" ), Ship( "cruiser", "A1", Orientation.Horizontal, 2 ) ) ), RejectReason.InconsistentResult );
		AssertNoChange( m, () => m.Resolve( 1, C( "B1" ), SunkResult( "destroyer", "A1", Orientation.Horizontal, 2 ), 3 ), RejectReason.InconsistentResult );
		Assert.IsTrue( m.Resolve( 1, C( "B1" ), SunkResult( "destroyer", "A1", Orientation.Horizontal, 2 ) ).IsAccepted );
		Assert.AreEqual( 4, m.ShipsAfloat( 1 ) );
		var ev = m.DrainEvents();
		Assert.IsTrue( ev.OfType<ShipSunk>().Any( e => e.Class == new ShipClassId( "destroyer" ) && e.Placement is not null ) );
		Assert.AreEqual( CellState.Sunk, m.TargetBoardOf( 0 ).StateAt( C( "A1" ) ) );
		// the destroyer is gone: it can't sink twice
		m.Fire( 1, C( "J2" ) );
		m.Resolve( 0, C( "J2" ), ShotResult.Miss );
		m.Fire( 0, C( "A3" ) );
		m.Resolve( 1, C( "A3" ), ShotResult.Hit );
		m.Fire( 1, C( "J3" ) );
		m.Resolve( 0, C( "J3" ), ShotResult.Miss );
		m.Fire( 0, C( "A4" ) );
		AssertNoChange( m, () => m.Resolve( 1, C( "A4" ), SunkResult( "destroyer", "A3", Orientation.Vertical, 2 ) ), RejectReason.InconsistentResult );
		// land / off-grid placements are refused
		AssertNoChange( m, () => m.Resolve( 1, C( "A4" ), SunkResult( "carrier", "A3", Orientation.Vertical, 5 ) ), RejectReason.InconsistentResult );
	}

	[TestMethod]
	public void ClassOnlyRevealRules()
	{
		var rules = RuleSetPresets.Classic();
		rules.RevealOnSunk = RevealOnSunk.ClassOnly;
		var m = InBattle( rules );
		m.Fire( 0, C( "A1" ) );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), SunkResult( "destroyer", "A1", Orientation.Horizontal, 2 ) ), RejectReason.InconsistentResult );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), ShotResult.Sunk() ), RejectReason.InconsistentResult );
		Assert.IsTrue( m.Resolve( 1, C( "A1" ), ShotResult.Sunk( new ShipClassId( "destroyer" ) ) ).IsAccepted );
		Assert.AreEqual( 4, m.ShipsAfloat( 1 ) );
		Assert.AreEqual( 1, m.TargetBoardOf( 0 ).SunkShipCount );
	}

	[TestMethod]
	public void NothingRevealNeedsShipsAfloat()
	{
		var rules = RuleSetPresets.Classic();
		rules.RevealOnSunk = RevealOnSunk.Nothing;
		var m = InBattle( rules );
		m.Fire( 0, C( "A1" ) );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), ShotResult.Hit ), RejectReason.MissingShipsAfloat );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), ShotResult.Sunk( new ShipClassId( "destroyer" ) ), 4 ), RejectReason.InconsistentResult );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), ShotResult.Miss, 4 ), RejectReason.InconsistentResult );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), ShotResult.Hit, 3 ), RejectReason.InconsistentResult );
		AssertNoChange( m, () => m.Resolve( 1, C( "A1" ), ShotResult.Hit, 6 ), RejectReason.InconsistentResult );
		Assert.IsTrue( m.Resolve( 1, C( "A1" ), ShotResult.Hit, 4 ).IsAccepted );
		Assert.AreEqual( 4, m.ShipsAfloat( 1 ) );
		Assert.AreEqual( 5, m.TargetBoardOf( 0 ).RemainingShips.Count );
	}

	[TestMethod]
	public void NothingRevealEndsWithShipsAfloatZero()
	{
		var rules = RuleSetPresets.Classic();
		rules.RevealOnSunk = RevealOnSunk.Nothing;
		rules.Fleet = new List<FleetEntry> { new( RuleSetPresets.Destroyer, 1 ) };
		var m = InBattle( rules );
		m.Fire( 0, C( "A1" ) );
		m.Resolve( 1, C( "A1" ), ShotResult.Hit, 1 );
		m.Fire( 1, C( "J1" ) );
		m.Resolve( 0, C( "J1" ), ShotResult.Miss, 1 );
		m.Fire( 0, C( "B1" ) );
		Assert.IsTrue( m.Resolve( 1, C( "B1" ), ShotResult.Hit, 0 ).IsAccepted );
		Assert.AreEqual( MatchPhase.Finished, m.Phase );
		Assert.AreEqual( 0, m.Winner );
		Assert.AreEqual( FinishReason.FleetDestroyed, m.Reason );
	}

	[TestMethod]
	public void ExtraShotOnHitKeepsTheTurn()
	{
		var m = InBattle( RuleSetPresets.FullFleet() );
		m.Fire( 0, C( "A1" ) );
		m.Resolve( 1, C( "A1" ), ShotResult.Hit );
		Assert.AreEqual( 0, m.CurrentSeat );
		var last = m.DrainEvents().OfType<TurnStarted>().Last();
		Assert.AreEqual( TurnCause.ExtraShot, last.Cause );
		Assert.AreEqual( 2, last.TurnNumber );
		m.Fire( 0, C( "A2" ) );
		m.Resolve( 1, C( "A2" ), ShotResult.Miss );
		Assert.AreEqual( 1, m.CurrentSeat );
		Assert.AreEqual( TurnCause.Alternate, m.DrainEvents().OfType<TurnStarted>().Last().Cause );
	}

	[TestMethod]
	public void SalvoShotCountFollowsShipsAfloatAndResolvesInOrder()
	{
		var m = InBattle( RuleSetPresets.Salvo() );
		Assert.AreEqual( 5, m.ShotsRequired );
		AssertNoChange( m, () => m.Fire( 0, C( "A1" ) ), RejectReason.WrongShotCount );
		var targets = new[] { C( "A1" ), C( "B1" ), C( "C1" ), C( "D1" ), C( "E1" ) };
		AssertNoChange( m, () => m.FireSalvo( 0, new[] { C( "A1" ), C( "B1" ), C( "C1" ), C( "D1" ), C( "A1" ) } ), RejectReason.DuplicateTarget );
		AssertNoChange( m, () => m.FireSalvo( 0, new[] { C( "A1" ), C( "B1" ), C( "C1" ), C( "D1" ), new Coord( 9, 9 ) } ), RejectReason.OnLand );
		Assert.IsTrue( m.FireSalvo( 0, targets ).IsAccepted );
		Assert.AreEqual( 5, m.PendingShots );
		Assert.AreEqual( 1, m.Resolver );
		var fired = m.DrainEvents().OfType<ShotFired>().ToArray();
		CollectionAssert.AreEqual( targets, fired.Select( f => f.Target ).ToArray() );
		CollectionAssert.AreEqual( new[] { 0, 1, 2, 3, 4 }, fired.Select( f => f.Index ).ToArray() );
		AssertNoChange( m, () => m.Resolve( 1, C( "B1" ), ShotResult.Miss ), RejectReason.WrongTarget );
		for ( var i = 0; i < targets.Length; i++ )
		{
			Assert.AreEqual( targets[i], m.NextPendingShot );
			Assert.AreEqual( 0, m.CurrentSeat );
			Assert.IsTrue( m.Resolve( 1, targets[i], ShotResult.Miss ).IsAccepted );
		}

		Assert.AreEqual( 1, m.CurrentSeat );
		Assert.AreEqual( 0, m.PendingShots );
	}

	[TestMethod]
	public void SalvoShrinksAsShipsSink()
	{
		var m = InBattle( RuleSetPresets.Salvo() );
		// seat 0's volley: A1 hit, rest miss. seat 1 fires 5 then seat 0 loses its destroyer.
		m.FireSalvo( 0, new[] { C( "A1" ), C( "B1" ), C( "C1" ), C( "D1" ), C( "E1" ) } );
		foreach ( var c in new[] { "A1", "B1", "C1", "D1", "E1" } )
		{
			m.Resolve( 1, C( c ), c == "A1" ? ShotResult.Hit : ShotResult.Miss );
		}

		Assert.AreEqual( 1, m.CurrentSeat );
		m.FireSalvo( 1, new[] { C( "A1" ), C( "B1" ), C( "C1" ), C( "D1" ), C( "E1" ) } );
		m.Resolve( 0, C( "A1" ), ShotResult.Hit );
		m.Resolve( 0, C( "B1" ), SunkResult( "destroyer", "A1", Orientation.Horizontal, 2 ) );
		Assert.AreEqual( 4, m.ShipsAfloat( 0 ) );
		foreach ( var c in new[] { "C1", "D1", "E1" } )
		{
			m.Resolve( 0, C( c ), ShotResult.Miss );
		}

		Assert.AreEqual( 0, m.CurrentSeat );
		Assert.AreEqual( 4, m.ShotsRequired );
		Assert.AreEqual( 5, m.ShipsAfloat( 1 ) );
	}

	[TestMethod]
	public void FixedPolicyNeedsExactCount()
	{
		var rules = RuleSetPresets.Classic();
		rules.ShotPolicy = ShotPolicy.Fixed( 2 );
		var m = InBattle( rules );
		AssertNoChange( m, () => m.Fire( 0, C( "A1" ) ), RejectReason.WrongShotCount );
		Assert.IsTrue( m.FireSalvo( 0, new[] { C( "A1" ), C( "B1" ) } ).IsAccepted );
		m.Resolve( 1, C( "A1" ), ShotResult.Hit );
		Assert.AreEqual( 0, m.CurrentSeat ); // no extra shot with multi-shot policies
		m.Resolve( 1, C( "B1" ), ShotResult.Hit );
		Assert.AreEqual( 1, m.CurrentSeat );
	}

	[TestMethod]
	public void SalvoStopsWhenFleetDiesMidVolley()
	{
		var rules = RuleSetPresets.Classic();
		rules.ShotPolicy = ShotPolicy.Fixed( 3 );
		rules.Fleet = new List<FleetEntry> { new( RuleSetPresets.Destroyer, 1 ) };
		var m = InBattle( rules );
		m.FireSalvo( 0, new[] { C( "A1" ), C( "B1" ), C( "C1" ) } );
		m.Resolve( 1, C( "A1" ), ShotResult.Hit );
		Assert.IsTrue( m.Resolve( 1, C( "B1" ), SunkResult( "destroyer", "A1", Orientation.Horizontal, 2 ) ).IsAccepted );
		Assert.AreEqual( MatchPhase.Finished, m.Phase );
		Assert.AreEqual( 0, m.Winner );
		Assert.AreEqual( 0, m.PendingShots );
		AssertNoChange( m, () => m.Resolve( 1, C( "C1" ), ShotResult.Miss ), RejectReason.WrongPhase );
	}

	[TestMethod]
	public void SalvoWithFewerTargetableCellsThanShots()
	{
		var rules = RuleSetPresets.Classic();
		rules.ShotPolicy = ShotPolicy.Fixed( 4 );
		rules.Fleet = new List<FleetEntry> { new( new Fleets.ShipClassDef( "dot", 1 ), 1 ) };
		var grid = new GridShape( 2, 1 );
		var m = new MatchEngine( new MatchSettings( rules, grid, 1, "tiny" ) );
		m.Start();
		m.CommitFleet( 0, 1 );
		m.CommitFleet( 1, 1 );
		m.SetStartingSeat( 0 );
		Assert.AreEqual( 4, m.ShotsRequired );
		Assert.IsTrue( m.FireSalvo( 0, new[] { new Coord( 0, 0 ), new Coord( 1, 0 ) } ).IsAccepted );
	}

	[TestMethod]
	public void ForfeitEndsInAnyActivePhase()
	{
		var placement = NewMatch();
		placement.Start();
		Assert.IsTrue( placement.Forfeit( 0 ).IsAccepted );
		Assert.AreEqual( 1, placement.Winner );
		Assert.AreEqual( FinishReason.Forfeit, placement.Reason );
		AssertNoChange( placement, () => placement.Forfeit( 1 ), RejectReason.WrongPhase );
		AssertNoChange( placement, () => placement.Fire( 1, C( "A1" ) ), RejectReason.WrongPhase );

		var toss = NewMatch();
		toss.Start();
		toss.CommitFleet( 0, 5 );
		toss.CommitFleet( 1, 5 );
		toss.Forfeit( 1 );
		Assert.AreEqual( 0, toss.Winner );

		var battle = InBattle();
		battle.Fire( 0, C( "A1" ) );
		AssertNoChange( battle, () => battle.Forfeit( 9 ), RejectReason.InvalidSeat );
		battle.Forfeit( 0 );
		Assert.AreEqual( 1, battle.Winner );
		Assert.AreEqual( -1, battle.CurrentSeat );
		Assert.AreEqual( 0, battle.PendingShots );
		var ev = battle.DrainEvents();
		Assert.AreEqual( new MatchFinished( 1, FinishReason.Forfeit ), ev.Last() );
	}

	[TestMethod]
	public void TimeoutSkipsTheTurn()
	{
		var rules = RuleSetPresets.FullFleet();
		rules.TurnTimerSeconds = 30;
		var m = InBattle( rules );
		m.Fire( 0, C( "A1" ) );
		m.Resolve( 1, C( "A1" ), ShotResult.Hit ); // extra shot for seat 0
		Assert.AreEqual( 0, m.CurrentSeat );
		Assert.IsTrue( m.TimeOut( 0 ).IsAccepted );
		Assert.AreEqual( 1, m.CurrentSeat );
		Assert.AreEqual( BattleStep.AwaitingShot, m.Step );
		Assert.AreEqual( TurnCause.Timeout, m.DrainEvents().OfType<TurnStarted>().Last().Cause );
		Assert.IsTrue( m.TimeOut( 1 ).IsAccepted );
		Assert.AreEqual( 0, m.CurrentSeat );
		Assert.AreEqual( MatchPhase.Battle, m.Phase );
	}

	[TestMethod]
	public void CommandsAreLoggedOnlyWhenAccepted()
	{
		var m = InBattle();
		var n = m.Commands.Count;
		m.Fire( 1, C( "A1" ) );
		Assert.AreEqual( n, m.Commands.Count );
		m.Fire( 0, C( "A1" ) );
		Assert.AreEqual( n + 1, m.Commands.Count );
		Assert.ThrowsExactly<ArgumentException>( () => m.Execute( new UnknownCommand() ) );
		Assert.ThrowsExactly<ArgumentNullException>( () => new MatchEngine( null! ) );
		Assert.ThrowsExactly<ArgumentException>( () => new MatchSettings( new RuleSet(), Grid, 1, "x" ) );
	}

	private sealed record UnknownCommand : MatchCommand;
}
