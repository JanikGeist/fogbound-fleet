using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Game;
using MatchSetup = Schiffe.Game.MatchSetup;

namespace Schiffe.Core.Tests;

/// <summary>Choosing ships in the game: the tray, the saved fleet, the order bar and what the enemy list shows.</summary>
[TestClass]
public class ShipChoiceTests
{
	private static RuleSet Rules()
	{
		var rules = RuleSetPresets.FleetOrders();
		rules.ChooseShips = true;
		return rules;
	}

	private static MatchSession Session( string? ships = null, AiDifficulty? auto = null, ulong seed = 1, string map = "open_sea", string rules = "fleet_orders" )
		=> new( new MatchSetup { RuleSetId = rules, MapId = map, Seed = seed, Difficulty = AiDifficulty.Hard, AutoPlayHuman = auto, Ships = ships }.Resolve() );

	private static string Ids( IEnumerable<ShipClassDef> ships ) => string.Join( ',', ships.Select( c => c.Id.Value ) );

	[TestMethod]
	[DataRow( "classic", 6 )]
	[DataRow( "salvo", 6 )]
	[DataRow( "fleet_orders", 6 )]
	[DataRow( "full_fleet", 30 )] // two of 4 cells from two classes, three of 3 cells from three
	public void EveryRuleSetHasAChoiceWithTheSameSizes( string id, int fleets )
	{
		var rules = Session( rules: id ).Rules;
		var lengths = rules.ExpandFleet().Select( c => c.Length ).Order().ToList();
		Assert.AreEqual( fleets, rules.LegalFleets().Count );
		foreach ( var fleet in rules.LegalFleets() )
		{
			CollectionAssert.AreEqual( lengths, fleet.Select( c => c.Length ).Order().ToList() );
		}

		Assert.IsFalse( RuleSetPresets.All().Single( r => r.Id == id ).ChooseShips, "the match offers it, not the preset" );
	}

	[TestMethod]
	public void TheTutorialAndFleetsWithoutAnAlternativeHaveNoChoice()
	{
		Assert.IsFalse( TutorialGuide.Setup( 1 ).Resolve().Rules.ChooseShips );
		var rules = RuleSetPresets.Classic();
		rules.Fleet.RemoveAll( e => e.Class.Length is 3 or 4 );
		rules.OfferChoice();
		Assert.IsFalse( rules.ChooseShips );
	}

	[TestMethod]
	public void EveryRuleSetRemembersItsOwnFleet()
	{
		var chosen = new[] { Ship( "carrier" ), Ship( "frigate" ) };
		var saved = SavedFleets.With( null, "salvo", chosen );
		saved = SavedFleets.With( saved, "fleet_orders", new[] { Ship( "cruiser" ) } );
		saved = SavedFleets.With( saved, "salvo", new[] { Ship( "submarine" ), Ship( "destroyer" ) } );
		Assert.AreEqual( "submarine,destroyer", SavedFleets.For( saved, "salvo" ) );
		Assert.AreEqual( "cruiser", SavedFleets.For( saved, "fleet_orders" ) );
		foreach ( var none in new[] { null, "", "carrier,cruiser", ";;=", saved } )
		{
			Assert.AreEqual( "", SavedFleets.For( none, "full_fleet" ) );
			Assert.AreEqual( "carrier,frigate", SavedFleets.For( SavedFleets.With( none, "full_fleet", chosen ), "full_fleet" ) );
		}

		saved = SavedFleets.With( "carrier,frigate", "classic", new[] { Ship( "cruiser" ) } ); // saved when only Fleet Orders had a choice
		Assert.AreEqual( "carrier,frigate", SavedFleets.For( saved, "fleet_orders" ) );
		Assert.AreEqual( "cruiser", SavedFleets.For( saved, "classic" ) );

		const string full = "carrier,battleship,battlecruiser,frigate,submarine,frigate,destroyer,destroyer,destroyer,destroyer";
		Assert.AreEqual( full, Ids( Session( full, rules: "full_fleet" ).Placement.Classes ) );
	}

