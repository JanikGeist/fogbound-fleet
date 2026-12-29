using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Orders;
using Schiffe.Core.Progress;
using Schiffe.Core.Rules;
using Schiffe.Game;
using MatchSetup = Schiffe.Game.MatchSetup;

namespace Schiffe.Core.Tests;

/// <summary>The author's test tools (ADR-0057), against the AI and online.</summary>
[TestClass]
public class AdminToolsTests
{
	private const int Me = MatchSession.HumanSeat;
	private const int Ai = MatchSession.AiSeat;

	private static MatchSession Battle( string rules = "fleet_orders", ulong seed = 3 )
	{
		var s = new MatchSession( new MatchSetup { RuleSetId = rules, MapId = "open_sea", Seed = seed }.Resolve() );
		Assert.IsTrue( s.Ready() );
		s.AiBehaviour = AiBehaviour.Passes;
		RunToMyTurn( s );
		return s;
	}

	private static void RunToMyTurn( MatchSession s )
	{
		for ( var i = 0; i < 200 && !s.IsInputUnlocked; i++ )
		{
			s.Tick( 0.1f, true );
		}

		Assert.IsTrue( s.IsInputUnlocked );
	}

	private static Coord Water( MatchSession s ) => s.Grid.WaterCells.First( c => s.LookAtEnemy().Ships.All( p => !p.Covers( c ) ) && s.BoardOf( Me ).CanTarget( c ) && s.LookAtEnemy().Emplacements.All( e => e.Cell != c ) );

	private static void AssertReplays( MatchRecord record )
	{
		Assert.IsTrue( MatchReplayer.Replay( record ).Success );
		Assert.IsTrue( MatchReplayer.Replay( MatchRecord.FromJson( record.ToJson() ) ).Success, "also from JSON" );
	}

	[TestMethod]
	public void AHitShipIsWholeAgainAndTheTurnStays()
	{
		var s = Battle();
		var ship = s.OwnShips[0];
		var turn = s.Turns;
		foreach ( var c in ship.Cells )
		{
			Assert.IsTrue( s.UseTool( AdminAction.Shell, Me, c ) );
		}

		Assert.IsTrue( s.IsOwnShipSunk( 0 ) );
		Assert.AreEqual( 1, s.RevealedTo( Ai ).Count );
		Assert.AreEqual( OrderState.Lost, s.Orders.First( o => FleetOrders.ClassOf( o.Kind ) == ship.ClassId ).State );

		Assert.IsTrue( s.UseTool( AdminAction.Repair, Me, ship.Origin ) );
		Assert.IsFalse( s.IsOwnShipSunk( 0 ) );
		Assert.AreEqual( 0, s.RevealedTo( Ai ).Count );
		Assert.AreEqual( s.Rules.ShipCount, s.Match.ShipsAfloat( Me ) );
		Assert.IsTrue( ship.Cells.All( s.BoardOf( Ai ).CanTarget ) );
		Assert.IsFalse( s.UseTool( AdminAction.Repair, Me, ship.Origin ), "nothing left to repair" );
		Assert.AreEqual( turn, s.Turns );

		RunToMyTurn( s );
		Assert.IsTrue( s.RequestFire( Water( s ) ), "the player still has the shot" );
		Assert.AreEqual( 0, s.RejectedCommands );
		AssertReplays( s.ToRecord() );
	}

	[TestMethod]
	public void OrdersAreReadyWithoutAHitAndAgainAfterOne()
	{
		var s = Battle();
		Assert.IsTrue( s.Orders.All( o => o.State == OrderState.Locked ) );
		Assert.IsTrue( s.UseTool( AdminAction.ReadyOrders, Me ) );
		Assert.IsTrue( s.Orders.All( o => o.State == OrderState.Ready ) );

		RunToMyTurn( s );
		Assert.IsTrue( s.RequestOrder( FleetOrder.Aimed( OrderKind.Broadside, new Coord( 4, 4 ), 0 ) ) );
		RunToMyTurn( s );
		Assert.IsTrue( s.Orders.Any( o => o.State == OrderState.Cooldown ) );
		Assert.IsTrue( s.UseTool( AdminAction.ReadyOrders, Me ) );
		Assert.IsFalse( s.Orders.Any( o => o.State == OrderState.Cooldown ) );
		AssertReplays( s.ToRecord() );
	}

