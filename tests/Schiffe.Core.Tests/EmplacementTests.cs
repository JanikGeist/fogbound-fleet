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
		{
			Keepers = new IFleetKeeper[] { new LocalFleetKeeper( Map, Rules(), TestFleet() ), new LocalFleetKeeper( Map, Rules(), TestFleet(), defence ) };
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

		public void Order( FleetOrder order )
		{
			Events.Clear();
			Ok( Match.GiveOrder( Match.CurrentSeat, order, Keepers[Match.CurrentSeat] ) );
			Answer();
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
	public void TwoDifferentKindsAndTheDummyOnTheirOwnIslands()
	{
		bool Valid( params Emplacement[] list ) => Emplacements.IsValid( Map, list );
		var dummy = E( EmplacementKind.Dummy, "J6" );
		Assert.IsTrue( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ), dummy ) );
		Assert.IsTrue( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.Mine, "A1" ), dummy ) );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), dummy ), "too few" );
		Assert.IsTrue( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ) ), "the dummy is optional" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ), E( EmplacementKind.ListeningPost, "J6" ) ), "three real ones" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.TorpedoNet, "C2" ), dummy ), "same island" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "B2" ), E( EmplacementKind.AntiAir, "I2" ), dummy ), "same kind" );
		Assert.IsFalse( Valid( E( EmplacementKind.AntiAir, "A1" ), E( EmplacementKind.TorpedoNet, "I2" ), dummy ), "on water" );
		Assert.IsFalse( Valid( E( EmplacementKind.Mine, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ), dummy ), "mine on land" );
		Assert.IsFalse( Valid( E( (EmplacementKind)9, "B2" ), E( EmplacementKind.TorpedoNet, "I2" ), dummy ), "unknown kind" );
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
		var t = new Table( false, E( EmplacementKind.Mine, "K3" ), E( EmplacementKind.Dummy, "J6" ) );
		t.Fire( "K1" );
		t.Fire( "K1" );
		t.Fire( "B2" );
		t.Fire( "K2" );
		Assert.IsFalse( t.Match.OrdersUnlocked, "water and empty land" );
		t.Fire( cell );
		Assert.IsTrue( t.Match.OrdersUnlocked );
		Assert.AreEqual( FleetOrders.All.Length, t.Match.AvailableOrders( 1, t.Keepers[1] ).Count, "both fleets" );
		Assert.IsTrue( FleetOrders.All.All( k => t.Match.OrderCooldown( 0, k ) == wait ) );
	}

	[TestMethod]
	public void UnknownEmplacementsCountByTheirChance()
	{
		var board = new TargetBoard( Map, Rules() );
		board.AddSite( C( "J6" ), null );
		Assert.AreEqual( 0.2, OrderPlanner.ChanceOf( EmplacementKind.AntiAir, board ), 1e-9, "two of four chosen, the dummy for sure" );
		board.AddSite( C( "B2" ), EmplacementKind.TorpedoNet );
		Assert.AreEqual( 0, OrderPlanner.ChanceOf( EmplacementKind.TorpedoNet, board ) );
		Assert.AreEqual( 0.2, OrderPlanner.ChanceOf( EmplacementKind.AntiAir, board ), 1e-9 );
		Assert.AreEqual( C( "J6" ), OrderPlanner.EmplacementToShell( board ), "may be a battery" );
		board.Apply( C( "A1" ), ShotResult.Mine );
		Assert.AreEqual( 0, OrderPlanner.ChanceOf( EmplacementKind.AntiAir, board ), "both choices are known: it is the dummy" );
		Assert.IsNull( OrderPlanner.EmplacementToShell( board ) );
	}

	[TestMethod]
	public void AntiAirStopsPlanesWhereTheyComeInRange()
	{
		var t = new Table( E( EmplacementKind.AntiAir, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A8" ), 0 ) );
		Assert.AreEqual( "A8 B8 C8 D8 E8 F8 G8", t.Shots(), "range starts at H" );
		Assert.AreEqual( E( EmplacementKind.AntiAir, "J6" ), t.Acted()!.Acting.Single() );
		Assert.AreEqual( 1, t.Match.CurrentSeat );

		t = new Table( E( EmplacementKind.AntiAir, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A8" ), 2 ) );
		Assert.AreEqual( "K8 J8 I8", t.Shots(), "three bombs always fall" );

		t = new Table( E( EmplacementKind.AntiAir, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A11" ), 0 ) );
		Assert.IsNull( t.Acted(), "out of range" );
	}

	[TestMethod]
	public void AntiAirShootsDownASpotterPlaneAndReloads()
	{
		var t = new Table( E( EmplacementKind.AntiAir, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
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
		var t = new Table( E( EmplacementKind.TorpedoNet, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "A9" ), 0 ) );
		Assert.IsNull( t.Acted(), "the shore of another island ends the run first" );

		t = new Table( E( EmplacementKind.TorpedoNet, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "K1" ), 3 ) );
		Assert.IsNull( t.Acted(), "the destroyer on K11 stops it first" );
		Assert.AreEqual( "K11", t.Shots() );

		t = new Table( E( EmplacementKind.TorpedoNet, "I2" ), E( EmplacementKind.Dummy, "B2" ) );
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
		var t = new Table( E( EmplacementKind.ListeningPost, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Broadside, C( "F8" ) ) );
		var area = t.Events.OfType<AreaGivenAway>().Single().Area;
		Assert.AreEqual( 2, Quarters.LevelOf( area ) );
		Assert.AreEqual( area, t.Match.TargetBoardOf( 1 ).QuarterOf( new ShipClassId( "battleship" ) ) );

		t = new Table( E( EmplacementKind.ListeningPost, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
		t.Order( FleetOrder.Rapid( C( "K1" ), C( "K2" ), C( "K3" ), C( "K4" ) ) );
		Assert.AreEqual( 3, t.Match.TargetBoardOf( 1 ).QuarterOf( new ShipClassId( "destroyer" ) ) );
	}

	[TestMethod]
	public void AScanSeesAnEmplacementButNotItsKindAndAShotDestroysIt()
	{
		var t = new Table( E( EmplacementKind.ListeningPost, "B2" ), E( EmplacementKind.Dummy, "J6" ) );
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
		Assert.AreEqual( EmplacementKind.Dummy, site.Kind, "destroying it tells" );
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

	[TestMethod]
	public void ADestroyedEmplacementNeverActsAndIsNoShipHit()
	{
		var t = new Table( E( EmplacementKind.AntiAir, "J6" ), E( EmplacementKind.Dummy, "B2" ) );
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
		var mines = 0;
		foreach ( var ai in Enum.GetValues<AiDifficulty>() )
		{
			for ( var seed = 1UL; seed <= 20; seed++ )
			{
				var match = EmplacementDuel.Play( map, ai, null, null, seed, e =>
				{
					mines += e is ShotResolved { Result.Outcome: ShotOutcome.Mine } ? 1 : 0;
					if ( e is EmplacementsActed a )
					{
						acted.UnionWith( a.Acting.Select( x => x.Kind ) );
					}
				} );
				Assert.IsTrue( MatchReplayer.Replay( MatchRecord.FromJson( match.ToRecord().ToJson() ) ).Success );
			}
		}

		Assert.AreEqual( map == "open_sea" ? 0 : 3, acted.Count );
		Assert.AreEqual( map != "open_sea", mines > 0 );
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
