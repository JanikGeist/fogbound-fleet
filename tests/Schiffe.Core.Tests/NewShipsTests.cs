using System.Collections.Concurrent;
using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using CoreMatch = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

/// <summary>Chosen fleets, the battlecruiser's bracket and the frigate's sonar.</summary>
[TestClass]
public class NewShipsTests
{
	private static readonly GridShape Open = MapPresets.ById( "open_sea" )!;

	private static Coord C( string s ) => Coord.TryParse( s, out var c ) ? c : throw new ArgumentException( s );

	private static string Text( IEnumerable<Coord> cells ) => string.Join( " ", cells );

	private static RuleSet Rules()
	{
		var rules = RuleSetPresets.FleetOrders();
		rules.ChooseShips = true;
		return rules;
	}

	private static ShipPlacement Ship( ShipClassDef cls, string at, Orientation o ) => new( cls.Id, C( at ), o, cls.Length );

	/// <summary>Carrier A1–E1, battlecruiser G3–G6, frigate A8–C8, submarine H8–J8, destroyer J1–J2.</summary>
	private static Fleet TestFleet() => new( new[]
	{
		Ship( RuleSetPresets.Carrier, "A1", Orientation.Horizontal ), Ship( RuleSetPresets.Battlecruiser, "G3", Orientation.Vertical ),
		Ship( RuleSetPresets.Frigate, "A8", Orientation.Horizontal ), Ship( RuleSetPresets.Submarine, "H8", Orientation.Horizontal ),
		Ship( RuleSetPresets.Destroyer, "J1", Orientation.Vertical ),
	} );

	/// <summary>Both seats on <see cref="TestFleet"/>, seat 0 to move.</summary>
	private sealed class Table
	{
		public readonly CoreMatch Match;
		public readonly IFleetKeeper[] Keepers;
		public readonly List<MatchEvent> Events = new();

		public Table( GridShape? map = null, params Emplacement[] defence )
		{
			map ??= Open;
			Match = new CoreMatch( new MatchSettings( Rules(), map, 1, "t" ) );
			Keepers = new IFleetKeeper[] { new LocalFleetKeeper( map, Rules(), TestFleet() ), new LocalFleetKeeper( map, Rules(), TestFleet(), defence ) };
			Ok( Match.Start() );
			Ok( Match.CommitFleet( 0, 5 ) );
			Ok( Match.CommitFleet( 1, 5 ) );
			Ok( Match.SetStartingSeat( 0 ) );
		}

		public TargetBoard Board => Match.TargetBoardOf( 0 );

		public static void Ok( CommandResult r ) => Assert.IsTrue( r.IsAccepted, r.Reason?.ToString() );

		public void Fire( string cell )
		{
			Ok( Match.Fire( Match.CurrentSeat, C( cell ) ) );
			Answer();
		}

		/// <summary>Seat 0 fires at each cell, seat 1 at water in between.</summary>
		public void Fire( params string[] cells )
		{
			foreach ( var c in cells )
			{
				Fire( c );
				Fire( $"{(char)('A' + (_idle % 6))}{9 + (_idle / 6)}" );
				_idle++;
			}
		}

		private int _idle;

		public CommandResult Try( FleetOrder order ) => Match.GiveOrder( Match.CurrentSeat, order, Keepers[Match.CurrentSeat] );

		public string Order( FleetOrder order )
		{
			Events.Clear();
			Ok( Try( order ) );
			Answer();
			return Text( Events.OfType<ShotResolved>().Select( s => s.Target ) );
		}

		private void Answer()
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
	}

	private static FleetOrder Bracket( string aim, int rotation ) => FleetOrder.Aimed( OrderKind.Bracket, C( aim ), rotation );

	// ---- Choosing ships ----

	[TestMethod]
	public void SixFleetsAreLegalAndAllHaveTheSameLengths()
	{
		var fleets = Rules().LegalFleets();
		Assert.AreEqual( 6, fleets.Count );
		CollectionAssert.AreEqual( RuleSetPresets.FleetOrders().ExpandFleet(), fleets[0], "the standard fleet comes first" );
		foreach ( var fleet in fleets )
		{
			CollectionAssert.AreEqual( new[] { 5, 4, 3, 3, 2 }, fleet.Select( s => s.Length ).OrderByDescending( l => l ).ToArray() );
			Assert.AreEqual( 5, fleet.Distinct().Count(), "no ship twice" );
			Assert.IsTrue( Rules().IsLegalFleet( fleet ) );
		}

		Assert.AreEqual( 6, fleets.Select( f => string.Join( " ", f.Select( s => s.Id.Value ).Order() ) ).Distinct().Count() );
		Assert.AreEqual( 1, RuleSetPresets.FleetOrders().LegalFleets().Count, "without the choice only the standard fleet" );
		Assert.IsNull( RuleSetPresets.FleetOrders().FindClass( RuleSetPresets.Frigate.Id ) );
	}

