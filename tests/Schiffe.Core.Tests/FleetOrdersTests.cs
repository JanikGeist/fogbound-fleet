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
public class FleetOrdersTests
{
	private static readonly GridShape Open = MapPresets.ById( "open_sea" )!;

	private static Coord C( string s ) => Coord.TryParse( s, out var c ) ? c : throw new ArgumentException( s );

	private static string Text( IEnumerable<Coord> cells ) => string.Join( " ", cells );

	private static ShipPlacement Ship( string cls, string at, Orientation o ) => new( new ShipClassId( cls ), C( at ), o, RuleSetPresets.Classic().FindClass( new ShipClassId( cls ) )!.Length );

	/// <summary>Carrier A1–E1, battleship G3–G6 (middle G5), cruiser A8–C8, submarine H8–J8, destroyer J1–J2.</summary>
	private static Fleet TestFleet() => new( new[]
	{
		Ship( "carrier", "A1", Orientation.Horizontal ), Ship( "battleship", "G3", Orientation.Vertical ), Ship( "cruiser", "A8", Orientation.Horizontal ),
		Ship( "submarine", "H8", Orientation.Horizontal ), Ship( "destroyer", "J1", Orientation.Vertical ),
	} );

	/// <summary>A match in battle with both seats on <see cref="TestFleet"/>; answers are given at once.</summary>
	private sealed class Table
	{
		public readonly CoreMatch Match;
		public readonly LocalFleetKeeper[] Keepers = new LocalFleetKeeper[2];
		public readonly List<MatchEvent> Events = new();

		public Table( RuleSet? rules = null )
		{
			rules ??= RuleSetPresets.FleetOrders();
			Match = new CoreMatch( new MatchSettings( rules, Open, 1, "t" ) );
			for ( var i = 0; i < 2; i++ )
			{
				Keepers[i] = new LocalFleetKeeper( Open, rules, TestFleet() );
			}

			Ok( Match.Start() );
			Ok( Match.CommitFleet( 0, 5 ) );
			Ok( Match.CommitFleet( 1, 5 ) );
			Ok( Match.SetStartingSeat( 0 ) );
		}

		public static void Ok( CommandResult r ) => Assert.IsTrue( r.IsAccepted, r.Reason?.ToString() );

		public void Answer()
		{
			while ( Match.Resolver is var d and >= 0 )
			{
				if ( Match.Step == BattleStep.AwaitingScan )
				{
					Ok( Match.ResolveScan( d, Keepers[d].CountShips( Match.PendingScan ) ) );
				}
				else
				{
					var c = Match.NextPendingShot!.Value;
					Ok( Match.Resolve( d, c, Keepers[d].Answer( c ), Keepers[d].ShipsAfloat ) );
				}
			}

			Events.AddRange( Match.DrainEvents() );
		}

		public void Fire( string cell )
		{
			Ok( Match.Fire( Match.CurrentSeat, C( cell ) ) );
			Answer();
		}

		public CommandResult TryOrder( FleetOrder order ) => Match.GiveOrder( Match.CurrentSeat, order, Keepers[Match.CurrentSeat] );

		public void Order( FleetOrder order )
		{
			Ok( TryOrder( order ) );
			Answer();
		}

		/// <summary>Both seats fire plain shots until seat 0 may give an order again.</summary>
		public void WaitForOrders( params string[] cells )
		{
			foreach ( var c in cells )
			{
				Fire( c );
				Fire( c );
			}
		}

		public List<ShotResolved> LastShots()
		{
			var at = Events.FindLastIndex( e => e is OrderGiven );
			return Events.Skip( at ).OfType<ShotResolved>().ToList();
		}
	}

	private static Table Unlocked()
	{
		var t = new Table();
		t.Fire( "A1" ); // seat 0 hits the carrier of seat 1
		t.Fire( "E5" ); // seat 1 misses
		return t;
	}

	// ---- patterns

	[TestMethod]
	public void SizesFollowTheDesign()
	{
		int[] Sizes( OrderKind k, int full, int line ) => Enumerable.Range( 0, full ).Select( hits => OrderPattern.Size( k, full - hits, line ) ).ToArray();
		CollectionAssert.AreEqual( new[] { 10, 8, 6, 4, 3 }, Sizes( OrderKind.AirStrike, 5, 10 ) );
		CollectionAssert.AreEqual( new[] { 12, 10, 8, 5, 3 }, Sizes( OrderKind.AirStrike, 5, 12 ) );
		CollectionAssert.AreEqual( new[] { 5, 4, 3, 3 }, Sizes( OrderKind.Broadside, 4, 10 ) );
		CollectionAssert.AreEqual( new[] { 9, 6, 3 }, Sizes( OrderKind.SpotterPlane, 3, 10 ) );
		CollectionAssert.AreEqual( new[] { 10, 7, 4 }, Sizes( OrderKind.Torpedo, 3, 10 ) );
		CollectionAssert.AreEqual( new[] { 12, 8, 4 }, Sizes( OrderKind.Torpedo, 3, 12 ) );
		CollectionAssert.AreEqual( new[] { 4, 3 }, Sizes( OrderKind.RapidFire, 2, 10 ) );
		Assert.AreEqual( 0, OrderPattern.Size( OrderKind.AirStrike, 0, 10 ) );
	}

