using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using CoreMatch = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

[TestClass]
public class EmplacementTests
{
	private static readonly GridShape Map = MapPresets.Archipelago;

	private static Coord C( string s ) => Coord.TryParse( s, out var c ) ? c : throw new ArgumentException( s );

	private static string Text( IEnumerable<Coord> cells ) => string.Join( " ", cells );

	private static RuleSet Rules()
	{
		return RuleSetPresets.FleetOrders();
	}

	private static ShipPlacement Ship( string cls, string at, Orientation o ) => new( new ShipClassId( cls ), C( at ), o, RuleSetPresets.Classic().FindClass( new ShipClassId( cls ) )!.Length );

	/// <summary>Carrier A1–E1, battleship A4–D4, cruiser A7–C7, submarine F11–H11, destroyer K10–K11.</summary>
	private static Fleet TestFleet() => new( new[]
	{
		Ship( "carrier", "A1", Orientation.Horizontal ), Ship( "battleship", "A4", Orientation.Horizontal ), Ship( "cruiser", "A7", Orientation.Horizontal ),
		Ship( "submarine", "F11", Orientation.Horizontal ), Ship( "destroyer", "K10", Orientation.Vertical ),
	} );

	/// <summary>Seat 0 attacks (nothing built that acts), seat 1 has the given emplacements. Orders are unlocked, seat 0 has the turn.</summary>
	private sealed class Table
	{
		public readonly CoreMatch Match = new( new MatchSettings( Rules(), Map, 1, "t" ) );
		public readonly IFleetKeeper[] Keepers;
		public readonly List<MatchEvent> Events = new();

		public Table( params Emplacement[] defence )
			: this( true, defence )
		{
		}

		public Table( bool unlocked, params Emplacement[] defence )
			: this( unlocked, Array.Empty<Emplacement>(), defence )
		{
		}

		public Table( bool unlocked, Emplacement[] own, Emplacement[] defence )
		{
			Keepers = new IFleetKeeper[] { new LocalFleetKeeper( Map, Rules(), TestFleet(), own ), new LocalFleetKeeper( Map, Rules(), TestFleet(), defence ) };
			Ok( Match.Start() );
			Ok( Match.CommitFleet( 0, 5 ) );
			Ok( Match.CommitFleet( 1, 5 ) );
			Ok( Match.SetStartingSeat( 0 ) );
			if ( unlocked )
			{
				Fire( "A1" );
				Fire( "K1" );
			}
		}

		public static void Ok( CommandResult r ) => Assert.IsTrue( r.IsAccepted, r.Reason?.ToString() );

		public void Answer()
		{
			while ( Match.AnswerOrder( Keepers ) is { } a )
			{
				Ok( Match.Execute( a ) );
			}

			while ( Match.NextPendingShot is { } c )
			{
				Ok( Match.Resolve( Match.Resolver, c, Keepers[Match.Resolver].Answer( c ) ) );
			}

			Events.AddRange( Match.DrainEvents() );
		}

		public void Fire( string cell )
		{
			Ok( Match.Fire( Match.CurrentSeat, C( cell ) ) );
			Answer();
		}

		public void Battery()
		{
			Ok( Match.FireSalvo( Match.CurrentSeat, Match.CounterTargets! ) );
			Answer();
		}

		public void Order( FleetOrder order )
		{
			Events.Clear();
			Ok( Match.GiveOrder( Match.CurrentSeat, order, Keepers[Match.CurrentSeat] ) );
			Answer();
		}

		/// <summary>Both sides shoot at empty water until seat 0 can give the order again.</summary>
		public void WaitFor( OrderKind order )
		{
			while ( Match.CurrentSeat != 0 || Match.OrderCooldown( 0, order ) > 0 )
			{
				var board = Match.TargetBoardOf( Match.CurrentSeat );
				var fleet = TestFleet();
				Fire( Map.WaterCells.Last( c => board.CanShell( c ) && fleet.ShipIndexAt( c ) < 0 ).ToString() );
			}
		}

		public string Shots() => Text( Events.OfType<ShotResolved>().Select( s => s.Target ) );

		public EmplacementsActed? Acted() => Events.OfType<EmplacementsActed>().SingleOrDefault();
	}

	private static Emplacement E( EmplacementKind kind, string at ) => new( kind, C( at ) );