	[TestMethod]
	public void ResettingASideForgetsEverythingAboutIt()
	{
		var s = Battle();
		Assert.IsTrue( s.UseTool( AdminAction.Shell, Ai, s.LookAtEnemy().Ships[0].Origin ) );
		Assert.IsTrue( s.UseTool( AdminAction.Shell, Ai, Water( s ) ) );
		Assert.AreEqual( 2, s.BoardOf( Me ).ShotsFired );
		Assert.IsTrue( s.UseTool( AdminAction.ResetSide, Ai ) );
		Assert.AreEqual( 0, s.BoardOf( Me ).ShotsFired );
		Assert.IsTrue( s.UseTool( AdminAction.Shell, Ai, s.LookAtEnemy().Ships[0].Origin ), "the same cell again" );
		AssertReplays( s.ToRecord() );
	}

	[TestMethod]
	public void SinkingTheLastShipEndsTheMatch()
	{
		var s = Battle( "classic" );
		foreach ( var c in s.LookAtEnemy().Ships.SelectMany( p => p.Cells ).ToArray() )
		{
			Assert.IsTrue( s.UseTool( AdminAction.Shell, Ai, c ) );
		}

		Assert.AreEqual( MatchPhase.Finished, s.Phase );
		Assert.AreEqual( Me, s.Winner );
		Assert.IsTrue( s.ToolsUsed );
		Assert.IsFalse( s.CanUseTools );
		Assert.IsNotNull( MatchStats.From( s.ToRecord() ) );
	}

	[TestMethod]
	public void AnUnhitEnemyShipCanBeMovedToFreeWater()
	{
		var s = Battle();
		var before = s.LookAtEnemy().Ships[0];
		var other = s.LookAtEnemy().Ships[1];
		Assert.IsFalse( s.CanMoveEnemyShip( 0, other.Origin, other.Orientation ) );
		Assert.IsFalse( s.MoveEnemyShip( 0, other.Origin, other.Orientation ), "on another ship" );
		var moved = false;
		foreach ( var c in s.Grid.WaterCells )
		{
			if ( c != before.Origin && s.MoveEnemyShip( 0, c, before.Orientation ) )
			{
				moved = true;
				break;
			}
		}

		Assert.IsTrue( moved );
		var after = s.LookAtEnemy().Ships[0];
		Assert.AreNotEqual( before, after );
		Assert.IsTrue( s.UseTool( AdminAction.Shell, Ai, after.Origin ) );
		Assert.AreEqual( CellState.Hit, s.BoardOf( Me ).StateAt( after.Origin ) );
		Assert.IsFalse( s.MoveEnemyShip( 0, before.Origin, before.Orientation ), "hit ships stay" );
		AssertReplays( s.ToRecord() );
	}

	[TestMethod]
	[DataRow( "classic" )]
	[DataRow( "salvo" )]
	public void AHarmlessAiShootsButNeverHits( string rules )
	{
		var s = Battle( rules );
		s.AiBehaviour = AiBehaviour.Misses;
		for ( var i = 0; i < 6; i++ )
		{
			RunToMyTurn( s );
			Assert.IsTrue( s.UseTool( AdminAction.PassTurn, Me ) );
		}

		RunToMyTurn( s );
		var board = s.BoardOf( Ai );
		Assert.IsTrue( board.Count( CellState.Miss ) >= 6 );
		Assert.AreEqual( board.ShotsFired, board.Count( CellState.Miss ) );
		Assert.AreEqual( 0, s.RejectedCommands );
	}

	[TestMethod]
	public void AMatchWithoutToolsCountsAndTheTutorialHasNone()
	{
		var s = new MatchSession( new MatchSetup { Seed = 2 }.Resolve() );
		Assert.IsFalse( s.CanUseTools, "not while placing" );
		Assert.IsTrue( s.Ready() );
		Assert.IsFalse( s.ToolsUsed );
		s.AiBehaviour = AiBehaviour.Misses;
		Assert.IsTrue( s.ToolsUsed );
	}

	[TestMethod]
	public void TheFeedFollowsATool()
	{
		var s = Battle( "classic" );
		var feed = new BattleFeed( s.Rules.ShipCount );
		s.EventRaised += e =>
		{
			if ( e is AdminActed a )
			{
				feed.Correct( a.Command, s.BoardOf( 1 - a.Command.Seat ) );
			}
		};
		var ship = s.LookAtEnemy().Ships[0];
		foreach ( var c in ship.Cells )
		{
			s.UseTool( AdminAction.Shell, Ai, c );
		}

		Assert.AreEqual( feed.Total - 1, feed.Afloat( Ai ) );
		Assert.AreEqual( 1, feed.SunkClasses( Ai ).Count );
		Assert.IsTrue( feed.IsHit( Ai, ship.Origin ) );
		s.UseTool( AdminAction.Repair, Ai, ship.Origin );
		Assert.AreEqual( feed.Total, feed.Afloat( Ai ) );
		Assert.AreEqual( 0, feed.SunkClasses( Ai ).Count );
		Assert.IsFalse( feed.IsHit( Ai, ship.Origin ) );
	}

