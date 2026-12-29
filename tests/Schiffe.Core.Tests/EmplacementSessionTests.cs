using Schiffe.Core.Ai;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Game;
using MatchSetup = Schiffe.Game.MatchSetup;

namespace Schiffe.Core.Tests;

/// <summary>Emplacements through the game's session: placing them, playing against the AI, and the log.</summary>
[TestClass]
public class EmplacementSessionTests
{
	private static MatchSession Session( ulong seed, string map, AiDifficulty? auto = null, string rules = "fleet_orders" )
		=> new( new MatchSetup { RuleSetId = rules, MapId = map, Seed = seed, Difficulty = AiDifficulty.Hard, AutoPlayHuman = auto }.Resolve() );

	[TestMethod]
	[DataRow( "archipelago", "fleet_orders", true )]
	[DataRow( "atoll", "fleet_orders", true )]
	[DataRow( "strait", "fleet_orders", true )]
	[DataRow( "drift_ice", "fleet_orders", true )]
	[DataRow( "three_brothers", "fleet_orders", true )]
	[DataRow( "open_sea", "fleet_orders", false )]
	[DataRow( "archipelago", "classic", false )]
	public void OnlyFleetOrdersOnIslandsHasEmplacements( string map, string rules, bool active )
	{
		var s = Session( 1, map, rules: rules );
		Assert.AreEqual( active, s.Emplacements.IsActive );
		Assert.AreEqual( active ? Emplacements.PerSide : 0, s.Emplacements.Placed.Count );
		Assert.AreEqual( 0, s.FinalEnemyEmplacements.Count, "hidden until the end" );
		Assert.IsTrue( s.Ready() );
	}

	[TestMethod]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	public void AiAgainstAi_EmplacementsActWithoutRejectedCommands( string map )
	{
		int acted = 0, down = 0, destroyed = 0;
		for ( ulong seed = 1; seed <= 40; seed++ )
		{
			var s = Session( seed, map, AiDifficulty.Hard );
			s.EventRaised += e =>
			{
				acted += e is EmplacementsActed ? 1 : 0;
				down += e is EmplacementsActed { CellsLeft.Length: 0 } ? 1 : 0;
				destroyed += e is ShotResolved { Result.Outcome: ShotOutcome.Destroyed } ? 1 : 0;
			};
			for ( var i = 0; i < 20000 && s.Phase != MatchPhase.Finished; i++ )
			{
				s.Tick( 0.1f, true );
			}

			Assert.AreEqual( MatchPhase.Finished, s.Phase );
			Assert.AreEqual( 0, s.RejectedCommands, $"{map} {seed}: {s.LastRejection}" );
			Assert.AreEqual( Emplacements.PerSide, s.FinalEnemyEmplacements.Count );
		}

		Assert.IsTrue( acted > 0 && down > 0 && destroyed > 0, $"acted {acted}, shot down {down}, destroyed {destroyed}" );
	}

	[TestMethod]
	public void ThePlayersCoastalBatteryFiresWithoutThem()
	{
		var fired = 0;
		for ( ulong seed = 1; seed <= 40; seed++ )
		{
			var s = Session( seed, "archipelago" );
			var turns = new List<TurnStarted>();
			var shots = 0;
			s.EventRaised += e =>
			{
				if ( e is TurnStarted t )
				{
					turns.Add( t );
				}

				shots += e is ShotResolved { Attacker: 0 } ? 1 : 0;
			};
			Assert.IsTrue( s.Ready() );
			for ( var i = 0; i < 20000 && s.Phase == MatchPhase.Battle; i++ )
			{
				if ( s.Match.CounterTargets is { } targets && s.CurrentSeat == 0 )
				{
					Assert.IsFalse( s.IsInputUnlocked, "not a turn to play" );
					var before = shots;
					s.Tick( 0.1f, false );
					Assert.AreEqual( before, shots, "it waits until the broadside has been shown" );
					s.Tick( 0.1f, true );
					Assert.IsTrue( s.Phase == MatchPhase.Finished || (shots == before + targets.Count && turns[^1] is { Seat: 0, Cause: TurnCause.ExtraShot }) );
					fired++;
				}
				else if ( s.IsInputUnlocked )
				{
					Assert.IsTrue( s.RequestFire( s.Grid.WaterCells.First( s.BoardOf( 0 ).CanTarget ) ) );
				}
				else
				{
					s.Tick( 0.1f, true );
				}
			}

			Assert.AreEqual( 0, s.RejectedCommands );
		}

		Assert.IsTrue( fired > 0 );
	}