	[TestMethod]
	public void MapsWithIslandsFitAndOpenSeaDoesNot()
	{
		Assert.IsFalse( Emplacements.Fit( MapPresets.OpenSea ) );
		Assert.IsTrue( Emplacements.Fit( MapPresets.Archipelago ) );
		Assert.IsTrue( Emplacements.Fit( MapPresets.Atoll ) );
		Assert.AreEqual( 6, Emplacements.Islands( MapPresets.Archipelago ).Max() );
		Assert.IsFalse( new CoreMatch( new MatchSettings( Rules(), MapPresets.OpenSea, 1, "t" ) ).HasEmplacements );
		Assert.IsFalse( new CoreMatch( new MatchSettings( RuleSetPresets.Classic(), Map, 1, "t" ) ).HasEmplacements );
		var rules = RuleSetPresets.Classic();
		rules.Emplacements = true;
		CollectionAssert.Contains( rules.Validate().ToList(), RuleSetError.EmplacementsWithoutOrders );
	}

	[TestMethod]
	public void TwoDifferentKindsOnTheirOwnIslands()
	{
		bool Valid( params Emplacement[] list ) => Emplacements.IsValid( Map, list );
		Assert.IsTrue( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ) ) );
		Assert.IsTrue( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.Mine, "A1" ) ) );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ) ), "too few" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ), E( EmplacementKind.ListeningPost, "J6" ) ), "three" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.TorpedoNet, "C2" ) ), "same island" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.AntiAir, "I2" ) ), "same kind" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "A1" ), E( EmplacementKind.TorpedoNet, "I2" ) ), "on water" );
		Assert.IsFalse( Valid( E( EmplacementKind.Mine, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ) ), "mine on land" );
		Assert.IsFalse( Valid( E( (EmplacementKind)9, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ) ), "unknown kind" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), E( (EmplacementKind)3, "I2" ) ), "the dummy of 1.0.0" );
	}

	[TestMethod]
	public void AMineMakesEveryOrderOfTheShooterWaitTwoTurnsLonger()
	{
		var plain = new Table();
		var mined = new Table( E( EmplacementKind.Mine, "K3" ) );
		foreach ( var t in new[] { plain, mined } )
		{
			t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A11" ), 0 ) );
			t.Fire( "K2" );
			t.Fire( "K3" );
		}

		foreach ( var kind in FleetOrders.All )
		{
			Assert.AreEqual( plain.Match.OrderCooldown( 0, kind ) + 2, mined.Match.OrderCooldown( 0, kind ), kind.ToString() );
			Assert.AreEqual( plain.Match.OrderCooldown( 1, kind ), mined.Match.OrderCooldown( 1, kind ), "not the owner's" );
		}

		var board = mined.Match.TargetBoardOf( 0 );
		Assert.AreEqual( CellState.Miss, board.StateAt( C( "K3" ) ) );
		Assert.IsTrue( board.SiteAt( C( "K3" ) ) is { Kind: EmplacementKind.Mine, Destroyed: true } );
		Assert.AreEqual( plain.Match.TargetBoardOf( 0 ).Count( CellState.Hit ), board.Count( CellState.Hit ), "no ship hit" );
		mined.Fire( "K4" );
		Table.Ok( mined.Match.Fire( 0, C( "K5" ) ) );
		Assert.AreEqual( RejectReason.InconsistentResult, mined.Match.Resolve( 1, C( "K5" ), ShotResult.Mine ).Reason, "there is only one" );
		Table.Ok( plain.Match.Fire( 1, C( "B2" ) ) );
		Assert.AreEqual( RejectReason.InconsistentResult, plain.Match.Resolve( 0, C( "B2" ), ShotResult.Mine ).Reason, "not on land" );
	}

	[TestMethod]
	public void ReadyOrdersWaitTwoTurnsAndATorpedoStopsAtTheMine()
	{
		var t = new Table( E( EmplacementKind.Mine, "K3" ) );
		t.Fire( "K3" );
		Assert.IsTrue( FleetOrders.All.All( k => t.Match.OrderCooldown( 0, k ) == 2 ) );
		t.Fire( "K2" );
		t.Fire( "K4" );
		t.Fire( "K3" );
		t.Fire( "K5" );
		t.Fire( "K4" );
		Assert.IsTrue( FleetOrders.All.All( k => t.Match.OrderCooldown( 0, k ) == 0 ), "exactly two turns" );

		t = new Table( E( EmplacementKind.Mine, "K3" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "K1" ), 1 ) );
		Assert.AreEqual( "K2 K3", t.Shots().Replace( "K1 ", "" ) );
	}

	[TestMethod]
	[DataRow( "K3", 2 )]
	[DataRow( "J6", 0 )]
	public void AMineOrADestroyedEmplacementAsFirstHitUnlocksTheOrders( string cell, int wait )
	{
		var t = new Table( false, E( EmplacementKind.Mine, "K3" ), E( EmplacementKind.TorpedoNet, "J6" ) );
		t.Fire( "K1" );
		t.Fire( "K1" );
		t.Fire( "B2" );
		t.Fire( "K2" );
		Assert.IsFalse( t.Match.OrdersUnlocked, "water and empty land" );
		t.Fire( cell );
		Assert.IsTrue( t.Match.OrdersUnlocked );
		Assert.AreEqual( FleetOrders.Of( Rules() ).Length, t.Match.AvailableOrders( 1, t.Keepers[1] ).Count, "both fleets" );
		Assert.IsTrue( FleetOrders.All.All( k => t.Match.OrderCooldown( 0, k ) == wait ) );
	}

	[TestMethod]
	public void UnknownEmplacementsCountByTheirChance()
	{
		var board = new TargetBoard( Map, Rules() );
		board.AddSite( C( "J6" ), null );
		Assert.AreEqual( 0.2, OrderPlanner.ChanceOf( EmplacementKind.AntiAir, board ), 1e-9, "one of the five on land" );
		Assert.AreEqual( 0, OrderPlanner.ChanceOf( EmplacementKind.Mine, board ), "seen on land" );
		Assert.IsTrue( board.HulkPossible );
		board.AddSite( C( "B2" ), EmplacementKind.TorpedoNet );
		Assert.AreEqual( 0, OrderPlanner.ChanceOf( EmplacementKind.TorpedoNet, board ) );
		Assert.AreEqual( 0.25, OrderPlanner.ChanceOf( EmplacementKind.AntiAir, board ), 1e-9 );
		Assert.IsFalse( board.HulkPossible, "both are found" );
		Assert.IsFalse( board.SiteFits( C( "F5" ), null ), "both are found" );
		Assert.AreEqual( C( "J6" ), OrderPlanner.EmplacementToShell( board ), "may be a battery" );
		board.Apply( C( "J6" ), ShotResult.Destroyed( EmplacementKind.AntiAir ) );
		Assert.IsNull( OrderPlanner.EmplacementToShell( board ) );
	}

	[TestMethod]
	public void AntiAirStopsPlanesWhereTheyComeInRange()
	{
		var t = new Table( E( EmplacementKind.AntiAir, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A8" ), 0 ) );
		Assert.AreEqual( "A8 B8 C8 D8 E8 F8 G8", t.Shots(), "range starts at H" );
		Assert.AreEqual( E( EmplacementKind.AntiAir, "J6" ), t.Acted()!.Acting.Single() );
		Assert.AreEqual( 1, t.Match.CurrentSeat );

		t = new Table( E( EmplacementKind.AntiAir, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A8" ), 2 ) );
		Assert.AreEqual( "K8 J8 I8", t.Shots(), "three bombs always fall" );

		t = new Table( E( EmplacementKind.AntiAir, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A11" ), 0 ) );
		Assert.IsNull( t.Acted(), "out of range" );
	}

	[TestMethod]
	public void AntiAirShootsDownASpotterPlaneAndReloads()
	{
		var t = new Table( E( EmplacementKind.AntiAir, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "G6" ) ) );
		Assert.AreEqual( 0, t.Acted()!.CellsLeft.Length );
		Assert.AreEqual( 0, t.Events.OfType<ScanResolved>().Count() );
		Assert.AreEqual( BattleStep.AwaitingShot, t.Match.Step );
		Assert.AreEqual( 0, t.Match.CurrentSeat, "the turn's shot is still to come" );
		Assert.AreEqual( Emplacements.ReloadOf( EmplacementKind.AntiAir ) + 1, t.Match.TargetBoardOf( 0 ).Sites.Single().Reload );

		// After the pause the baited battery is still loading.
		foreach ( var c in new[] { "K1", "K2", "K3" } )
		{
			t.Fire( c );
			t.Fire( c == "K1" ? "A11" : c );
		}

		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A8" ), 0 ) );
		Assert.IsNull( t.Acted() );
		Assert.AreEqual( 11, t.Events.OfType<ShotResolved>().Count() );
	}

	[TestMethod]
	public void ANetStopsTheTorpedoBesideItsIslandUnlessAShipIsHitFirst()
	{
		var t = new Table( E( EmplacementKind.TorpedoNet, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "A9" ), 0 ) );
		Assert.IsNull( t.Acted(), "the shore of another island ends the run first" );

		t = new Table( E( EmplacementKind.TorpedoNet, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "K1" ), 3 ) );
		Assert.IsNull( t.Acted(), "the destroyer on K11 stops it first" );
		Assert.AreEqual( "K11", t.Shots() );

		t = new Table( E( EmplacementKind.TorpedoNet, "I2" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "H1" ), 1 ) );
		Assert.AreEqual( "H1", t.Shots() );
		Assert.AreEqual( EmplacementKind.TorpedoNet, t.Acted()!.Acting.Single().Kind );
	}

	[TestMethod]
	public void ANetCoversARectangleAroundAnIslandOfAnyShape()
	{
		var islands = Emplacements.Islands( Map );
		foreach ( var c in Map.AllCells )
		{
			Assert.AreEqual( c.X <= 4 && c.Y <= 4, Emplacements.InNet( Map, islands, C( "B2" ), c ), $"{c}: the island is B2 C2 B3" );
		}
	}

	[TestMethod]
	public void AListeningPostNamesASmallerAreaAndTheDestroyers()
	{
		var t = new Table( E( EmplacementKind.ListeningPost, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Broadside, C( "F8" ) ) );
		var area = t.Events.OfType<AreaGivenAway>().Single().Area;
		Assert.AreEqual( 2, Quarters.LevelOf( area ) );
		Assert.AreEqual( area, t.Match.TargetBoardOf( 1 ).QuarterOf( new ShipClassId( "battleship" ) ) );

		t = new Table( E( EmplacementKind.ListeningPost, "J6" ) );
		t.Order( FleetOrder.Rapid( C( "K1" ), C( "K2" ), C( "K3" ), C( "K4" ) ) );
		Assert.AreEqual( 3, t.Match.TargetBoardOf( 1 ).QuarterOf( new ShipClassId( "destroyer" ) ) );
	}

	[TestMethod]
	public void AScanSeesAnEmplacementButNotItsKindAndAShotDestroysIt()
	{
		var t = new Table( E( EmplacementKind.ListeningPost, "B2" ), E( EmplacementKind.TorpedoNet, "J6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "J6" ) ) );
		Assert.AreEqual( "J6", Text( t.Events.OfType<ScanResolved>().Single().Sites ) );
		Assert.IsNull( t.Match.TargetBoardOf( 0 ).SiteAt( C( "J6" ) )!.Kind );
		Assert.AreEqual( RejectReason.InconsistentResult, Try( t, ShotResult.Miss ), "it is known to be there" );
		Assert.AreEqual( RejectReason.InconsistentResult, Try( t, ShotResult.Hit ), "no ships on land" );
		Assert.AreEqual( RejectReason.InconsistentResult, Try( t, ShotResult.Destroyed( EmplacementKind.Mine ) ), "no mines on land" );
		Assert.ThrowsExactly<ArgumentException>( () => new ShotResult( ShotOutcome.Destroyed ) );
		t.Answer();
		var site = t.Match.TargetBoardOf( 0 ).SiteAt( C( "J6" ) )!;
		Assert.IsTrue( site.Destroyed );
		Assert.AreEqual( EmplacementKind.TorpedoNet, site.Kind, "destroying it tells" );
		t.Fire( "A11" );
		Assert.AreEqual( RejectReason.AlreadyShot, t.Match.Fire( 0, C( "J6" ) ).Reason );
	}

	private static RejectReason? Try( Table t, ShotResult result )
	{
		if ( t.Match.Step == BattleStep.AwaitingShot )
		{
			Table.Ok( t.Match.Fire( 0, C( "J6" ) ) );
		}

		return t.Match.Resolve( 1, C( "J6" ), result ).Reason;
	}

	[TestMethod]
	public void HardShellsAKnownEmplacementOnceButFinishesShipsFirst()
	{
		var board = new TargetBoard( Map, Rules() );
		board.AddSite( C( "J6" ), EmplacementKind.AntiAir );
		Assert.AreEqual( C( "J6" ), new HardAi().ChooseTarget( board, Rules(), new DeterministicRng( 1 ) ) );
		Assert.AreEqual( 1, new HardAi().ChooseSalvo( board, Rules(), new DeterministicRng( 1 ), 4 ).Count( c => c == C( "J6" ) ) );
		board.Apply( C( "A1" ), ShotResult.Hit );
		Assert.AreNotEqual( C( "J6" ), new HardAi().ChooseTarget( board, Rules(), new DeterministicRng( 1 ) ) );
	}

	private static readonly FleetOrder Broadside = FleetOrder.Aimed( OrderKind.Broadside, C( "E5" ) );

	[TestMethod]
	public void AJammedOrderNamesNoAreaAndTheNextOneStartsWithTheQuarter()
	{
		var t = new Table( true, new[] { E( EmplacementKind.JammingStation, "F5" ) }, new[] { E( EmplacementKind.AntiAir, "B2" ) } );
		t.Order( Broadside );
		var given = t.Events.OfType<OrderGiven>().Single();
		Assert.IsNull( given.Quarter );
		Assert.AreEqual( C( "F5" ), given.Jammer );
		var known = t.Match.TargetBoardOf( 1 );
		Assert.IsNull( known.QuarterOf( new ShipClassId( "battleship" ) ) );
		Assert.AreEqual( new EmplacementSite( C( "F5" ), EmplacementKind.JammingStation, false, 12 ), known.SiteAt( C( "F5" ) ) );
		t.WaitFor( OrderKind.Broadside );
		t.Order( FleetOrder.Aimed( OrderKind.Broadside, C( "H8" ) ) );
		given = t.Events.OfType<OrderGiven>().Single();
		Assert.AreEqual( 0, given.Quarter, "still loading, and the first area to be named is the whole quarter" );
		Assert.IsNull( given.Jammer );
		t.WaitFor( OrderKind.Broadside );
		t.Order( FleetOrder.Aimed( OrderKind.Broadside, C( "E8" ) ) );
		Assert.IsNotNull( t.Events.OfType<OrderGiven>().Single().Jammer, "loaded again" );
	}

	[TestMethod]
	public void RapidFireNeedsNoJammingAndADestroyedStationIsSilent()
	{
		var own = new[] { E( EmplacementKind.JammingStation, "F5" ) };
		var t = new Table( true, own, Array.Empty<Emplacement>() );
		t.Order( FleetOrder.Rapid( C( "A11" ), C( "B11" ), C( "C11" ), C( "D11" ) ) );
		Assert.IsNull( t.Events.OfType<OrderGiven>().Single().Jammer );
		t = new Table( true, own, Array.Empty<Emplacement>() );
		t.Fire( "K2" );
		t.Fire( "F5" );
		Assert.AreEqual( 0, t.Match.OrderCommand( 0, Broadside, t.Keepers[0] ).Quarter );
		var faked = t.Match.OrderCommand( 0, Broadside, t.Keepers[0] ) with { Quarter = null, Jammer = C( "F5" ) };
		Assert.AreEqual( RejectReason.InvalidOrder, t.Match.CheckOrder( faked ) );
		Assert.AreEqual( RejectReason.InvalidOrder, t.Match.CheckOrder( faked with { Jammer = C( "A5" ) } ), "in the water" );
	}

	[TestMethod]
	public void AListeningPostGetsOnlyTheUsualAreaOfAJammedOrder()
	{
		var t = new Table( true, new[] { E( EmplacementKind.JammingStation, "F5" ) }, new[] { E( EmplacementKind.ListeningPost, "B2" ) } );
		t.Order( Broadside );
		Assert.AreEqual( 0, t.Events.OfType<AreaGivenAway>().Single().Area, "the quarter, not half of it" );
	}

	[TestMethod]
	public void ACoastalBatteryFiresIntoTheNamedAreaBeforeTheNextTurn()
	{
		var t = new Table( E( EmplacementKind.CoastalBattery, "F5" ) );
		t.Order( Broadside );
		Assert.AreEqual( E( EmplacementKind.CoastalBattery, "F5" ), t.Acted()!.Acting.Single() );
		Assert.AreEqual( 5, t.Acted()!.CellsLeft.Length, "the broadside itself lands in full" );
		Assert.AreEqual( TurnCause.CounterShot, t.Events.OfType<TurnStarted>().Single().Cause );
		Assert.AreEqual( 1, t.Match.CurrentSeat );
		var targets = t.Match.CounterTargets!;
		Assert.AreEqual( Emplacements.CoastalShots, targets.Distinct().Count() );
		Assert.IsTrue( targets.All( c => Quarters.Contains( 0, c, Map ) && Map.IsWater( c ) ) );
		Assert.AreEqual( 0, t.Match.AvailableOrders( 1, t.Keepers[1] ).Count, "the shot comes first" );
		Assert.AreEqual( RejectReason.WrongPhase, t.Match.GiveOrder( 1, Broadside, t.Keepers[1] ).Reason );
		Assert.AreEqual( RejectReason.NotTheBatterysTarget, t.Match.Fire( 1, C( "K9" ) ).Reason, "nobody chooses the cells" );
		Assert.AreEqual( RejectReason.NotTheBatterysTarget, t.Match.Fire( 1, targets[0] ).Reason, "both or none" );
		var waits = FleetOrders.All.Select( k => t.Match.OrderCooldown( 1, k ) ).ToList();
		var turn = t.Match.TurnNumber;

		t.Events.Clear();
		t.Battery();
		Assert.AreEqual( 2, t.Events.OfType<ShotResolved>().Count( s => s.Attacker == 1 ) );
		Assert.AreEqual( TurnCause.ExtraShot, t.Events.OfType<TurnStarted>().Single().Cause );
		Assert.AreEqual( 1, t.Match.CurrentSeat );
		Assert.AreEqual( turn + 1, t.Match.TurnNumber );
		Assert.IsNull( t.Match.CounterTargets );
		CollectionAssert.AreEqual( waits, FleetOrders.All.Select( k => t.Match.OrderCooldown( 1, k ) ).ToList(), "nothing counts down for it" );
		Assert.AreEqual( FleetOrders.Of( Rules() ).Length, t.Match.AvailableOrders( 1, t.Keepers[1] ).Count );
		t.Fire( "K9" );
		Assert.AreEqual( 0, t.Match.CurrentSeat );
		t.WaitFor( OrderKind.Broadside );
		t.Order( FleetOrder.Aimed( OrderKind.Broadside, C( "E7" ) ) );
		Assert.IsNull( t.Acted(), "still loading" );
	}

	[TestMethod]
	public void AMineHitByTheBatteryDelaysNothing()
	{
		var battery = new[] { E( EmplacementKind.CoastalBattery, "F5" ) };
		var t = new Table( battery );
		t.Order( Broadside );
		var target = t.Match.CounterTargets![0];
		t = new Table( true, new[] { new Emplacement( EmplacementKind.Mine, target ) }, battery );
		t.Order( Broadside );
		Assert.AreEqual( target, t.Match.CounterTargets![0], "the seed decides" );
		t.Events.Clear();
		t.Battery();
		Assert.AreEqual( ShotOutcome.Mine, t.Events.OfType<ShotResolved>().First().Result.Outcome );
		Assert.AreEqual( 0, t.Match.OrderCooldown( 1, OrderKind.Broadside ) );
		t.Fire( "K9" );
		Assert.AreEqual( 0, t.Match.OrderCooldown( 1, OrderKind.Broadside ) );
	}

	[TestMethod]
	public void ACoastalBatteryStaysSilentOutOfRangeAndWithoutAnArea()
	{
		var battery = new[] { E( EmplacementKind.CoastalBattery, "F5" ) };
		var t = new Table( battery );
		t.Order( FleetOrder.Aimed( OrderKind.Broadside, C( "I8" ) ) );
		Assert.IsNull( t.Acted(), "nothing falls near it" );
		t = new Table( true, new[] { E( EmplacementKind.JammingStation, "F5" ) }, battery );
		t.Order( Broadside );
		Assert.IsNull( t.Acted(), "a jammed order gives it nothing to aim at" );
		Assert.IsNull( t.Match.CounterTargets );
	}

	[TestMethod]
	public void ADecoyHulkCountsInAScanUntilItIsShelled()
	{
		var t = new Table( E( EmplacementKind.DecoyHulk, "E6" ) );
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "E6" ) ) );
		Assert.IsNull( t.Acted() );
		var scan = t.Events.OfType<ScanResolved>().Single();
		Assert.AreEqual( 1, scan.Area.Count );
		Assert.AreEqual( 0, scan.Sites.Length, "nothing gives it away" );
		t.Fire( "E6" );
		var board = t.Match.TargetBoardOf( 0 );
		Assert.AreEqual( CellState.Miss, board.StateAt( C( "E6" ) ) );
		Assert.AreEqual( new EmplacementSite( C( "E6" ), EmplacementKind.DecoyHulk, true, 0 ), board.SiteAt( C( "E6" ) ) );
		Assert.AreEqual( 0, board.LeftIn( scan.Area ).Ships );
		Assert.AreEqual( SpottedState.Empty, board.SpottedAt( C( "D5" ) ) );
	}

	[TestMethod]
	public void AHulkIsNoFirstHitAndStopsATorpedo()
	{
		var hulk = E( EmplacementKind.DecoyHulk, "E8" );
		var t = new Table( false, hulk );
		t.Fire( "E8" );
		Assert.IsFalse( t.Match.OrdersUnlocked, "scrap counts as a miss" );
		t = new Table( hulk );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "A8" ), 0 ) );
		Assert.AreEqual( "A8 B8 C8 D8 E8", t.Shots() );
	}

	[TestMethod]
	public void AFullCountIsOnlyCertainWhenNoHulkCanBeThere()
	{
		var board = new TargetBoard( Map, Rules() );
		board.AddSpotted( new SpottedArea( new[] { C( "A5" ), C( "A6" ) }, 2 ) );
		Assert.AreEqual( SpottedState.Unknown, board.SpottedAt( C( "A5" ) ) );
		board.AddSite( C( "B2" ), EmplacementKind.TorpedoNet );
		board.AddSite( C( "F5" ), EmplacementKind.AntiAir );
		Assert.AreEqual( SpottedState.Ship, board.SpottedAt( C( "A5" ) ) );
	}

	[TestMethod]
	public void MineAndHulkShareTheWaterButNotACell()
	{
		Assert.IsTrue( Emplacements.IsValid( Map, new[] { E( EmplacementKind.Mine, "A1" ), E( EmplacementKind.DecoyHulk, "A2" ) } ) );
		Assert.IsFalse( Emplacements.IsValid( Map, new[] { E( EmplacementKind.Mine, "A1" ), E( EmplacementKind.DecoyHulk, "A1" ) } ) );
		Assert.IsFalse( Emplacements.IsValid( Map, new[] { E( EmplacementKind.Mine, "A1" ), E( EmplacementKind.DecoyHulk, "B2" ) } ), "a hulk floats" );
	}

	[TestMethod]
	public void ADestroyedEmplacementNeverActsAndIsNoShipHit()
	{
		var t = new Table( E( EmplacementKind.AntiAir, "J6" ) );
		t.Fire( "J6" );
		t.Fire( "K2" );
		Assert.AreEqual( 1, t.Match.TargetBoardOf( 0 ).Count( CellState.Hit ), "only the carrier" );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A8" ), 0 ) );
		Assert.IsNull( t.Acted() );
	}

	[TestMethod]
	public void FalseDefencesAreRefused()
	{
		var t = new Table();
		Table.Ok( t.Match.GiveOrder( 0, FleetOrder.Aimed( OrderKind.AirStrike, C( "A8" ), 0 ), t.Keepers[0] ) );
		RejectReason? Defend( int seat, params Emplacement[] acting ) => t.Match.Execute( new DefendCommand( seat, acting ) ).Reason;
		Assert.AreEqual( RejectReason.WrongResolver, Defend( 0 ) );
		Assert.AreEqual( RejectReason.InvalidSeat, Defend( 2 ) );
		Assert.AreEqual( RejectReason.InconsistentResult, Defend( 1, E( EmplacementKind.AntiAir, "B2" ) ), "out of range" );
		Assert.AreEqual( RejectReason.InconsistentResult, Defend( 1, E( EmplacementKind.TorpedoNet, "J6" ) ), "wrong order" );
		Assert.AreEqual( RejectReason.InconsistentResult, Defend( 1, E( EmplacementKind.AntiAir, "K6" ) ), "on water" );
		Assert.AreEqual( RejectReason.InconsistentResult, Defend( 1, E( EmplacementKind.AntiAir, "J6" ), E( EmplacementKind.AntiAir, "I9" ) ), "one of a kind" );
		Assert.AreEqual( RejectReason.WrongPhase, t.Match.Execute( new GiveAwayCommand( 0, 1 ) ).Reason );
		Assert.IsNull( Defend( 1, E( EmplacementKind.ListeningPost, "B2" ) ) );
		Assert.AreEqual( RejectReason.WrongPhase, Defend( 1 ) );
		Assert.AreEqual( RejectReason.WrongResolver, t.Match.Execute( new GiveAwayCommand( 1, 1 ) ).Reason );
		Assert.AreEqual( RejectReason.InvalidSeat, t.Match.Execute( new GiveAwayCommand( 2, 1 ) ).Reason );
		Assert.AreEqual( RejectReason.InconsistentResult, t.Match.Execute( new GiveAwayCommand( 0, 5 ) ).Reason, "half of another quarter" );
		Assert.IsNull( t.Match.Execute( t.Match.AreaOf( t.Keepers[0] ) ).Reason );
		Assert.AreEqual( BattleStep.AwaitingResolution, t.Match.Step );
	}

	[TestMethod]
	public void NoSingleNetClosesTheWholeStrait()
	{
		// The map's idea: the channel (rows 5 to 8) stays a way in for torpedoes, because one island's net reaches only half of it.
		var grid = MapPresets.Strait;
		var islands = Emplacements.Islands( grid );
		foreach ( var net in grid.LandCells )
		{
			var closed = Enumerable.Range( 4, 4 ).Count( y => Enumerable.Range( 0, grid.Width ).Any( x => Emplacements.InNet( grid, islands, net, new Coord( x, y ) ) ) );
			Assert.AreEqual( 2, closed, $"net on {net}" );
		}

		Assert.IsTrue( Enumerable.Range( 4, 4 ).All( y => Enumerable.Range( 0, grid.Width ).All( x => grid.IsWater( new Coord( x, y ) ) ) ) );
	}

	[TestMethod]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	[DataRow( "open_sea" )]
	public void EveryDifficultyPlaysLegalMatchesThatReplay( string map )
	{
		var acted = new HashSet<EmplacementKind>();
		int mines = 0, hulks = 0, jammed = 0, countered = 0;
		foreach ( var ai in Enum.GetValues<AiDifficulty>() )
		{
			for ( var seed = 1UL; seed <= 20; seed++ )
			{
				var match = EmplacementDuel.Play( map, ai, null, null, seed, e =>
				{
					mines += e is ShotResolved { Result.Outcome: ShotOutcome.Mine } ? 1 : 0;
					hulks += e is ShotResolved { Result.Emplacement: EmplacementKind.DecoyHulk } ? 1 : 0;
					jammed += e is OrderGiven { Jammer: not null } ? 1 : 0;
					countered += e is TurnStarted { Cause: TurnCause.CounterShot } ? 1 : 0;
					if ( e is EmplacementsActed a )
					{
						acted.UnionWith( a.Acting.Select( x => x.Kind ) );
					}
				} );
				Assert.IsTrue( MatchReplayer.Replay( MatchRecord.FromJson( match.ToRecord().ToJson() ) ).Success );
			}
		}

		Assert.AreEqual( map == "open_sea" ? 0 : 4, acted.Count );
		Assert.IsTrue( new[] { mines, hulks, jammed, countered }.All( n => n > 0 == (map != "open_sea") ), $"mines {mines}, hulks {hulks}, jammed {jammed}, countered {countered}" );
	}

	/// <summary>Every pair of kinds against random ones, Hard against Hard. Each map is its own test, so they can run side by side.</summary>
	[TestMethod]
	[TestCategory( "Simulation" )]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	public void NoPairOfEmplacementsDecidesTheMatch( string map )
	{
		const int games = 1200;
		var kinds = Emplacements.Choices;
		var worst = 0.0;
		for ( var a = 0; a < kinds.Length; a++ )
		{
			for ( var b = a + 1; b < kinds.Length; b++ )
			{
				var pair = new[] { kinds[a], kinds[b] };
				var wins = 0;
				var turns = 0;
				Parallel.For( 0, games, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
				{
					// The pair changes seats, so the start doesn't count.
					var seat = i & 1;
					var m = EmplacementDuel.Play( map, AiDifficulty.Hard, seat == 0 ? pair : null, seat == 1 ? pair : null, (ulong)(7000 + (i / 2)) );
					Interlocked.Add( ref wins, m.Winner == seat ? 1 : 0 );
					Interlocked.Add( ref turns, m.TurnNumber );
				} );
				var rate = wins / (double)games;
				worst = Math.Max( worst, Math.Abs( rate - 0.5 ) );
				Console.WriteLine( $"{map} {pair[0]}+{pair[1]}: wins {100 * rate:0.0}%, {turns / 2.0 / games:0.0} turns per player" );
			}
		}

		Assert.IsTrue( worst < 0.08, $"a pair is {100 * worst:0.0} points off" );
	}
}