	// ------------------------------------------------------------------ online

	/// <summary>A running online battle in which it is <paramref name="admin"/>'s turn, and only that seat may use tools.</summary>
	private static Link Online( int admin )
	{
		var link = new Link( RuleSetPresets.FleetOrders(), "open_sea" );
		link[1 - admin].PeerMayUseTools = () => true;
		link.Begin();
		link.PlaceBoth();
		PassTo( link, admin );
		return link;
	}

	private static void PassTo( Link link, int seat )
	{
		if ( link.Host.Match!.CurrentSeat != seat )
		{
			Miss( link );
		}

		Assert.AreEqual( seat, link.Host.Match!.CurrentSeat );
		Assert.AreEqual( seat, link.Guest.Match!.CurrentSeat );
	}

	private static void Miss( Link link )
	{
		var seat = link.Host.Match!.CurrentSeat;
		var enemy = link[1 - seat];
		var cell = link.Grid.WaterCells.First( c => link[seat].Match!.TargetBoardOf( seat ).CanTarget( c ) && enemy.LocalFleet!.ShipIndexAt( c ) < 0 && enemy.LocalEmplacements.All( e => e.Cell != c ) );
		Assert.IsTrue( link[seat].TryFire( new[] { cell } ).IsAccepted );
		link.Pump();
	}

	private static void AssertInStep( Link link )
	{
		Assert.IsNull( link.Host.Result );
		Assert.IsNull( link.Guest.Result );
		Assert.AreEqual( link.Host.Match!.ToRecord().ToJson(), link.Guest.Match!.ToRecord().ToJson() );
	}

	[TestMethod]
	[DataRow( 0 )]
	[DataRow( 1 )]
	public void OnlineBothSidesFollowTheAuthorsTools( int admin )
	{
		var link = Online( admin );
		var ship = link[admin].LocalFleet![0];
		foreach ( var c in ship.Cells )
		{
			Assert.IsTrue( link[admin].TryTool( AdminAction.Shell, admin, c ) );
			link.Pump();
		}

		Assert.AreEqual( link.Rules.ShipCount - 1, link[1 - admin].Match!.ShipsAfloat( admin ) );
		Assert.IsTrue( link[admin].TryTool( AdminAction.Repair, admin, ship.Origin ) );
		link.Pump();
		Assert.AreEqual( link.Rules.ShipCount, link[1 - admin].Match!.ShipsAfloat( admin ) );
		Assert.IsTrue( link[admin].TryTool( AdminAction.ReadyOrders, admin ) );
		link.Pump();
		Assert.AreNotEqual( 0, link[admin].AvailableOrders.Count );
		Assert.IsTrue( link[admin].TryTool( AdminAction.ResetSide, 1 - admin ) );
		link.Pump();
		Assert.IsFalse( link[admin].TryTool( AdminAction.Shell, 1 - admin, new Coord( 0, 0 ) ), "not before the opponent has shown the fleet" );
		AssertInStep( link );

		Assert.IsTrue( link[admin].TryTool( AdminAction.PassTurn, admin ) );
		link.Pump();
		Assert.AreEqual( 1 - admin, link.Host.Match!.CurrentSeat );
		AssertInStep( link );
	}

	[TestMethod]
	[DataRow( 0 )]
	[DataRow( 1 )]
	public void OnlineAMatchWithToolsPlaysOnAndEndsUnverified( int admin )
	{
		var link = Online( admin );
		// The same enemy ship is sunk, floats again and is sunk (and revealed) once more.
		for ( var round = 0; round < 2; round++ )
		{
			foreach ( var c in link[1 - admin].LocalFleet![0].Cells )
			{
				Assert.IsTrue( link[admin].TryFire( new[] { c } ).IsAccepted );
				link.Pump();
				PassTo( link, admin );
			}

			Assert.AreEqual( link.Rules.ShipCount - 1, link[admin].Match!.ShipsAfloat( 1 - admin ) );
			if ( round == 0 )
			{
				Assert.IsTrue( link[admin].TryTool( AdminAction.ResetSide, 1 - admin ) );
				link.Pump();
			}
		}

		AssertInStep( link );
		link.RunToEnd( begin: false, place: false );
		Assert.AreEqual( OnlineEndReason.FleetDestroyed, link.Host.Result!.Reason );
		Assert.AreEqual( link.Host.Result.Winner, link.Guest.Result!.Winner );
		Assert.IsFalse( link.Host.Result.Verified );
		Assert.IsFalse( link.Guest.Result.Verified );
		Assert.IsNotNull( link.Host.OpponentFleet );
	}