	[TestMethod]
	public void FullFleetMayRepeatAClassAsOftenAsItsStandardFleet()
	{
		var rules = RuleSetPresets.FullFleet();
		rules.ChooseShips = true;
		Assert.AreEqual( 3 * 10, rules.LegalFleets().Count, "two of two fours, three of three threes" );
		Assert.IsTrue( rules.LegalFleets().TrueForAll( f => f.Count == 10 && f.Sum( s => s.Length ) == rules.TotalShipCells ) );
	}

	[TestMethod]
	public void AFleetWithBothFoursIsRefused()
	{
		var both = new Fleet( new[]
		{
			Ship( RuleSetPresets.Battleship, "A1", Orientation.Horizontal ), Ship( RuleSetPresets.Battlecruiser, "G3", Orientation.Vertical ),
			Ship( RuleSetPresets.Frigate, "A8", Orientation.Horizontal ), Ship( RuleSetPresets.Submarine, "H8", Orientation.Horizontal ),
			Ship( RuleSetPresets.Cruiser, "A5", Orientation.Horizontal ),
		} );
		Assert.AreEqual( PlacementError.WrongComposition, PlacementValidator.ValidateFleet( Open, Rules(), both ).Reason );
		Assert.IsTrue( PlacementValidator.ValidateFleet( Open, Rules(), TestFleet() ).IsValid );
		Assert.AreEqual( PlacementError.UnknownClass, PlacementValidator.ValidateFleet( Open, RuleSetPresets.FleetOrders(), TestFleet() ).Reason );
	}

	[TestMethod]
	public void TheEnemyLearnsAClassWhenItActsOrSinks()
	{
		var t = new Table();
		string Known() => string.Join( " ", t.Board.RemainingShips.Select( s => $"{s.Id.Value}{s.Length}" ) );
		Assert.AreEqual( "unknown5 unknown4 unknown3 unknown3 unknown2", Known() );
		t.Fire( "J1" );
		t.Fire( "J1" );
		t.Fire( "J2" );
		Assert.AreEqual( "unknown5 unknown4 unknown3 unknown3", Known(), "sunk" );
		Table.Ok( t.Try( Bracket( "J1", 0 ) ) );
		var seenByOne = t.Match.TargetBoardOf( t.Match.Resolver );
		Assert.IsTrue( seenByOne.RemainingShips.Contains( RuleSetPresets.Battlecruiser ), "acted" );
		Assert.IsFalse( seenByOne.MayHaveAfloat( RuleSetPresets.Battleship.Id ), "its place is taken" );
		Assert.IsTrue( seenByOne.MayHaveAfloat( RuleSetPresets.Cruiser.Id ) );
	}

	[TestMethod]
	public void WithoutTheChoiceTheNewOrdersAreRefused()
	{
		var match = new CoreMatch( new MatchSettings( RuleSetPresets.FleetOrders(), Open, 1, "t" ) );
		Table.Ok( match.Start() );
		Table.Ok( match.CommitFleet( 0, 5 ) );
		Table.Ok( match.CommitFleet( 1, 5 ) );
		Table.Ok( match.SetStartingSeat( 0 ) );
		Table.Ok( match.Fire( 0, C( "A1" ) ) );
		Table.Ok( match.Resolve( 1, C( "A1" ), ShotResult.Hit ) );
		Assert.AreEqual( RejectReason.OrderNotAvailable, match.Execute( new GiveOrderCommand( 1, Bracket( "A1", 0 ), 4, 0 ) ).Reason );
		Assert.AreEqual( RejectReason.OrderNotAvailable, match.Execute( new GiveOrderCommand( 1, FleetOrder.Ping( C( "A1" ) ), 3, 0 ) ).Reason );
	}

	// ---- Bracket ----