/// <summary>AI against AI with emplacements; null for a random pair.</summary>
internal static class EmplacementDuel
{
	private sealed class Seat( AiDifficulty difficulty, DeterministicRng rng ) : IOrderController
	{
		private readonly IAiStrategy _ai = AiFactory.Create( difficulty );

		public SeatKind Kind => SeatKind.Ai;

		public IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount ) => new[] { _ai.ChooseTarget( board, rules, rng ) };

		public FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available ) => _ai.ChooseOrder( board, rules, available, rng );
	}

	public static CoreMatch Play( string map, AiDifficulty ai, EmplacementKind[]? first, EmplacementKind[]? second, ulong seed, Action<MatchEvent>? onEvent = null )
	{
		var grid = MapPresets.ById( map )!;
		var rules = RuleSetPresets.FleetOrders();
		rules.Emplacements = true;
		var keepers = new IFleetKeeper[2];
		for ( var i = 0; i < 2; i++ )
		{
			Assert.IsTrue( AiPlacement.TryPlace( grid, rules, new DeterministicRng( seed, (ulong)(1 + i) ), out var fleet ) );
			var rng = new DeterministicRng( seed, (ulong)(5 + i) );
			var built = (i == 0 ? first : second) is { } kinds && Emplacements.Fit( grid ) ? AiEmplacements.Place( grid, kinds, c => fleet.ShipIndexAt( c ) >= 0, rng ) : AiEmplacements.Place( grid, rules, c => fleet.ShipIndexAt( c ) >= 0, rng );
			Assert.IsTrue( built.Count == 0 || Emplacements.IsValid( grid, built ) );
			keepers[i] = new LocalFleetKeeper( grid, rules, fleet, built );
		}

		var match = new CoreMatch( new MatchSettings( rules, grid, seed, "duel" ) );
		var seats = new ISeatController[] { new Seat( ai, new DeterministicRng( seed, 3 ) ), new Seat( ai, new DeterministicRng( seed, 4 ) ) };
		new MatchRunner( match, keepers, seats, onEvent ).RunToEnd( 500 );
		return match;
	}
}