	[TestMethod]
	public void LanesStartAtTheChosenEdge()
	{
		string Lane( int rotation ) => Text( OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.AirStrike, C( "D3" ), rotation ), 1, Open ) );
		Assert.AreEqual( "A3 B3 C3", Lane( 0 ) );
		Assert.AreEqual( "D1 D2 D3", Lane( 1 ) );
		Assert.AreEqual( "J3 I3 H3", Lane( 2 ) );
		Assert.AreEqual( "D10 D9 D8", Lane( 3 ) );
	}

	[TestMethod]
	public void BroadsideLosesArmsAndStaysOnTheGrid()
	{
		string Cross( string at, int rotation, int strength ) => Text( OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.Broadside, C( at ), rotation ), strength, Open ).OrderBy( c => c ) );
		Assert.AreEqual( 5, OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.Broadside, C( "E5" ) ), 4, Open ).Count );
		Assert.AreEqual( Text( new[] { "D5", "E4", "E5", "F5" }.Select( C ).OrderBy( c => c ) ), Cross( "E5", 0, 3 ) );
		Assert.AreEqual( Text( new[] { "D5", "E5", "F5" }.Select( C ).OrderBy( c => c ) ), Cross( "E5", 0, 1 ) );
		Assert.AreEqual( Text( new[] { "E4", "E5", "E6" }.Select( C ).OrderBy( c => c ) ), Cross( "E5", 1, 2 ) );
		Assert.AreEqual( Text( new[] { "A1", "B1", "A2" }.Select( C ).OrderBy( c => c ) ), Cross( "A1", 0, 4 ) );
	}

	[TestMethod]
	public void ScanIsClampedToTheGrid()
	{
		var corner = OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "J10" ) ), 3, Open );
		Assert.AreEqual( 9, corner.Count );
		Assert.IsTrue( corner.Contains( C( "H8" ) ) );
		Assert.AreEqual( "D5 E5 F5", Text( OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "E5" ) ), 1, Open ) ) );
		Assert.AreEqual( "E4 E5 E6", Text( OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "E5" ), 1 ), 1, Open ) ) );
	}

	[TestMethod]
	public void PlanesCrossLandAndTorpedoesStopAtIt()
	{
		var grid = new GridShape( 10, 10, new[] { C( "D5" ) } );
		Assert.AreEqual( "A5 B5 C5 E5 F5 G5 H5 I5 J5", Text( OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.AirStrike, C( "A5" ) ), 5, grid ) ) );
		Assert.AreEqual( "A5 B5 C5", Text( OrderPattern.CellsOf( FleetOrder.Aimed( OrderKind.Torpedo, C( "A5" ) ), 3, grid ) ) );
	}

	[TestMethod]
	public void EveryAimStaysOnWaterOnEveryMap()
	{
		foreach ( var id in MapPresets.AllIds )
		{
			var grid = MapPresets.ById( id )!;
			foreach ( var kind in FleetOrders.All.Where( k => k != OrderKind.RapidFire ) )
			{
				for ( var s = 1; s <= OrderRequirements.LengthOf( kind ); s++ )
				{
					foreach ( var aim in grid.AllCells )
					{
						for ( var r = 0; r < 4; r++ )
						{
							var cells = OrderPattern.CellsOf( FleetOrder.Aimed( kind, aim, r ), s, grid );
							Assert.IsTrue( cells.TrueForAll( grid.IsWater ) );
							Assert.AreEqual( cells.Count, cells.Distinct().Count() );
							Assert.IsTrue( cells.Count <= OrderPattern.Size( kind, s, Math.Max( grid.Width, grid.Height ) ) );
						}
					}
				}
			}
		}
	}

	[TestMethod]
	public void QuartersSplitTheMap()
	{
		Assert.AreEqual( 0, Quarters.Of( C( "E5" ), Open ) );
		Assert.AreEqual( 1, Quarters.Of( C( "F5" ), Open ) );
		Assert.AreEqual( 2, Quarters.Of( C( "E6" ), Open ) );
		Assert.AreEqual( 3, Quarters.Of( C( "F6" ), Open ) );
		var odd = new GridShape( 11, 11 );
		Assert.AreEqual( 0, Quarters.Of( C( "F6" ), odd ) );
		Assert.AreEqual( 3, Quarters.Of( C( "G7" ), odd ) );
		foreach ( var grid in new[] { Open, odd } )
		{
			foreach ( var c in grid.AllCells )
			{
				var (o, w, h) = Quarters.Area( Quarters.Of( c, grid ), grid );
				Assert.IsTrue( c.X >= o.X && c.X < o.X + w && c.Y >= o.Y && c.Y < o.Y + h );
			}
		}

		// The third cell of a battleship decides: rows 3 to 6, third cell in row 5.
		Assert.AreEqual( 1, Quarters.Of( Ship( "battleship", "G3", Orientation.Vertical ), Open ) );
		Assert.AreEqual( 3, Quarters.Of( Ship( "battleship", "G4", Orientation.Vertical ), Open ) );
	}

	// ---- rules

	[TestMethod]
	public void PresetIsClassicWithOrders()
	{
		var r = RuleSetPresets.FleetOrders();
		Assert.IsTrue( r.IsValid && r.FleetOrders );
		Assert.AreEqual( 17, r.TotalShipCells );
		Assert.IsFalse( RuleSetPresets.Classic().FleetOrders );
	}

	[TestMethod]
	public void RulesThatDoNotFitOrdersAreInvalid()
	{
		void Bad( Action<RuleSet> change )
		{
			var r = RuleSetPresets.FleetOrders();
			change( r );
			CollectionAssert.Contains( r.Validate().ToList(), RuleSetError.InvalidFleetOrders );
		}

		Bad( r => r.ShotPolicy = ShotPolicy.Salvo );
		Bad( r => r.ExtraShotOnHit = true );
		Bad( r => r.RevealOnSunk = RevealOnSunk.ClassOnly );
		Bad( r => r.Fleet[0] = new FleetEntry( RuleSetPresets.Carrier, 2 ) );
		Bad( r => r.Fleet[0] = new FleetEntry( new ShipClassDef( "carrier", 6 ), 1 ) );
		Bad( r => r.Fleet.Add( new FleetEntry( new ShipClassDef( "tug", 1 ), 1 ) ) );
	}

	[TestMethod]
	public void OrdersAreLockedUntilTheFirstHitOfEitherSide()
	{
		var t = new Table();
		var torpedo = FleetOrder.Aimed( OrderKind.Torpedo, C( "A5" ) );
		Assert.AreEqual( RejectReason.OrdersLocked, t.TryOrder( torpedo ).Reason );
		t.Fire( "E5" );
		Assert.IsFalse( t.Match.OrdersUnlocked );
		t.Fire( "A1" ); // seat 1 hits
		Assert.IsTrue( t.Match.OrdersUnlocked );
		Assert.AreEqual( 0, t.Match.CurrentSeat );
		Assert.AreEqual( 5, t.Match.AvailableOrders( 0, t.Keepers[0] ).Count );
		Assert.AreEqual( 0, t.Match.AvailableOrders( 1, t.Keepers[1] ).Count, "not their turn" );
		Table.Ok( t.TryOrder( torpedo ) );
	}

	[TestMethod]
	public void EveryOrderHasItsOwnCooldownAndTheFleetAPause()
	{
		var t = Unlocked();
		var torpedo = FleetOrder.Aimed( OrderKind.Torpedo, C( "A5" ) );
		var broadside = FleetOrder.Aimed( OrderKind.Broadside, C( "C4" ) );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "A9" ) ) );
		Assert.AreEqual( 5, t.Match.AvailableOrders( 1, t.Keepers[1] ).Count, "each fleet has its own cooldowns" );
		t.Fire( "E8" );
		var left = 8;
		foreach ( var cell in new[] { "E6", "E7", "F6", "F7", "F8", "D6", "D7", "D8" } )
		{
			Assert.AreEqual( left, t.Match.OrderCooldown( 0, OrderKind.Torpedo ) );
			Assert.AreEqual( Math.Max( 0, left - 6 ), t.Match.OrderCooldown( 0, OrderKind.Broadside ) );
			Assert.AreEqual( left > 6 ? 0 : 4, t.Match.AvailableOrders( 0, t.Keepers[0] ).Count );
			Assert.AreEqual( RejectReason.OrdersOnCooldown, t.TryOrder( torpedo ).Reason );
			if ( left > 6 )
			{
				Assert.AreEqual( RejectReason.OrdersOnCooldown, t.TryOrder( broadside ).Reason );
			}

			t.WaitForOrders( cell );
			left--;
		}

		Assert.AreEqual( 0, t.Match.OrderCooldown( 0, OrderKind.Torpedo ) );
		Table.Ok( t.TryOrder( torpedo ) ); // the same order again
	}

	[TestMethod]
	public void TheStrongestOrdersTakeLonger()
	{
		foreach ( var kind in FleetOrders.All )
		{
			Assert.AreEqual( kind is OrderKind.AirStrike or OrderKind.RapidFire ? 12 : 8, FleetOrders.CooldownOf( kind ) );
		}
	}

	[TestMethod]
	public void AnotherOrderCountsAsATurnForTheCooldown()
	{
		var t = Unlocked();
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "A9" ) ) );
		t.Fire( "E8" );
		t.WaitForOrders( "E6", "E7" );
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "E4" ) ) );
		t.Fire( "D6" );
		Assert.AreEqual( 5, t.Match.OrderCooldown( 0, OrderKind.Torpedo ) );
		Assert.AreEqual( 8, t.Match.OrderCooldown( 0, OrderKind.SpotterPlane ) );
		Assert.AreEqual( 2, t.Match.OrderCooldown( 0, OrderKind.Broadside ), "a new pause" );
	}

	[TestMethod]
	public void AnEnemyTurnWithHitsTakesOneOffTheCooldownButNotThePause()
	{
		var t = Unlocked();
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "A9" ) ) );
		t.Order( FleetOrder.Rapid( C( "B1" ), C( "C1" ), C( "D1" ), C( "E1" ) ) ); // seat 1 hits the carrier of seat 0 four times
		Assert.AreEqual( 4, t.LastShots().Count( s => s.Result.Outcome == ShotOutcome.Hit ) );
		Assert.AreEqual( 7, t.Match.OrderCooldown( 0, OrderKind.Torpedo ), "one, however many hits" );
		Assert.IsTrue( t.Match.OrderCooldownCut( 0, OrderKind.Torpedo ) );
		Assert.AreEqual( 2, t.Match.OrderCooldown( 0, OrderKind.Broadside ) );
		Assert.IsFalse( t.Match.OrderCooldownCut( 0, OrderKind.Broadside ), "only the pause is left, and hits don't shorten it" );
		Assert.AreEqual( 12, t.Match.OrderCooldown( 1, OrderKind.RapidFire ) );
		t.Fire( "B1" );
		Assert.AreEqual( 11, t.Match.OrderCooldown( 1, OrderKind.RapidFire ), "a plain shot counts too" );
		Assert.AreEqual( 6, t.Match.OrderCooldown( 0, OrderKind.Torpedo ) );
		Assert.IsFalse( t.Match.OrderCooldownCut( 0, OrderKind.Torpedo ) );
		t.Fire( "E8" );
		Assert.AreEqual( 6, t.Match.OrderCooldown( 0, OrderKind.Torpedo ), "a miss changes nothing" );
	}

	[TestMethod]
	public void LosingAShipRechargesTheOthersButKeepsThePause()
	{
		var t = Unlocked();
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "A9" ) ) );
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A1" ) ) ); // seat 1 sinks the carrier of seat 0
		Assert.IsFalse( t.Match.HasOrder( 0, OrderKind.AirStrike ) );
		Assert.AreEqual( 2, t.Match.OrderCooldown( 0, OrderKind.Torpedo ) );
		Assert.IsFalse( t.Match.OrderCooldownCut( 0, OrderKind.Torpedo ) );
		Assert.AreEqual( 12, t.Match.OrderCooldown( 1, OrderKind.AirStrike ), "only for the side that lost the ship" );
		t.WaitForOrders( "E6", "E7" );
		Assert.AreEqual( 4, t.Match.AvailableOrders( 0, t.Keepers[0] ).Count );
	}

	[TestMethod]
	public void AreasAreHalvedAndHoldTheirCells()
	{
		foreach ( var grid in new[] { Open, new GridShape( 11, 11 ), new GridShape( 12, 12 ) } )
		{
			foreach ( var c in grid.AllCells )
			{
				Assert.AreEqual( Quarters.Of( c, grid ), Quarters.Of( c, grid, 1 ) );
				for ( var level = 1; level <= Quarters.MaxLevel; level++ )
				{
					var area = Quarters.Of( c, grid, level );
					Assert.AreEqual( level, Quarters.LevelOf( area ) );
					Assert.AreEqual( 1, Enumerable.Range( 0, Quarters.Count ).Count( a => Quarters.LevelOf( a ) == level && Quarters.Contains( a, c, grid ) ) );
					Assert.IsTrue( Quarters.Contains( area, c, grid ) );
					Assert.AreEqual( Quarters.Of( c, grid, Math.Max( 1, level - 1 ) ), Quarters.Parent( area ) );
				}
			}

			for ( var a = 12; a < Quarters.Count; a++ )
			{
				var (_, w, h) = Quarters.Area( a, grid );
				Assert.IsTrue( w is 2 or 3 && h is 2 or 3, $"{w}x{h}" );
			}
		}
	}

	[TestMethod]
	public void EveryRepeatNamesASmallerArea()
	{
		var t = Unlocked();
		var submarine = new ShipClassId( "submarine" ); // H8–J8, middle I8
		var free = new Queue<string>( new[] { 4, 5, 6, 7 }.SelectMany( y => "ABCDEFHIJ".Select( x => $"{x}{y}" ) ).Where( c => c != "E5" ).Concat( new[] { "E8", "F8" } ) );
		var known = new List<int>();
		foreach ( var row in new[] { "A10", "A9", "A3", "A2" } )
		{
			t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( row ) ) );
			known.Add( t.Match.TargetBoardOf( 1 ).QuarterOf( submarine )!.Value );
			t.Fire( free.Dequeue() );
			for ( var i = 0; i < FleetOrders.CooldownOf( OrderKind.Torpedo ); i++ )
			{
				t.WaitForOrders( free.Dequeue() );
			}
		}

		Assert.AreEqual( 3, known[0] );
		CollectionAssert.AreEqual( new[] { 1, 2, 3, 3 }, known.Select( Quarters.LevelOf ).ToArray() );
		Assert.IsTrue( known.All( a => Quarters.Contains( a, C( "I8" ), Open ) ) );
		Assert.AreEqual( known[2], known[3], "it stops there" );
		void Refused( int area ) => Assert.AreEqual( RejectReason.InvalidOrder,
			t.Match.Execute( new GiveOrderCommand( t.Match.CurrentSeat, FleetOrder.Aimed( OrderKind.Torpedo, C( "A1" ) ), 3, area ) ).Reason );
		Assert.AreEqual( 0, t.Match.CurrentSeat );
		Refused( known[0] );
		Refused( known[2] == 12 ? 13 : 12 );
		Refused( Quarters.Count );
	}

	[TestMethod]
	public void TheShotAfterAScanIsNotPartOfTheCooldown()
	{
		var rules = RuleSetPresets.FleetOrders();
		rules.TurnTimerSeconds = 30;
		var t = new Table( rules );
		t.Fire( "A1" );
		t.Fire( "E5" );
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "E5" ) ) );
		t.Fire( "E8" );
		Assert.AreEqual( 8, t.Match.OrderCooldown( 0, OrderKind.SpotterPlane ) );
		Assert.AreEqual( 2, t.Match.OrderCooldown( 0, OrderKind.Torpedo ) );
		t.Fire( "E8" );
		Table.Ok( t.Match.TimeOut( 0 ) );
		Assert.AreEqual( 7, t.Match.OrderCooldown( 0, OrderKind.SpotterPlane ), "a skipped turn counts" );
		Assert.AreEqual( 1, t.Match.OrderCooldown( 0, OrderKind.Torpedo ) );
	}

	[TestMethod]
	public void OtherRuleSetsHaveNoOrders()
	{
		var t = new Table( RuleSetPresets.Classic() );
		t.Fire( "A1" );
		Assert.IsFalse( t.Match.OrdersUnlocked );
		Assert.AreEqual( 0, t.Match.AvailableOrders( 1, t.Keepers[1] ).Count );
		Assert.AreEqual( RejectReason.OrdersDisabled, t.TryOrder( FleetOrder.Aimed( OrderKind.Torpedo, C( "A5" ) ) ).Reason );
	}

	[TestMethod]
	public void AirStrikeSkipsShotCellsAndEndsTheTurn()
	{
		var t = Unlocked();
		t.Order( FleetOrder.Aimed( OrderKind.AirStrike, C( "A1" ), 0 ) );
		// Row 1: carrier A1–E1 (A1 already hit) and the destroyer's J1.
		var shots = t.LastShots();
		Assert.AreEqual( 9, shots.Count );
		Assert.AreEqual( 5, shots.Count( s => s.Result.Outcome != ShotOutcome.Miss ) );
		Assert.AreEqual( 1, t.Match.CurrentSeat );
		Assert.IsTrue( t.Match.HasOrder( 0, OrderKind.AirStrike ), "it can be given again later" );
		Assert.IsFalse( t.Match.HasOrder( 1, OrderKind.AirStrike ), "their carrier sank with its order" );
		Assert.IsTrue( t.Match.HasOrder( 1, OrderKind.Torpedo ) );
	}

	[TestMethod]
	public void DamageWeakensAndSinkingLosesTheOrder()
	{
		var t = Unlocked();
		t.Fire( "J1" );
		t.Fire( "J1" ); // seat 1 hits the destroyer of seat 0
		Assert.AreEqual( 1, t.Match.AvailableOrders( 0, t.Keepers[0] ).Single( a => a.Kind == OrderKind.RapidFire ).Strength );
		Assert.AreEqual( RejectReason.WrongShotCount, t.TryOrder( FleetOrder.Rapid( C( "B2" ), C( "B3" ), C( "B4" ), C( "B5" ) ) ).Reason );
		t.Fire( "J2" );
		t.Fire( "J2" ); // and sinks it
		Assert.IsFalse( t.Match.AvailableOrders( 0, t.Keepers[0] ).Any( a => a.Kind == OrderKind.RapidFire ) );
		Assert.AreEqual( RejectReason.OrderNotAvailable, t.TryOrder( FleetOrder.Rapid( C( "B2" ), C( "B3" ), C( "B4" ) ) ).Reason );
	}

	[TestMethod]
	public void TorpedoPassesShotCellsAndStopsAtTheFirstHit()
	{
		var t = Unlocked();
		t.Fire( "G9" );
		t.Fire( "A10" );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "G1" ), 3 ) ); // column G from the south, battleship G3–G6
		Assert.AreEqual( "G10 G8 G7 G6", Text( t.LastShots().Select( s => s.Target ) ) );
		Assert.AreEqual( CellState.Unknown, t.Match.TargetBoardOf( 0 ).StateAt( C( "G5" ) ) );
		Assert.AreEqual( 1, t.Match.CurrentSeat );
	}

	[TestMethod]
	public void ScanCountsKeepsTheTurnAndCountsDown()
	{
		var t = Unlocked();
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "B1" ) ) ); // A1–C3: carrier A1 (hit), B1, C1
		Assert.AreEqual( 0, t.Match.CurrentSeat );
		Assert.AreEqual( BattleStep.AwaitingShot, t.Match.Step );
		var board = t.Match.TargetBoardOf( 0 );
		var area = board.SpottedAreas.Single();
		Assert.AreEqual( 2, area.Count );
		Assert.AreEqual( 8, area.Cells.Length, "the shot cell is not scanned" );
		Assert.AreEqual( RejectReason.OrderAlreadyGiven, t.TryOrder( FleetOrder.Aimed( OrderKind.Torpedo, C( "A5" ) ) ).Reason );
		Assert.AreEqual( 0, t.Match.AvailableOrders( 0, t.Keepers[0] ).Count );
		t.Fire( "B1" );
		Assert.AreEqual( (1, 7), t.Match.TargetBoardOf( 0 ).LeftIn( area ) );
		t.Fire( "B10" );
		t.Fire( "C1" );
		board = t.Match.TargetBoardOf( 0 );
		Assert.AreEqual( SpottedState.Empty, board.SpottedAt( C( "C3" ) ) );
		Assert.AreEqual( SpottedState.Unknown, board.SpottedAt( C( "D4" ) ) );
		Assert.AreEqual( SpottedState.Unknown, board.SpottedAt( C( "C1" ) ), "shot cells have nothing to spot" );
	}

	[TestMethod]
	public void ScanProvesShipsWhenOnlyShipsAreLeft()
	{
		var board = new TargetBoard( Open, RuleSetPresets.FleetOrders() );
		board.AddSpotted( new SpottedArea( new[] { C( "A1" ), C( "B1" ), C( "C1" ) }, 2 ) );
		Assert.AreEqual( SpottedState.Unknown, board.SpottedAt( C( "A1" ) ) );
		board.Apply( C( "A1" ), ShotResult.Miss );
		Assert.AreEqual( SpottedState.Ship, board.SpottedAt( C( "B1" ) ) );
		Assert.AreEqual( SpottedState.Ship, board.Clone().SpottedAt( C( "C1" ) ), "a copy keeps the scan" );
	}

	[TestMethod]
	public void WrongScanAnswersAreRefused()
	{
		var t = Unlocked();
		Table.Ok( t.TryOrder( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "E5" ) ) ) );
		Assert.AreEqual( 9, t.Match.PendingScan.Count );
		Assert.AreEqual( RejectReason.WrongPhase, t.Match.Fire( 0, C( "B2" ) ).Reason );
		Assert.AreEqual( RejectReason.WrongResolver, t.Match.ResolveScan( 0, 0 ).Reason );
		Assert.AreEqual( RejectReason.InvalidSeat, t.Match.ResolveScan( 2, 0 ).Reason );
		Assert.AreEqual( RejectReason.InconsistentResult, t.Match.ResolveScan( 1, 10 ).Reason );
		Assert.AreEqual( RejectReason.InconsistentResult, t.Match.ResolveScan( 1, -1 ).Reason );
		Table.Ok( t.Match.ResolveScan( 1, 0 ) );
		Assert.AreEqual( RejectReason.WrongPhase, t.Match.ResolveScan( 1, 0 ).Reason );
	}

	[TestMethod]
	public void OrdersGiveAwayTheQuarterExceptRapidFire()
	{
		var t = Unlocked();
		t.Order( FleetOrder.Rapid( C( "B2" ), C( "B3" ), C( "B4" ), C( "B5" ) ) );
		Assert.IsNull( t.Events.OfType<OrderGiven>().Last().Quarter );
		Assert.IsNull( t.Match.TargetBoardOf( 1 ).QuarterOf( new ShipClassId( "destroyer" ) ) );
		t.Fire( "E6" );
		t.WaitForOrders( "E7", "E8", "E9", "F8", "F9" );
		t.Order( FleetOrder.Aimed( OrderKind.Broadside, C( "E5" ) ) );
		var known = t.Match.TargetBoardOf( 1 );
		Assert.AreEqual( 1, known.QuarterOf( new ShipClassId( "battleship" ) ) );
		Assert.IsNull( t.Match.TargetBoardOf( 0 ).QuarterOf( new ShipClassId( "battleship" ) ) );
		known.MarkSunk( Ship( "battleship", "G3", Orientation.Vertical ) );
		Assert.IsNull( known.QuarterOf( new ShipClassId( "battleship" ) ), "no longer needed once it is sunk" );
	}

	[TestMethod]
	public void MalformedOrdersAreRefused()
	{
		var t = Unlocked();
		void Refused( RejectReason why, FleetOrder order, int strength, int? quarter ) =>
			Assert.AreEqual( why, t.Match.Execute( new GiveOrderCommand( 0, order, strength, quarter ) ).Reason );
		var strike = FleetOrder.Aimed( OrderKind.AirStrike, C( "A5" ) );
		Refused( RejectReason.InvalidOrder, strike, 0, 0 );
		Refused( RejectReason.InvalidOrder, strike, 6, 0 );
		Refused( RejectReason.InvalidOrder, strike, 5, null );
		Refused( RejectReason.InvalidOrder, strike, 5, 4 );
		Refused( RejectReason.InvalidOrder, strike with { Rotation = 4 }, 5, 0 );
		Refused( RejectReason.InvalidOrder, strike with { Aim = new Coord( 10, 0 ) }, 5, 0 );
		Refused( RejectReason.InvalidOrder, strike with { Kind = (OrderKind)9 }, 5, 0 );
		Refused( RejectReason.InvalidOrder, strike with { Targets = new[] { C( "A1" ) } }, 5, 0 );
		Refused( RejectReason.InvalidOrder, FleetOrder.Rapid( C( "B2" ), C( "B3" ), C( "B4" ), C( "B5" ) ), 2, 1 );
		Refused( RejectReason.DuplicateTarget, FleetOrder.Rapid( C( "B2" ), C( "B2" ), C( "B4" ), C( "B5" ) ), 2, null );
		Refused( RejectReason.AlreadyShot, FleetOrder.Rapid( C( "A1" ), C( "B2" ), C( "B4" ), C( "B5" ) ), 2, null );
		Assert.AreEqual( RejectReason.NotYourTurn, t.Match.Execute( new GiveOrderCommand( 1, strike, 5, 0 ) ).Reason );
		Assert.AreEqual( RejectReason.InvalidSeat, t.Match.Execute( new GiveOrderCommand( 2, strike, 5, 0 ) ).Reason );
		Assert.AreEqual( 0, FleetOrders.All.Max( k => t.Match.OrderCooldown( 0, k ) ), "a refusal costs nothing" );
	}

	[TestMethod]
	public void AnOrderNeedsSomethingToFind()
	{
		var t = Unlocked();
		foreach ( var c in new[] { "D9", "E9", "F9", "E8", "E10" } )
		{
			t.Fire( c );
			t.Fire( c );
		}

		Assert.AreEqual( RejectReason.OrderWithoutTarget, t.TryOrder( FleetOrder.Aimed( OrderKind.Broadside, C( "E9" ) ) ).Reason );
	}

	[TestMethod]
	public void ATimeoutAfterAScanLosesOnlyTheShot()
	{
		var rules = RuleSetPresets.FleetOrders();
		rules.TurnTimerSeconds = 30;
		var t = new Table( rules );
		t.Fire( "A1" );
		t.Fire( "E5" );
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "E5" ) ) );
		Table.Ok( t.Match.TimeOut( 0 ) );
		Assert.AreEqual( 1, t.Match.CurrentSeat );
		Assert.AreEqual( 1, t.Match.TargetBoardOf( 0 ).SpottedAreas.Count );
		Assert.IsFalse( t.Match.OrderGivenThisTurn );
	}

	[TestMethod]
	public void KeeperKnowsNoOrderWithoutTheShip()
	{
		var keeper = new LocalFleetKeeper( Open, RuleSetPresets.FleetOrders(), new Fleet( new[] { Ship( "carrier", "A1", Orientation.Horizontal ) } ) );
		Assert.AreEqual( 0, keeper.StrengthOf( OrderKind.Torpedo ) );
		Assert.ThrowsExactly<InvalidOperationException>( () => keeper.QuarterOf( OrderKind.Torpedo, 1 ) );
	}

	// ---- record and statistics

	[TestMethod]
	public void RecordKeepsOrdersAndReplays()
	{
		var t = Unlocked();
		t.Order( FleetOrder.Aimed( OrderKind.SpotterPlane, C( "B1" ), 1 ) );
		t.Fire( "B1" );
		t.Order( FleetOrder.Rapid( C( "B2" ), C( "B3" ), C( "B4" ), C( "B5" ) ) );
		t.WaitForOrders( "E7", "E8", "E9", "F8", "F9" );
		t.Order( FleetOrder.Aimed( OrderKind.Torpedo, C( "G1" ), 3 ) );
		Table.Ok( t.Match.Forfeit( 1 ) );
		var json = t.Match.ToRecord().ToJson();
		var back = MatchRecord.FromJson( json );
		Assert.AreEqual( json, back.ToJson() );
		Assert.IsTrue( back.Settings.Rules.FleetOrders );
		Assert.IsTrue( MatchReplayer.Replay( back ).Success );
		var stats = MatchStats.From( back );
		// Seat 0: A1, B1, five misses, then the torpedo G10, G9, G8, G7, G6. The scan is no shot and no extra turn.
		Assert.AreEqual( 12, stats.Seat( 0 ).ShotsFired );
		Assert.AreEqual( 3, stats.Seat( 0 ).Hits );
		Assert.AreEqual( 8, stats.Seat( 0 ).TurnsTaken );
		Assert.AreEqual( 10, stats.Seat( 1 ).ShotsFired );
	}

	[TestMethod]
	public void OlderRecordsReadWithoutOrders()
	{
		var json = new Table( RuleSetPresets.Classic() ).Match.ToRecord().ToJson();
		Assert.IsFalse( json.Contains( "fleetOrders" ) );
		Assert.IsFalse( MatchRecord.FromJson( json ).Settings.Rules.FleetOrders );
	}

	// ---- AI

	[TestMethod]
	public void HardUsesTheQuarterAndTheScan()
	{
		var rules = RuleSetPresets.FleetOrders();
		var board = new TargetBoard( Open, rules );
		foreach ( var id in new[] { "battleship", "cruiser", "submarine", "destroyer" } )
		{
			board.RevealQuarter( new ShipClassId( id ), 3 );
		}

		board.RevealQuarter( new ShipClassId( "carrier" ), 3 );
		var density = HardAi.Density( board, rules );
		Assert.AreEqual( 0, density[Open.IndexOf( C( "A1" ) )] );
		Assert.IsTrue( density[Open.IndexOf( C( "H8" ) )] > 0 );

		board = new TargetBoard( Open, rules );
		board.AddSpotted( new SpottedArea( new[] { C( "A1" ), C( "B1" ), C( "C1" ), C( "A2" ) }, 3 ) );
		var chances = HardAi.HitChances( board, rules );
		Assert.AreEqual( 3, new[] { "A1", "B1", "C1", "A2" }.Sum( c => chances[Open.IndexOf( C( c ) )] ), 0.2 );
		Assert.IsTrue( new HardAi().ChooseTarget( board, rules, new DeterministicRng( 1 ) ).X <= 2 );
		board.Apply( C( "A2" ), ShotResult.Miss );
		Assert.AreEqual( 0, new HardAi().ChooseTarget( board, rules, new DeterministicRng( 1 ) ).Y );
	}

	[TestMethod]
	public void NormalSearchesWhereTheScanSaysAndSkipsEmptyWater()
	{
		var rules = RuleSetPresets.FleetOrders();
		var board = new TargetBoard( Open, rules );
		var area = new[] { C( "D4" ), C( "E4" ), C( "D5" ), C( "E5" ) };
		board.AddSpotted( new SpottedArea( area, 1 ) );
		for ( var seed = 1UL; seed < 20; seed++ )
		{
			CollectionAssert.Contains( area, new NormalAi().ChooseTarget( board, rules, new DeterministicRng( seed ) ) );
		}

		board = new TargetBoard( Open, rules );
		board.AddSpotted( new SpottedArea( area, 0 ) );
		for ( var seed = 1UL; seed < 50; seed++ )
		{
			CollectionAssert.DoesNotContain( area, new NormalAi().ChooseTarget( board, rules, new DeterministicRng( seed ) ) );
		}
	}

	[TestMethod]
	public void EveryDifficultyGivesLegalOrdersOnEveryMap()
	{
		foreach ( var id in MapPresets.AllIds )
		{
			foreach ( var difficulty in Enum.GetValues<AiDifficulty>() )
			{
				var given = new HashSet<OrderKind>();
				for ( var seed = 1UL; seed <= 25; seed++ )
				{
					var match = OrderDuel.Play( id, difficulty, difficulty, seed, e =>
					{
						if ( e is OrderGiven o )
						{
							given.Add( o.Order.Kind );
						}
					} );
					Assert.IsTrue( MatchReplayer.Replay( MatchRecord.FromJson( match.ToRecord().ToJson() ) ).Success );
				}

				Assert.AreEqual( 5, given.Count, $"{difficulty} on {id} uses every order" );
			}
		}
	}

	[TestMethod]
	[TestCategory( "Simulation" )]
	public void HarderAiWinsMoreFleetOrdersMatches()
	{
		Assert.IsTrue( OrderDuel.WinRate( AiDifficulty.Hard, AiDifficulty.Normal, 400 ) > 0.58 );
		Assert.IsTrue( OrderDuel.WinRate( AiDifficulty.Normal, AiDifficulty.Easy, 400 ) > 0.65 );
	}

	[TestMethod]
	[TestCategory( "Simulation" )]
	public void OrdersShortenTheMatchAndTheStartIsFair()
	{
		var turns = 0;
		var first = 0;
		const int games = 600;
		for ( var i = 0; i < games; i++ )
		{
			var m = OrderDuel.Play( "open_sea", AiDifficulty.Hard, AiDifficulty.Hard, (ulong)(9000 + i) );
			turns += m.TurnNumber;
			first += m.Winner == m.StartingSeat ? 1 : 0;
		}

		var perPlayer = turns / 2.0 / games;
		Console.WriteLine( $"turns per player {perPlayer:0.0}, starting seat wins {100.0 * first / games:0}%" );
		Assert.IsTrue( perPlayer is > 18 and < 29, $"{perPlayer:0.0} turns" );
		Assert.IsTrue( first / (double)games is > 0.42 and < 0.6, $"start wins {first}/{games}" );
	}
}