	[TestMethod]
	public void ABracketHasFiveFourAndThreeShells()
	{
		CollectionAssert.AreEqual( new[] { 5, 4, 3, 3 }, new[] { 4, 3, 2, 1 }.Select( s => OrderPattern.Size( OrderKind.Bracket, s, 10 ) ).ToArray() );
	}

	[TestMethod]
	[DataRow( "G4", 1, "G5 G3 G6 G2 G7", true )] // one hit was enough to sink a ship of four
	[DataRow( "G4", 0, "H4 F4", false )] // the wrong line: both sides miss at once
	[DataRow( "G4", 3, "G3 G5 G2 G6 G7", true )] // the first shell goes north, the third past the bow
	[DataRow( "C1", 0, "D1 B1 E1 A1 F1", true )] // even a carrier, without a miss before it sinks
	public void ABracketWalksOutwardsUntilBothSidesMiss( string hit, int rotation, string cells, bool sinks )
	{
		var t = new Table();
		t.Fire( new[] { hit } );
		Assert.AreEqual( cells, t.Order( Bracket( hit, rotation ) ) );
		Assert.AreEqual( sinks, t.Events.OfType<ShipSunk>().Any() );
		Assert.AreEqual( 1, t.Match.CurrentSeat, "it replaces the turn's shot" );
	}

	[TestMethod]
	public void ABracketPassesOverHitsAndStopsAtKnownWater()
	{
		var t = new Table();
		t.Fire( "B1", "C1", "F1" );
		Assert.AreEqual( "D1 A1 E1", t.Order( Bracket( "C1", 0 ) ) );
		Assert.IsTrue( t.Events.OfType<ShipSunk>().Any() );

		t = new Table();
		t.Fire( "G4", "H4", "F4" );
		Assert.AreEqual( RejectReason.OrderWithoutTarget, t.Try( Bracket( "G4", 0 ) ).Reason, "both ends are closed" );
		Assert.AreEqual( RejectReason.OrderWithoutTarget, t.Try( Bracket( "H4", 0 ) ).Reason, "aimed at a known miss" );
		Assert.AreEqual( "C5 D5 B5", t.Order( Bracket( "C5", 0 ) ), "open water takes the first shell" );
	}

	[TestMethod]
	public void TheAimShowsHowFarABracketMayRun()
	{
		var t = new Table();
		t.Fire( new[] { "G4" } );
		string Reach( string aim, int rotation, int strength ) => Text( OrderPattern.BracketReach( Bracket( aim, rotation ), strength, t.Board ) );
		Assert.AreEqual( "H4 F4", Text( OrderPattern.CellsOn( Bracket( "G4", 0 ), 4, t.Board ) ) );
		Assert.AreEqual( "I4 J4 E4 D4 C4", Reach( "G4", 0, 4 ), "the first side has a shell more, but the map ends" );
		Assert.AreEqual( "E4 D4 C4 I4 J4", Reach( "G4", 2, 4 ) );
		Assert.AreEqual( "G6 G2", Reach( "G4", 1, 1 ), "three shells" );
		Assert.AreEqual( "", Reach( "G4", 0, 0 ), "no ship, no shells" );
	}

	[TestMethod]
	public void ABracketTurnsAlongTheHitsBesideIt()
	{
		var t = new Table();
		t.Fire( "G4", "G5", "F1" );
		int Turn( string aim, int rotation ) => OrderPattern.BracketTurn( C( aim ), rotation, 4, t.Board );
		Assert.AreEqual( 1, Turn( "G4", 0 ) );
		Assert.AreEqual( 3, Turn( "G4", 3 ), "already along the line" );
		Assert.AreEqual( 1, Turn( "G6", 0 ), "the open cell at the end of the hits" );
		Assert.AreEqual( 2, Turn( "C7", 2 ), "nothing near: as it was" );
		Assert.AreEqual( 0, Turn( "F1", 0 ), "a known miss has no line" );
	}

	[TestMethod]
	public void ACoastalBatteryAnswersABracketInRange()
	{
		var map = MapPresets.ById( "archipelago" )!;
		var battery = new Emplacement( EmplacementKind.CoastalBattery, C( "F5" ) );
		var t = new Table( map, battery, new Emplacement( EmplacementKind.Mine, C( "K11" ) ) );
		t.Fire( new[] { "A1" } );
		Assert.AreEqual( "H5 H6 H4", t.Order( Bracket( "H5", 1 ) ) );
		Assert.IsTrue( t.Events.OfType<EmplacementsActed>().Single().Acting.Contains( battery ) );
		Assert.IsTrue( t.Match.CounterTargets!.All( c => Quarters.Contains( t.Events.OfType<OrderGiven>().Single().Quarter!.Value, c, map ) ) );
	}