	[TestMethod]
	[DataRow( 0 )]
	[DataRow( 1 )]
	public void OnlineAnyoneElseForfeitsWithATool( int cheater )
	{
		var link = Online( cheater );
		link[1 - cheater].PeerMayUseTools = null;
		Assert.IsTrue( link[cheater].TryTool( AdminAction.ReadyOrders, cheater ) );
		link.Pump();
		var result = link[1 - cheater].Result!;
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, result.Reason );
		Assert.AreEqual( cheater, result.Culprit );
		Assert.IsFalse( link[1 - cheater].Match!.ToolsUsed, "nothing was changed" );
	}

	[TestMethod]
	public void OnlineTheAuthorCannotMakeUpWhatTheToolHits()
	{
		var link = Online( 0 );
		var ship = link.Guest.LocalFleet![0].Origin;
		link.Guest.ReceiveBytes( MessageCodec.Encode( new AdminMessage( link.Host.Match!.Commands.Count, new AdminCommand( 1, AdminAction.Shell, new[] { ship }, ShotResult.Miss, link.Rules.ShipCount ) ) ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Guest.Result!.Reason );
	}

	private static Link OnlineWithFleet( int admin )
	{
		var link = Online( admin );
		Assert.IsNull( link[admin].ShownFleet );
		Assert.IsTrue( link[admin].TryTool( AdminAction.ShowFleet, 1 - admin ) );
		link.Pump();
		CollectionAssert.AreEqual( link[1 - admin].LocalFleet!.Ships.ToArray(), link[admin].ShownFleet!.ToArray() );
		CollectionAssert.AreEqual( link[1 - admin].LocalEmplacements.ToArray(), link[admin].ShownEmplacements.ToArray() );
		Assert.IsTrue( link[1 - admin].ToolsUsed, "looking counts as a tool" );
		return link;
	}

	private static void Use( Link link, int admin, AdminAction action, int seat, Coord? cell = null )
	{
		Assert.IsTrue( link[admin].TryTool( action, seat, cell ) );
		link.Pump();
		AssertInStep( link );
	}

	[TestMethod]
	[DataRow( 0 )]
	[DataRow( 1 )]
	public void OnlineTheAuthorControlsTheOpponentsShips( int admin )
	{
		var link = OnlineWithFleet( admin );
		var enemy = 1 - admin;
		var ship = link[enemy].LocalFleet![0];
		foreach ( var c in ship.Cells )
		{
			Use( link, admin, AdminAction.Shell, enemy, c );
		}

		Assert.AreEqual( link.Rules.ShipCount - 1, link[enemy].Match!.ShipsAfloat( enemy ) );
		Use( link, admin, AdminAction.Repair, enemy, ship.Origin );
		Assert.AreEqual( link.Rules.ShipCount, link[admin].Match!.ShipsAfloat( enemy ) );

		var to = link.Grid.WaterCells.First( c => link[admin].CanMove( enemy, 0, c, Orientation.Horizontal ) && c != ship.Origin );
		Assert.IsTrue( link[admin].TryMove( enemy, 0, to, Orientation.Horizontal ) );
		link.Pump();
		AssertInStep( link );
		Assert.AreEqual( to, link[enemy].LocalFleet![0].Origin );
		Assert.AreEqual( to, link[admin].ShownFleet![0].Origin );

		// The moved ship is sunk by real shots, and its reveal is taken although it isn't where it was committed to.
		foreach ( var c in link[enemy].LocalFleet![0].Cells )
		{
			PassTo( link, admin );
			Assert.IsTrue( link[admin].TryFire( new[] { c } ).IsAccepted );
			link.Pump();
		}

		Assert.AreEqual( link.Rules.ShipCount - 1, link[admin].Match!.ShipsAfloat( enemy ) );
		AssertInStep( link );
		link.RunToEnd( begin: false, place: false );
		Assert.AreEqual( OnlineEndReason.FleetDestroyed, link.Host.Result!.Reason );
		Assert.AreEqual( link.Host.Result.Winner, link.Guest.Result!.Winner );
		Assert.IsFalse( link.Host.Result.Verified || link.Guest.Result.Verified );
	}

	[TestMethod]
	[DataRow( 0 )]
	[DataRow( 1 )]
	public void OnlineToolsWorkInTheOpponentsTurn( int admin )
	{
		var link = OnlineWithFleet( admin );
		Use( link, admin, AdminAction.PassTurn, admin );
		Assert.AreEqual( 1 - admin, link.Host.Match!.CurrentSeat );
		Use( link, admin, AdminAction.Shell, 1 - admin, link[1 - admin].LocalFleet![1].Origin );
		Use( link, admin, AdminAction.ReadyOrders, 1 - admin );
		Use( link, admin, AdminAction.PassTurn, 1 - admin );
		Assert.AreEqual( admin, link.Host.Match!.CurrentSeat );
	}

	[TestMethod]
	[DataRow( AdminAction.PassTurn )]
	[DataRow( AdminAction.ReadyOrders )]
	[DataRow( AdminAction.Shell )]
	public void OnlineAShotThatCrossesAHostsToolIsVoid( AdminAction action )
	{
		var link = OnlineWithFleet( 0 );
		Use( link, 0, AdminAction.PassTurn, 0 );
		var cell = link.Grid.WaterCells.First( c => link.Guest.Match!.TargetBoardOf( 1 ).CanTarget( c ) );
		Assert.IsTrue( link.Guest.TryFire( new[] { cell } ).IsAccepted ); // both are sent before either arrives
		Assert.IsTrue( link.Host.TryTool( action, action == AdminAction.Shell ? 0 : 1, cell ) );
		link.Pump();
		AssertInStep( link );
		Assert.IsFalse( link.Guest.IsWaitingForHost, "it can fire again" );
		PassTo( link, 1 );
		Miss( link );
		AssertInStep( link );
	}

	[TestMethod]
	public void OnlineAGuestsToolThatCrossesAShotIsRefusedAndCanBeUsedAgain()
	{
		var link = OnlineWithFleet( 1 );
		Use( link, 1, AdminAction.PassTurn, 1 );
		var cell = link.Grid.WaterCells.First( c => link.Host.Match!.TargetBoardOf( 0 ).CanTarget( c ) && link.Guest.LocalFleet!.ShipIndexAt( c ) < 0 );
		Assert.IsTrue( link.Guest.TryTool( AdminAction.Shell, 1, link.Guest.LocalFleet![0].Origin ) );
		Assert.IsTrue( link.Host.TryFire( new[] { cell } ).IsAccepted );
		link.Pump();
		AssertInStep( link );
		Assert.AreEqual( CellState.Unknown, link.Host.Match!.TargetBoardOf( 0 ).StateAt( link.Guest.LocalFleet![0].Origin ) );
		Use( link, 1, AdminAction.Shell, 1, link.Guest.LocalFleet![0].Origin );
	}

	[TestMethod]
	[DataRow( 0, 0 )]
	[DataRow( 0, 1 )]
	[DataRow( 1, 0 )]
	[DataRow( 1, 1 )]
	public void OnlineTheAuthorEndsTheMatch( int admin, int loser )
	{
		var link = Online( admin );
		Assert.IsTrue( link[admin].TryTool( AdminAction.Defeat, loser ) );
		link.Pump();
		foreach ( var side in new[] { link.Host, link.Guest } )
		{
			Assert.AreEqual( 1 - loser, side.Result!.Winner );
			Assert.AreEqual( OnlineEndReason.Forfeit, side.Result.Reason );
			Assert.IsFalse( side.Result.Verified );
		}
	}

	[TestMethod]
	public void OnlineNobodyElseGetsToSeeTheFleet()
	{
		var link = Online( 0 );
		link.Guest.PeerMayUseTools = () => false;
		Assert.IsTrue( link.Host.TryTool( AdminAction.ShowFleet, 1 ) );
		link.Pump();
		Assert.IsNull( link.Host.ShownFleet );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Guest.Result!.Reason );
	}

	[TestMethod]
	public void OnlineAFleetNobodyAskedForForfeits()
	{
		var link = Online( 0 );
		link.Host.ReceiveBytes( MessageCodec.Encode( new FleetShown( link.Guest.LocalFleet!.Ships, link.Guest.LocalEmplacements ) ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Host.Result!.Reason );
	}

	[TestMethod]
	public void OnlineAToolThatCrossesATimeoutIsDropped()
	{
		var link = Online( 1 );
		var limit = link.Host.Config!.Rules.TurnTimerSeconds!.Value;
		link.Clock.Advance( limit + 1 );
		Assert.IsTrue( link.Guest.TryTool( AdminAction.ReadyOrders, 1 ) );
		link.Host.Tick(); // the host's clock ran out before the request arrives
		link.Pump();
		Assert.AreEqual( 0, link.Host.Match!.CurrentSeat );
		Assert.IsFalse( link.Guest.Match!.ToolsUsed );
		AssertInStep( link );
	}

	[TestMethod]
	public void OnlineSessionsShowToolsAndGoOn()
	{
		var clock = new ManualClock();
		var (hostLink, guestLink) = (new OnlineLink( clock ), new OnlineLink( clock ));
		var content = PresetContentSource.Instance;
		var host = new OnlineCoordinator( hostLink, true, new PlayerInfo( "A" ), content, clock, new Schiffe.Core.Fairness.DeterministicByteSource( 1, 1 ), null, () => true );
		var guest = new OnlineCoordinator( guestLink, false, new PlayerInfo( "B" ), content, clock, new Schiffe.Core.Fairness.DeterministicByteSource( 1, 2 ), null, () => true );
		host.StartMatch( new MatchSetup { Seed = 5 } );

		void Step( int n )
		{
			for ( var i = 0; i < n; i++ )
			{
				clock.Advance( 0.1 );
				foreach ( var f in host.Update( 0.1f, true ) )
				{
					guestLink.Receive( f );
				}

				foreach ( var f in guest.Update( 0.1f, true ) )
				{
					hostLink.Receive( f );
				}
			}
		}

		Step( 30 );
		var (h, g) = (host.Current!, guest.Current!);
		Assert.IsTrue( h.Ready() && g.Ready() );
		Step( 30 );
		for ( var i = 0; i < 2; i++ )
		{
			var (mine, theirs) = h.CurrentSeat == Me ? (h, g) : (g, h);
			Assert.IsTrue( mine.IsInputUnlocked );
			if ( mine.LookAtEnemy() is null )
			{
				Step( 10 );
			}

			CollectionAssert.AreEqual( theirs.OwnShips.ToArray(), mine.LookAtEnemy()!.Value.Ships.ToArray() );
			Assert.IsTrue( theirs.UseTool( AdminAction.ReadyOrders, Me ), "also in the other turn" );
			Step( 10 );
			Assert.IsTrue( mine.UseTool( AdminAction.Shell, Me, mine.OwnShips[0].Origin ) );
			Step( 10 );
			Assert.IsTrue( mine.IsInputUnlocked, "still the same turn" );
			Assert.IsTrue( mine.ToolsUsed && theirs.ToolsUsed );
			Assert.AreEqual( CellState.Hit, theirs.BoardOf( Me ).StateAt( mine.OwnShips[0].Origin ) );
			Assert.IsTrue( mine.UseTool( AdminAction.PassTurn, Me ) );
			Step( 10 );
			Assert.AreEqual( Me, theirs.CurrentSeat );
		}

		Assert.AreEqual( 0, h.RejectedCommands + g.RejectedCommands );
	}

	// ------------------------------------------------------------------ anchors

	[TestMethod]
	public void ATestBalanceAddsAnchorsAndItems()
	{
		var now = new DateTime( 2026, 12, 28, 12, 0, 0, DateTimeKind.Utc );
		var none = new ServiceRecord( Array.Empty<string>(), new Dictionary<string, double>() );
		var rich = none.WithExtra( 1000 );
		Assert.AreEqual( none.Balance( now ) + 1000, rich.Balance( now ) );
		var item = ShopCatalogue.All.First( i => i.Parent is null );
		Assert.AreEqual( rich.Balance( now ) - item.Price, rich.With( new[] { item } ).Balance( now ), "it can be spent" );
		var all = rich.WithEverything();
		Assert.IsTrue( ShopCatalogue.All.All( i => all.Owns( i.Id ) ) );
		Assert.IsTrue( Achievements.All.All( a => all.IsUnlocked( a.Id ) ) );
		Assert.IsTrue( all.Balance( now ) >= rich.Balance( now ) );
	}
}
