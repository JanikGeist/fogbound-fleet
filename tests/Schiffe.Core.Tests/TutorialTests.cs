using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

/// <summary>The Fleet Orders tutorial: its script fits the rules, holds for every seed and player fleet, and lets go at the end.</summary>
[TestClass]
public class TutorialTests
{
	private static void WaitForInput( MatchSession s )
	{
		for ( var i = 0; i < 100 && !s.IsInputUnlocked && s.Phase == MatchPhase.Battle; i++ )
		{
			s.Tick( 0.5f, true );
		}

		s.Tick( 0f, true );
	}

	[TestMethod]
	public void EnemySideIsLegal()
	{
		var setup = TutorialGuide.Setup( 1 ).Resolve();
		var placement = new FleetPlacement( setup.Grid, setup.Rules );
		foreach ( var ship in TutorialGuide.EnemyShips )
		{
			var slot = Enumerable.Range( 0, placement.Count ).First( i => placement.Classes[i].Id == ship.ClassId );
			Assert.AreEqual( placement.Classes[slot].Length, ship.Length );
			Assert.IsTrue( placement.TryPlace( slot, ship.Origin, ship.Orientation ).IsValid, ship.ToString() );
		}

		Assert.IsNotNull( placement.ToFleet() );
		Assert.IsTrue( Emplacements.IsValid( setup.Grid, TutorialGuide.EnemyEmplacements ) );
	}

	[TestMethod]
	public void TheLessonsPlayOutTheSameForEverySeed()
	{
		for ( ulong seed = 1; seed <= 200; seed++ )
		{
			var s = new MatchSession( TutorialGuide.Setup( seed ).Resolve() );
			var guide = s.Tutorial!;
			var events = new List<MatchEvent>();
			s.EventRaised += events.Add;
			Assert.IsTrue( s.Ready() );
			WaitForInput( s );
			Assert.IsFalse( s.RequestFire( new Coord( 8, 7 ) ), "first the screen is explained" );
			guide.Next();
			guide.Next();
			for ( var step = TutorialStep.FirstShot; step < TutorialStep.Finished; step++ )
			{
				WaitForInput( s );
				Assert.AreEqual( step, guide.Step );
				if ( guide.OnlyExplains )
				{
					guide.Next();
					continue;
				}

				var mark = guide.Marks[0];
				if ( guide.Order is { } kind )
				{
					Assert.IsTrue( s.Orders.Single( o => o.Kind == kind ).IsUsable, $"{kind} is ready in its lesson" );
					Assert.IsFalse( s.RequestFire( mark ), "the lesson asks for an order" );
					Assert.IsFalse( s.RequestOrder( FleetOrder.Aimed( kind, new Coord( 10, 0 ), 1 ) ), "another cell" );
					if ( kind == OrderKind.AirStrike )
					{
						Assert.IsFalse( s.RequestOrder( FleetOrder.Aimed( kind, mark, 0 ) ), "another edge" );
					}

					Assert.IsTrue( s.RequestOrder( FleetOrder.Aimed( kind, mark, kind == OrderKind.AirStrike ? 1 : 0 ) ) );
				}
				else
				{
					Assert.IsFalse( s.RequestFire( new Coord( 10, 0 ) ), "another cell" );
					Assert.IsTrue( s.RequestFire( mark ), $"{step} {mark}" );
				}

				Assert.AreEqual( step, guide.Step, "the next lesson waits until the player may act again" );
				Assert.AreEqual( 0, guide.Marks.Count );
			}

			WaitForInput( s );
			Assert.IsFalse( guide.IsRunning );
			Assert.AreEqual( 0, s.RejectedCommands );

			// What the texts say.
			var mine = events.OfType<ShotResolved>().Where( e => e.Attacker == MatchSession.HumanSeat ).ToList();
			Assert.IsTrue( events.OfType<ShotResolved>().Where( e => e.Attacker == MatchSession.AiSeat ).All( e => e.Result.Outcome == ShotOutcome.Miss ), "the enemy misses" );
			Assert.AreEqual( 3, events.OfType<ScanResolved>().Single().Area.Count );
			var broadside = events.OfType<OrderGiven>().Single( e => e.Attacker == MatchSession.AiSeat );
			Assert.AreEqual( OrderKind.Broadside, broadside.Order.Kind );
			Assert.IsTrue( Quarters.Contains( broadside.Quarter!.Value, new Coord( 2, 10 ), s.Grid ) );
			Assert.AreEqual( EmplacementKind.AntiAir, events.OfType<EmplacementsActed>().Single( e => e.Defender == MatchSession.AiSeat ).Acting.Single().Kind );
			Assert.AreEqual( ShotOutcome.Destroyed, mine[^1].Result.Outcome );
			Assert.AreEqual( 7, mine.Count( e => e.Result.Outcome == ShotOutcome.Hit ), "four single shots and three bombs" );
		}
	}

	[TestMethod]
	public void TheCardsTurnBothWays()
	{
		var s = new MatchSession( TutorialGuide.Setup( 3 ).Resolve() );
		var guide = s.Tutorial!;
		guide.Back();
		Assert.AreEqual( TutorialStep.Welcome, guide.Shown );
		for ( var i = 0; i < 20; i++ )
		{
			guide.Next();
		}

		Assert.AreEqual( TutorialStep.Ready, guide.Step, "the battle begins with Ready only" );
		guide.Back();
		Assert.AreEqual( TutorialStep.Reload, guide.Shown );
		Assert.AreEqual( TutorialStep.Ready, guide.Step );
		Assert.IsTrue( s.Ready() );
		Assert.AreEqual( TutorialStep.Fleets, guide.Shown );
		WaitForInput( s );
		for ( var i = 0; i < 20; i++ )
		{
			guide.Next();
		}

		Assert.AreEqual( TutorialStep.FirstShot, guide.Step, "a lesson waits for its move" );
		guide.Back();
		guide.Back();
		Assert.AreEqual( TutorialStep.Fleets, guide.Shown );
		Assert.IsTrue( s.RequestFire( guide.Marks[0] ), "the marked cell stays while reading" );
		Assert.AreEqual( TutorialStep.FirstShot, guide.Shown );
		WaitForInput( s );
		Assert.AreEqual( TutorialStep.Spotter, guide.Shown );
	}

	[TestMethod]
	public void AfterTheLessonsItIsANormalMatch()
	{
		var s = new MatchSession( TutorialGuide.Setup( 5 ).Resolve() );
		var guide = s.Tutorial!;
		Assert.IsTrue( s.Ready() );
		for ( var i = 0; i < 20000 && s.Phase != MatchPhase.Finished; i++ )
		{
			s.Tick( 0.5f, true );
			if ( !s.IsInputUnlocked )
			{
				continue;
			}

			guide.Next(); // past the cards that only explain
			var board = s.BoardOf( MatchSession.HumanSeat );
			if ( guide.OnlyExplains )
			{
				continue;
			}

			if ( guide is { IsRunning: true, Order: { } kind } )
			{
				Assert.IsTrue( s.RequestOrder( FleetOrder.Aimed( kind, guide.Marks[0], kind == OrderKind.AirStrike ? 1 : 0 ) ) );
			}
			else
			{
				Assert.IsTrue( s.RequestFire( guide.IsRunning ? guide.Marks[0] : s.Grid.AllCells.First( board.CanShell ) ) );
			}
		}

		Assert.AreEqual( MatchPhase.Finished, s.Phase );
		Assert.AreEqual( 0, s.RejectedCommands );
		Assert.IsNull( new MatchSession( new Schiffe.Game.MatchSetup().Resolve() ).Tutorial );
	}
}