	// ---- Sonar ----

	[TestMethod]
	public void SonarNamesTheDistanceAndClearsTheWaterInside()
	{
		var t = new Table();
		t.Fire( new[] { "A1" } );
		Assert.AreEqual( "", t.Order( FleetOrder.Ping( C( "D5" ) ) ) );
		var echoes = t.Events.OfType<SonarResolved>().Single().Echoes;
		Assert.AreEqual( 3, echoes[0].Distance, "D5 to the battlecruiser in G and the frigate in row 8" );
		Assert.AreEqual( 1, t.Match.CurrentSeat, "it was the turn's shot" );
		Assert.AreEqual( SpottedState.Empty, t.Board.SpottedAt( C( "F7" ) ) );
		Assert.AreEqual( SpottedState.Unknown, t.Board.SpottedAt( C( "G5" ) ) );
		t.Fire( "F9" );
		t.Fire( "G5" );
		Assert.AreEqual( 0, t.Board.OpenIn( echoes[0] ).Count, "explained by the hit" );
	}

	[TestMethod]
	public void SonarDoesNotHearShipsThatWereHitThere()
	{
		var t = new Table();
		t.Fire( "J1", "J2" );
		t.Order( FleetOrder.Ping( C( "J2" ) ) );
		Assert.AreEqual( 3, t.Events.OfType<SonarResolved>().Single().Echoes[0].Distance, "the wreck is silent, G3 is next" );
	}

	[TestMethod]
	public void TheLastCellOfARingIsCertain()
	{
		var board = new TargetBoard( Open, Rules() );
		board.AddEcho( C( "A1" ), 1, 9 );
		Assert.AreEqual( SpottedState.Empty, board.SpottedAt( C( "A1" ) ) );
		board.Apply( C( "A2" ), ShotResult.Miss );
		Assert.AreEqual( SpottedState.Unknown, board.SpottedAt( C( "B2" ) ) );
		board.Apply( C( "B1" ), ShotResult.Miss );
		Assert.AreEqual( SpottedState.Ship, board.SpottedAt( C( "B2" ) ) );
		Assert.AreEqual( SpottedState.Ship, board.Clone().SpottedAt( C( "B2" ) ) );
	}

	[TestMethod]
	public void AnIslandBlocksTheSonar()
	{
		var grid = new GridShape( 7, 7, new[] { C( "D4" ) } );
		Assert.IsFalse( Sonar.Hears( grid, C( "B4" ), C( "F4" ) ), "straight behind it" );
		Assert.IsFalse( Sonar.Hears( grid, C( "B2" ), C( "F6" ) ), "diagonally" );
		Assert.IsFalse( Sonar.Hears( grid, C( "A4" ), C( "G5" ) ), "the line cuts it" );
		Assert.IsTrue( Sonar.Hears( grid, C( "C3" ), C( "C6" ) ), "beside it" );
		Assert.IsTrue( Sonar.Hears( grid, C( "C5" ), C( "E3" ) ) == Sonar.Hears( grid, C( "E3" ), C( "C5" ) ) );
		Assert.IsTrue( Sonar.Hears( grid, C( "C4" ), C( "D5" ) ), "past its corner" );
		foreach ( var a in grid.WaterCells )
		{
			foreach ( var b in grid.WaterCells )
			{
				Assert.AreEqual( Sonar.Hears( grid, a, b ), Sonar.Hears( grid, b, a ), $"{a} {b}" );
			}
		}
	}