	[TestMethod]
	public void ASavedFleetKeepsTheUsualPlacesOrFallsBack()
	{
		const string standard = "carrier,battleship,cruiser,submarine,destroyer";
		Assert.AreEqual( "carrier,battlecruiser,frigate,submarine,destroyer", Ids( Rules().FleetOf( "destroyer,submarine,frigate,battlecruiser,carrier".Split( ',' ) ) ) );
		foreach ( var bad in new[] { "", "carrier", "carrier,carrier,cruiser,submarine,destroyer", "carrier,battleship,frigate,frigate,destroyer", "raft,battleship,cruiser,submarine,destroyer" } )
		{
			Assert.AreEqual( standard, Ids( Rules().FleetOf( bad.Split( ',' ) ) ), bad );
		}

		Assert.AreEqual( standard, Ids( RuleSetPresets.FleetOrders().FleetOf( "carrier,battlecruiser,cruiser,submarine,destroyer".Split( ',' ) ) ), "no choice" );
	}

	private static ShipClassDef Ship( string id ) => RuleSetPresets.Classes.Single( c => c.Id.Value == id );

	[TestMethod]
	public void ChoosingKeepsThePlaceAndAlwaysALegalFleet()
	{
		var p = Session().Placement;
		Assert.AreEqual( 0, p.ChoicesFor( 0 ).Count, "only one ship of 5" );
		Assert.AreEqual( 0, p.ChoicesFor( 4 ).Count, "only one ship of 2" );
		Assert.AreEqual( "battleship,battlecruiser", Ids( p.ChoicesFor( 1 ) ) );
		Assert.AreEqual( "cruiser,submarine,frigate", Ids( p.ChoicesFor( 2 ) ) );
		Assert.IsFalse( p.Choose( 2, Ship( "submarine" ) ), "already in the fleet" );
		Assert.IsFalse( p.Choose( 2, Ship( "cruiser" ) ), "the ship that is there" );
		Assert.IsFalse( p.Choose( 1, Ship( "frigate" ) ), "wrong length" );

		var before = p[1]!;
		Assert.IsTrue( p.Choose( 1, Ship( "battlecruiser" ) ) );
		Assert.AreEqual( "battlecruiser", p[1]!.ClassId.Value );
		Assert.AreEqual( (before.Origin, before.Orientation), (p[1]!.Origin, p[1]!.Orientation) );

		var fleets = new HashSet<string>();
		for ( var i = 0; i < 12; i++ )
		{
			var slot = 1 + (i % 3);
			Assert.IsTrue( p.Choose( slot, p.ChoicesFor( slot ).First( c => p.CanChoose( slot, c ) ) ) );
			Assert.IsNotNull( p.ToFleet() );
			fleets.Add( string.Join( ',', p.Classes.Select( c => c.Id.Value ).Order() ) );
		}

		Assert.AreEqual( 6, fleets.Count, "every legal fleet can be reached" );
		Assert.AreEqual( 0, new FleetPlacement( MapPresets.OpenSea, RuleSetPresets.FleetOrders() ).ChoicesFor( 1 ).Count );
	}

	[TestMethod]
	public void AShipChosenInHandComesBackAsTheNewShip()
	{
		var p = Session().Placement;
		var cursor = new PlacementCursor( p );
		cursor.Pickup( 1 );
		Assert.IsTrue( p.Choose( 1, Ship( "battlecruiser" ) ) );
		Assert.AreEqual( "battlecruiser", cursor.Candidate!.ClassId.Value );
		cursor.Cancel();
		Assert.AreEqual( "battlecruiser", p[1]!.ClassId.Value );
	}

	[TestMethod]
	public void TheOrderBarShowsTheChosenShips()
	{
		var s = Session( "carrier,battlecruiser,frigate,submarine,destroyer" );
		Assert.IsTrue( s.RandomizePlacement() );
		Assert.IsTrue( s.Ready() );
		CollectionAssert.AreEqual( new[] { OrderKind.AirStrike, OrderKind.Bracket, OrderKind.Sonar, OrderKind.Torpedo, OrderKind.RapidFire }, s.Orders.Select( o => o.Kind ).ToArray() );
		Assert.AreEqual( (5, 5), (s.Orders[1].Cells, s.Orders[1].FullCells) );
		Assert.AreEqual( 9, s.Orders[2].FullCells, "the sonar shows its range" );
	}

