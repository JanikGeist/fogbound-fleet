using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Game;
using MatchSetup = Schiffe.Game.MatchSetup;

namespace Schiffe.Core.Tests;

/// <summary>Fleet Orders through the game's session: the player's input, the order bar and the log.</summary>
[TestClass]
public class FleetOrdersSessionTests
{
	private static MatchSession Session( ulong seed, string map = "open_sea", AiDifficulty? auto = null, string rules = "fleet_orders" )
		=> new( new MatchSetup { RuleSetId = rules, MapId = map, Seed = seed, Difficulty = AiDifficulty.Hard, AutoPlayHuman = auto }.Resolve() );

	/// <summary>Plays normal shots until the player may give orders.</summary>
	private static MatchSession Unlocked( ulong seed )
	{
		var s = Session( seed );
		Assert.IsTrue( s.Ready() );
		for ( var i = 0; i < 4000; i++ )
		{
			s.Tick( 0.1f, true );
			if ( !s.IsInputUnlocked )
			{
				continue;
			}

			if ( s.Match.OrdersUnlocked )
			{
				return s;
			}

			var board = s.BoardOf( 0 );
			Assert.IsTrue( s.RequestFire( s.Grid.AllCells.First( board.CanTarget ) ) );
		}

		throw new AssertFailedException( "no hit" );
	}

	[TestMethod]
	[DataRow( "open_sea" )]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	public void AiAgainstAi_UsesOrdersWithoutRejectedCommands( string map )
	{
		for ( ulong seed = 1; seed <= 5; seed++ )
		{
			var s = Session( seed, map, AiDifficulty.Hard );
			var orders = 0;
			s.EventRaised += e => orders += e is OrderGiven ? 1 : 0;
			for ( var i = 0; i < 20000 && s.Phase != MatchPhase.Finished; i++ )
			{
				s.Tick( 0.1f, true );
			}

			Assert.AreEqual( MatchPhase.Finished, s.Phase );
			Assert.AreEqual( 0, s.RejectedCommands );
			Assert.IsTrue( orders >= 4, $"{orders} orders" );
		}
	}

	[TestMethod]
	public void OrderSlots_FollowTheMatch()
	{
		Assert.AreEqual( 0, Session( 1, rules: "classic" ).Orders.Count );
		var s = Session( 1 );
		Assert.IsTrue( s.Ready() );
		Assert.IsTrue( s.Orders.All( o => o.State == OrderState.Locked ) );
		CollectionAssert.AreEqual( FleetOrders.Of( RuleSetPresets.FleetOrders() ), s.Orders.Select( o => o.Kind ).ToArray() );
		Assert.IsFalse( s.RequestOrder( FleetOrder.Aimed( OrderKind.Broadside, new Coord( 4, 4 ) ) ) );

		s = Unlocked( 1 );
		var torpedo = s.Orders[3];
		Assert.IsTrue( torpedo.IsUsable );
		Assert.AreEqual( 10, torpedo.FullCells );
		var turn = s.Turns;
		Assert.IsTrue( s.RequestOrder( FleetOrder.Aimed( OrderKind.Torpedo, new Coord( 0, 9 ) ) ) );
		Assert.IsTrue( s.Orders.All( o => o is { State: OrderState.Cooldown, IsUsable: false, Hurried: false } ) );
		CollectionAssert.AreEqual( new[] { 2, 2, 2, 8, 2 }, s.Orders.Select( o => o.Wait ).ToArray() );
		Assert.AreEqual( turn + 1, s.Turns, "an order replaces the shot" );
	}

	[TestMethod]
	public void ASpotterPlaneIsFollowedByTheShot()
	{
		var s = Unlocked( 2 );
		var turn = s.Turns;
		Assert.IsTrue( s.RequestOrder( FleetOrder.Aimed( OrderKind.SpotterPlane, new Coord( 8, 8 ) ) ) );
		Assert.AreEqual( turn, s.Turns );
		Assert.IsFalse( s.IsInputUnlocked, "the scan is shown first" );
		s.Tick( 0.1f, false );
		Assert.IsFalse( s.IsInputUnlocked );
		s.Tick( 0.1f, true );
		Assert.IsTrue( s.IsInputUnlocked );
		Assert.IsFalse( s.RequestOrder( FleetOrder.Aimed( OrderKind.Broadside, new Coord( 4, 4 ) ) ), "one order per turn" );
		var board = s.BoardOf( 0 );
		Assert.AreEqual( 1, board.SpottedAreas.Count );
		Assert.IsTrue( s.RequestFire( s.Grid.AllCells.First( board.CanTarget ) ) );
		Assert.AreEqual( turn + 1, s.Turns );
	}

	[TestMethod]
	public void TheLogGivesAnOrderOneLineAndASinkingItsOwn()
	{
		var destroyer = new ShipClassId( "destroyer" );
		var carrier = new ShipClassId( "carrier" );
		var feed = new BattleFeed( 5 );
		feed.AddOrder( new OrderGiven( 1, FleetOrder.Aimed( OrderKind.AirStrike, new Coord( 0, 2 ) ), 5, 1, Array.Empty<Coord>() ) );
		feed.Add( new ShotResolved( 1, 0, new Coord( 0, 2 ), ShotResult.Miss, 5 ) );
		feed.Add( new ShotResolved( 1, 0, new Coord( 1, 2 ), ShotResult.Hit, 5 ) );
		feed.Add( new ShotResolved( 1, 0, new Coord( 2, 2 ), ShotResult.Sunk( destroyer ), 4 ) );
		feed.EndOrder();
		Assert.AreEqual( 2, feed.Entries.Count );
		Assert.AreEqual( 2, feed.Entries[0].Count );
		Assert.AreEqual( OrderKind.AirStrike, feed.Entries[0].Order );
		Assert.AreEqual( destroyer, feed.Entries[1].SunkClass );
		Assert.AreEqual( 1, feed.QuarterOf( 1, carrier ) );
		Assert.IsNull( feed.QuarterOf( 0, carrier ) );
		Assert.IsTrue( feed.IsHit( 0, new Coord( 1, 2 ) ) );
		Assert.IsFalse( feed.IsHit( 0, new Coord( 0, 2 ) ) );

		feed.Add( new ShotResolved( 0, 1, new Coord( 5, 5 ), ShotResult.Sunk( carrier ), 4 ) );
		Assert.IsNull( feed.QuarterOf( 1, carrier ), "a sunk ship needs no note" );
		feed.AddOrder( new OrderGiven( 0, FleetOrder.Aimed( OrderKind.SpotterPlane, new Coord( 5, 5 ) ), 3, 0, Array.Empty<Coord>() ) );
		Assert.AreEqual( -1, feed.Entries[^1].Count );
		feed.AddScan( 3 );
		Assert.AreEqual( 3, feed.Entries[^1].Count );
		feed.Add( new ShotResolved( 0, 1, new Coord( 6, 6 ), ShotResult.Miss, 4 ) );
		Assert.IsNull( feed.Entries[^1].Order );
	}
}