	[TestMethod]
	public void ADecoyHulkEchoesAndADamagedFrigateHearsLess()
	{
		var map = MapPresets.ById( "archipelago" )!;
		var t = new Table( map, new Emplacement( EmplacementKind.DecoyHulk, C( "K11" ) ), new Emplacement( EmplacementKind.ListeningPost, C( "F5" ) ) );
		t.Fire( new[] { "A1" } );
		Assert.AreEqual( RejectReason.InvalidOrder, t.Try( FleetOrder.Ping( C( "A1" ), C( "A3" ) ) ).Reason, "only one ping" );
		Assert.AreEqual( RejectReason.InvalidOrder, t.Try( FleetOrder.Ping( C( "B2" ) ) ).Reason, "not on land" );
		t.Order( FleetOrder.Ping( C( "K11" ) ) );
		Assert.AreEqual( 0, t.Events.OfType<SonarResolved>().Single().Echoes[0].Distance, "the hulk" );
		Assert.AreEqual( 10, Sonar.RangeOf( 3, map ), "all of 11 x 11" );
		Assert.AreEqual( 5, Sonar.RangeOf( 2, map ) );
		Assert.AreEqual( 3, Sonar.RangeOf( 1, map ) );
	}

	[TestMethod]
	public void ImpossibleSonarAnswersAreRefused()
	{
		var t = new Table();
		t.Fire( new[] { "A1" } );
		Table.Ok( t.Try( FleetOrder.Ping( C( "A1" ) ) ) );
		foreach ( var answer in new[] { new[] { 1, 1 }, new[] { 0 }, new[] { 10 }, new[] { -2 } } )
		{
			Assert.AreEqual( RejectReason.InconsistentResult, t.Match.Execute( new ResolveSonarCommand( 1, answer ) ).Reason, string.Join( ",", answer ) );
		}

		Assert.AreEqual( RejectReason.WrongResolver, t.Match.Execute( new ResolveSonarCommand( 0, new[] { 1 } ) ).Reason );
		Table.Ok( t.Match.Execute( new ResolveSonarCommand( 1, new[] { 1 } ) ) );
		Assert.AreEqual( RejectReason.WrongPhase, t.Match.Execute( new ResolveSonarCommand( 1, new[] { 1 } ) ).Reason );
	}

	// ---- Whole matches ----

	/// <summary>On every map and difficulty: what scans and pings prove is true, and the record replays.</summary>
	[TestMethod]
	public void AiMatchesWithChosenFleetsProveNothingFalseAndReplay()
	{
		var given = new ConcurrentBag<OrderKind>();
		var jobs = from map in MapPresets.AllIds from ai in new[] { AiDifficulty.Easy, AiDifficulty.Normal, AiDifficulty.Hard } from seed in Enumerable.Range( 0, 8 ) select (map, ai, seed);
		Parallel.ForEach( jobs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, j =>
		{
			var fleets = Rules().LegalFleets();
			var duel = new FleetDuel( j.map, j.ai, fleets[^1], fleets[j.seed % 6], (ulong)(400 + j.seed) );
			duel.OnEvent = e =>
			{
				if ( e is OrderGiven o )
				{
					given.Add( o.Order.Kind );
				}

				if ( e is not (SonarResolved or ScanResolved) )
				{
					return;
				}

				for ( var seat = 0; seat < 2; seat++ )
				{
					var board = duel.Match.TargetBoardOf( seat );
					foreach ( var c in board.Shape.WaterCells )
					{
						var ship = duel.Fleets[1 - seat].ShipIndexAt( c ) >= 0;
						Assert.IsFalse( board.SpottedAt( c ) == (ship ? SpottedState.Empty : SpottedState.Ship), $"{j} {c}" );
					}
				}
			};
			duel.Play();
			var record = MatchRecord.FromJson( duel.Match.ToRecord().ToJson() );
			Assert.IsTrue( MatchReplayer.Replay( record ).Success, j.ToString() );
		} );
		Assert.IsTrue( given.Contains( OrderKind.Bracket ) && given.Contains( OrderKind.Sonar ) );
	}

	[TestMethod]
	public void OnlyEasyKeepsTheStandardFleet()
	{
		var rng = new DeterministicRng( 5 );
		var standard = Rules().ExpandFleet();
		Assert.IsTrue( Enumerable.Range( 0, 20 ).All( _ => AiPlacement.ChooseShips( Rules(), AiDifficulty.Easy, rng ).SequenceEqual( standard ) ) );
		Assert.AreEqual( 6, Enumerable.Range( 0, 100 ).Select( _ => string.Join( " ", AiPlacement.ChooseShips( Rules(), AiDifficulty.Hard, rng ) ) ).Distinct().Count() );
	}