/// <summary>AI against AI with fleet orders, through the real match engine.</summary>
internal static class OrderDuel
{
	private sealed class Seat( AiDifficulty difficulty, DeterministicRng rng ) : IOrderController
	{
		private readonly IAiStrategy _ai = AiFactory.Create( difficulty );

		public SeatKind Kind => SeatKind.Ai;

		public IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount ) => new[] { _ai.ChooseTarget( board, rules, rng ) };

		public FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available ) => _ai.ChooseOrder( board, rules, available, rng );
	}

	public static CoreMatch Play( string mapId, AiDifficulty a, AiDifficulty b, ulong seed, Action<MatchEvent>? onEvent = null )
	{
		var grid = MapPresets.ById( mapId )!;
		var rules = RuleSetPresets.FleetOrders();
		rules.Emplacements = false; // the orders alone; EmplacementTests plays with both
		var keepers = new IFleetKeeper[2];
		for ( var i = 0; i < 2; i++ )
		{
			Assert.IsTrue( AiPlacement.TryPlace( grid, rules, new DeterministicRng( seed, (ulong)(1 + i) ), out var fleet ) );
			keepers[i] = new LocalFleetKeeper( grid, rules, fleet );
		}

		var seats = new ISeatController[] { new Seat( a, new DeterministicRng( seed, 3 ) ), new Seat( b, new DeterministicRng( seed, 4 ) ) };
		var match = new CoreMatch( new MatchSettings( rules, grid, seed, "duel" ) );
		new MatchRunner( match, keepers, seats, onEvent ).RunToEnd( 400 );
		return match;
	}

	public static double WinRate( AiDifficulty a, AiDifficulty b, int games )
	{
		var wins = 0;
		Parallel.For( 0, games, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
		{
			if ( Play( "open_sea", a, b, (ulong)(5000 + i) ).Winner == 0 )
			{
				Interlocked.Increment( ref wins );
			}
		} );
		Console.WriteLine( $"{a} beats {b}: {100.0 * wins / games:0}%" );
		return wins / (double)games;
	}
}