	[TestMethod]
	public void PlacementKeepsALegalSet()
	{
		var s = Session( 3, "archipelago" );
		var built = s.Emplacements;
		var islands = Emplacements.Islands( s.Grid );
		var cells = s.Grid.LandCells.GroupBy( c => islands[s.Grid.IndexOf( c )] ).Select( g => g.First() ).ToList();
		var water = s.Grid.AllCells.First( s.Grid.IsWater );
		s.Emplacements.Clear();
		Assert.IsFalse( built.IsComplete );
		Assert.IsFalse( s.Ready(), "two are needed" );

		Assert.AreEqual( EmplacementCheck.NotLand, built.TryPlace( EmplacementKind.AntiAir, water ) );
		Assert.AreEqual( EmplacementCheck.Ok, built.TryPlace( EmplacementKind.AntiAir, cells[0] ) );
		Assert.IsFalse( built.IsComplete );
		var ship = s.OwnShips[0].Origin;
		var sea = s.Grid.AllCells.First( c => s.Grid.IsWater( c ) && !s.OwnShips.Any( p => p.Covers( c ) ) );
		Assert.AreEqual( EmplacementCheck.NotWater, built.TryPlace( EmplacementKind.Mine, cells[2] ) );
		Assert.AreEqual( EmplacementCheck.OnShip, built.TryPlace( EmplacementKind.Mine, ship ) );
		Assert.AreEqual( EmplacementCheck.Ok, built.TryPlace( EmplacementKind.Mine, sea ) );
		Assert.IsTrue( built.IsComplete );
		{
			Assert.AreEqual( EmplacementCheck.TooMany, built.TryPlace( EmplacementKind.TorpedoNet, cells[2] ) );
			Assert.AreEqual( EmplacementCheck.Ok, built.TryPlace( EmplacementKind.AntiAir, cells[1] ), "moving is no other one" );
			Assert.IsNull( built.At( cells[0] ) );
			Assert.AreEqual( EmplacementCheck.Ok, built.TryPlace( EmplacementKind.AntiAir, cells[0] ) );
		}

		Assert.AreEqual( EmplacementCheck.Ok, built.TryPlace( EmplacementKind.TorpedoNet, cells[0] ), "replaces what stands there" );
		Assert.IsNull( built.CellOf( EmplacementKind.AntiAir ) );
		Assert.AreEqual( cells[0], built.CellOf( EmplacementKind.TorpedoNet ) );
		Assert.IsTrue( built.Remove( EmplacementKind.TorpedoNet ) );
		Assert.IsFalse( built.Remove( EmplacementKind.TorpedoNet ) );
		Assert.IsFalse( s.Ready() );
		Assert.AreEqual( EmplacementCheck.Ok, built.TryPlace( EmplacementKind.TorpedoNet, cells[0] ) );
		Assert.IsTrue( s.Ready() );
		Assert.IsFalse( s.RandomizePlacement(), "locked" );
	}

	[TestMethod]
	public void AShipPutOnTheMineTakesItAway()
	{
		var s = Session( 3, "archipelago" );
		var ship = s.OwnShips[0];
		s.Placement.Clear();
		foreach ( var kind in Emplacements.Choices )
		{
			s.Emplacements.Remove( kind );
		}

		Assert.AreEqual( EmplacementCheck.Ok, s.Emplacements.TryPlace( EmplacementKind.Mine, ship.Origin ) );
		Assert.AreEqual( EmplacementCheck.Ok, s.Emplacements.TryPlace( EmplacementKind.AntiAir, s.Grid.LandCells.First() ) );
		Assert.IsTrue( s.Placement.TryPlace( 0, ship.Origin, ship.Orientation ).IsValid );
		Assert.IsNull( s.Emplacements.CellOf( EmplacementKind.Mine ) );
		Assert.IsNotNull( s.Emplacements.CellOf( EmplacementKind.AntiAir ) );
	}

	[TestMethod]
	public void ThePlayerCanShellLandOnce()
	{
		var s = Session( 1, "archipelago" );
		Assert.IsTrue( s.Ready() );
		var land = s.Grid.LandCells.First();
		for ( var i = 0; i < 200 && !s.IsInputUnlocked; i++ )
		{
			s.Tick( 0.1f, true );
		}

		Assert.IsTrue( s.RequestFire( land ) );
		Assert.IsFalse( s.BoardOf( 0 ).CanShell( land ) );
		Assert.AreEqual( 0, s.RejectedCommands );
	}

	[TestMethod]
	public void TheLogTellsWhatActedAndThatAScoutIsLost()
	{
		var feed = new BattleFeed( 5 );
		var at = new Coord( 4, 4 );
		feed.AddOrder( new OrderGiven( 0, FleetOrder.Aimed( OrderKind.SpotterPlane, at ), 3, 0, Array.Empty<Coord>() ) );
		feed.AddActed( new EmplacementsActed( 1, new[] { new Emplacement( EmplacementKind.AntiAir, at ) }, Array.Empty<Coord>() ) );
		feed.EndOrder();
		Assert.AreEqual( BattleFeed.ShotDown, feed.Entries[0].Count );
		Assert.AreEqual( EmplacementKind.AntiAir, feed.Entries[1].Emplacement );
		Assert.AreEqual( 1, feed.Entries[1].Attacker );

		feed.AddOrder( new OrderGiven( 0, FleetOrder.Aimed( OrderKind.Broadside, at ), 4, 0, Array.Empty<Coord>() ) );
		feed.Add( new ShotResolved( 0, 1, at, ShotResult.Destroyed( EmplacementKind.AntiAir ), 5 ) );
		feed.EndOrder();
		Assert.AreEqual( 0, feed.Entries[2].Count, "no ship hit" );
		Assert.AreEqual( ShotOutcome.Destroyed, feed.Entries[3].Outcome );
		Assert.AreEqual( EmplacementKind.AntiAir, feed.Entries[3].Emplacement );
		Assert.IsFalse( feed.IsHit( 1, at ) );
	}
}