	/// <summary>Every legal fleet against random legal fleets. Seats change, so the start doesn't count.</summary>
	[TestMethod]
	[TestCategory( "Simulation" )]
	[DataRow( "open_sea" )]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	public void NoFleetDecidesTheMatch( string map )
	{
		const int games = 1200;
		var fleets = Rules().LegalFleets();
		var worst = 0.0;
		foreach ( var fleet in fleets )
		{
			var wins = 0;
			var turns = 0;
			var orders = new int[FleetOrders.All.Length];
			var hits = new int[FleetOrders.All.Length];
			Parallel.For( 0, games, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
			{
				var seat = i & 1;
				var seed = (ulong)(9000 + (i / 2));
				var other = fleets[new DeterministicRng( seed, 8 ).NextInt( fleets.Count )];
				var duel = new FleetDuel( map, AiDifficulty.Hard, seat == 0 ? fleet : other, seat == 1 ? fleet : other, seed );
				OrderKind? running = null;
				duel.OnEvent = e =>
				{
					switch ( e )
					{
						case TurnStarted:
							running = null;
							break;
						case OrderGiven o when o.Attacker == seat:
							running = o.Order.Kind;
							Interlocked.Increment( ref orders[(int)o.Order.Kind] );
							break;
						case ShotResolved s when s.Attacker == seat && running is { } kind && s.Result.Outcome is ShotOutcome.Hit or ShotOutcome.Sunk:
							Interlocked.Increment( ref hits[(int)kind] );
							break;
					}
				};
				duel.Play();
				Interlocked.Add( ref wins, duel.Match.Winner == seat ? 1 : 0 );
				Interlocked.Add( ref turns, duel.Match.TurnNumber );
			} );
			var rate = wins / (double)games;
			worst = Math.Max( worst, Math.Abs( rate - 0.5 ) );
			var used = string.Join( ", ", FleetOrders.All.Where( k => orders[(int)k] > 0 ).Select( k => $"{k} {orders[(int)k] / (double)games:0.00}×{hits[(int)k] / (double)orders[(int)k]:0.00}" ) );
			Console.WriteLine( $"{map} {string.Join( "+", fleet.Skip( 1 ).Take( 3 ).Select( s => s.Id.Value ) )}: wins {100 * rate:0.0}%, {turns / 2.0 / games:0.0} turns; {used}" );
		}

		Assert.IsTrue( worst < 0.08, $"a fleet is {100 * worst:0.0} points off" );
	}
}

/// <summary>AI against AI with chosen fleets and random emplacements.</summary>
internal sealed class FleetDuel
{
	private readonly IFleetKeeper[] _keepers = new IFleetKeeper[2];
	private readonly ISeatController[] _seats;

	public FleetDuel( string map, AiDifficulty ai, List<ShipClassDef> first, List<ShipClassDef> second, ulong seed )
	{
		var grid = MapPresets.ById( map )!;
		var rules = RuleSetPresets.FleetOrders();
		rules.ChooseShips = true;
		for ( var i = 0; i < 2; i++ )
		{
			Assert.IsTrue( AiPlacement.TryPlace( grid, rules, i == 0 ? first : second, new DeterministicRng( seed, (ulong)(1 + i) ), out var fleet ) );
			Assert.IsTrue( PlacementValidator.ValidateFleet( grid, rules, fleet ).IsValid );
			Fleets[i] = fleet;
			_keepers[i] = new LocalFleetKeeper( grid, rules, fleet, AiEmplacements.Place( grid, rules, c => fleet.ShipIndexAt( c ) >= 0, new DeterministicRng( seed, (ulong)(5 + i) ) ) );
		}

		Match = new CoreMatch( new MatchSettings( rules, grid, seed, "fleets" ) );
		_seats = new ISeatController[] { new Seat( ai, new DeterministicRng( seed, 3 ) ), new Seat( ai, new DeterministicRng( seed, 4 ) ) };
	}

	public CoreMatch Match { get; }

	public Fleet[] Fleets { get; } = new Fleet[2];

	public Action<MatchEvent>? OnEvent { get; set; }

	public void Play() => new MatchRunner( Match, _keepers, _seats, OnEvent ).RunToEnd( 500 );

	private sealed class Seat( AiDifficulty difficulty, DeterministicRng rng ) : IOrderController
	{
		private readonly IAiStrategy _ai = AiFactory.Create( difficulty );

		public SeatKind Kind => SeatKind.Ai;

		public IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount ) => new[] { _ai.ChooseTarget( board, rules, rng ) };

		public FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available ) => _ai.ChooseOrder( board, rules, available, rng );
	}
}