	[TestMethod]
	public void TheEnemyListNamesAShipOnceItActsOrSinks()
	{
		var rules = Rules();
		var feed = new BattleFeed( 5 );
		string List() => string.Join( ' ', feed.KnownFleet( 1, rules ).Select( r => (r.Class?.Value ?? "?") + r.Length + (r.Sunk ? "x" : "") ) );
		Assert.AreEqual( "carrier5 ?4 ?3 ?3 destroyer2", List() );
		feed.AddOrder( new OrderGiven( 1, FleetOrder.Ping( new Coord( 0, 0 ) ), 3, 2, System.Array.Empty<Coord>() ) );
		feed.AddSonar( null );
		Assert.AreEqual( BattleFeed.Silent, feed.Entries[0].Count );
		Assert.AreEqual( "carrier5 ?4 frigate3 ?3 destroyer2", List() );
		feed.Add( new ShotResolved( 0, 1, new Coord( 1, 1 ), ShotResult.Sunk( new ShipClassId( "cruiser" ) ), 4 ) );
		Assert.AreEqual( "carrier5 ?4 cruiser3x frigate3 destroyer2", List() );
		Assert.AreEqual( "carrier battleship cruiser submarine destroyer", string.Join( ' ', new BattleFeed( 5 ).KnownFleet( 1, RuleSetPresets.FleetOrders() ).Select( r => r.Class!.Value.Value ) ) );
	}

	[TestMethod]
	public void WithoutOrdersThereIsNoOrderBarAndTheEnemyListStillHidesTheChoice()
	{
		var s = Session( "carrier,battlecruiser,frigate,submarine,destroyer", rules: "salvo" );
		Assert.IsTrue( s.Ready() );
		Assert.AreEqual( 0, s.Orders.Count );

		var rules = Session( rules: "full_fleet" ).Rules;
		var feed = new BattleFeed( rules.ShipCount );
		foreach ( var (ship, left) in new[] { ("frigate", 9), ("destroyer", 8), ("frigate", 7) } )
		{
			feed.Add( new ShotResolved( 0, 1, new Coord( left, 1 ), ShotResult.Sunk( new ShipClassId( ship ) ), left ) );
		}

		Assert.AreEqual( "carrier ? ? frigatex frigatex ? destroyerx destroyer destroyer destroyer", string.Join( ' ', feed.KnownFleet( 1, rules ).Select( r => (r.Class?.Value ?? "?") + (r.Sunk ? "x" : "") ) ) );
	}

	/// <summary>The rule sets without orders with chosen fleets on both sides: every match ends, and only the easy AI keeps the standard fleet.</summary>
	[TestMethod]
	[DataRow( "classic" )]
	[DataRow( "salvo" )]
	[DataRow( "full_fleet" )]
	public void AiMatchesWithoutOrdersRunCleanlyWithChosenShips( string id )
	{
		var fleets = new HashSet<string>();
		ulong seed = 1;
		foreach ( var map in MapPresets.AllIds.Where( m => Compatibility.IsPlayable( MapPresets.ById( m )!, RuleSetPresets.All().Single( r => r.Id == id ) ) ) )
		{
			foreach ( var difficulty in Enum.GetValues<AiDifficulty>() )
			{
				var s = Session( auto: difficulty, seed: seed++, map: map, rules: id );
				var own = Ids( s.Placement.Classes );
				Assert.IsTrue( difficulty != AiDifficulty.Easy || own == Ids( s.Rules.ExpandFleet() ) );
				fleets.Add( own );
				for ( var i = 0; i < 20000 && s.Phase != MatchPhase.Finished; i++ )
				{
					s.Tick( 0.1f, true );
				}

				Assert.AreEqual( MatchPhase.Finished, s.Phase, map );
				Assert.AreEqual( 0, s.RejectedCommands, $"{map}: {s.LastRejection}" );
				Assert.IsTrue( MatchReplayer.Replay( MatchRecord.FromJson( s.ToRecord().ToJson() ) ).Success );
			}
		}

		Assert.IsTrue( fleets.Count > 2, $"{fleets.Count} fleets" );
	}

	/// <summary>Whole matches through the session: chosen fleets on both sides, both new orders, nothing refused.</summary>
	[TestMethod]
	public void AiMatchesWithChosenShipsRunCleanly()
	{
		var given = new HashSet<OrderKind>();
		foreach ( var map in MapPresets.AllIds )
		{
			for ( ulong seed = 1; seed <= 6; seed++ )
			{
				var s = Session( auto: AiDifficulty.Hard, seed: seed, map: map );
				s.EventRaised += e =>
				{
					if ( e is OrderGiven o )
					{
						given.Add( o.Order.Kind );
					}
				};
				for ( var i = 0; i < 20000 && s.Phase != MatchPhase.Finished; i++ )
				{
					s.Tick( 0.1f, true );
				}

				Assert.AreEqual( MatchPhase.Finished, s.Phase, $"{map} {seed}" );
				Assert.AreEqual( 0, s.RejectedCommands, $"{map} {seed}: {s.LastRejection}" );
			}
		}

		Assert.AreEqual( FleetOrders.All.Length, given.Count );
	}
}
