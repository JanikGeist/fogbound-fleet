using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using Schiffe.Game;
using MatchSetup = Schiffe.Game.MatchSetup;

namespace Schiffe.Core.Tests;

[TestClass]
public class MatchSessionTests
{
	private static MatchSession Session( string rules = "classic", string map = "open_sea", ulong seed = 1, AiDifficulty? auto = null )
	{
		return new MatchSession( new MatchSetup { RuleSetId = rules, MapId = map, Seed = seed, AutoPlayHuman = auto }.Resolve() );
	}

	private static void RunToEnd( MatchSession s, List<MatchEvent>? events = null, int maxTicks = 200000 )
	{
		if ( events is not null )
		{
			s.EventRaised += events.Add;
		}

		for ( var i = 0; i < maxTicks && s.Phase != MatchPhase.Finished; i++ )
		{
			s.Tick( 0.1f, presentationIdle: true );
		}
	}

	[TestMethod]
	public void Settings_DefaultsAndUnknownIds()
	{
		var d = MatchSetup.Default;
		Assert.AreEqual( "classic", d.RuleSetId );
		Assert.AreEqual( "open_sea", d.MapId );
		Assert.AreEqual( AiDifficulty.Normal, d.Difficulty );
		Assert.ThrowsExactly<ArgumentException>( () => (d with { RuleSetId = "nope" }).Resolve() );
		Assert.ThrowsExactly<ArgumentException>( () => (d with { MapId = "nope" }).Resolve() );
	}

	[TestMethod]
	public void Launch_TakeReturnsPendingOnceThenDefaults()
	{
		MatchLaunch.Next = new MatchSetup { RuleSetId = "salvo" };
		Assert.AreEqual( "salvo", MatchLaunch.Take().RuleSetId );
		Assert.AreEqual( "classic", MatchLaunch.Take().RuleSetId );
	}

	[TestMethod]
	public void NewSession_IsInPlacementWithARandomLegalFleet()
	{
		var s = Session();
		Assert.AreEqual( MatchPhase.Placement, s.Phase );
		Assert.IsTrue( s.Placement.IsComplete );
		Assert.IsNotNull( s.Placement.ToFleet() );
		Assert.IsNotNull( s.Human );
		Assert.IsNull( s.FinalEnemyFleet );
	}

	[TestMethod]
	[DataRow( "classic", "open_sea" )]
	[DataRow( "full_fleet", "open_sea" )]
	[DataRow( "salvo", "open_sea" )]
	[DataRow( "classic", "archipelago" )]
	[DataRow( "salvo", "atoll" )]
	[DataRow( "full_fleet", "atoll" )]
	public void AiVsAi_FinishesWithoutRejectedCommands( string rules, string map )
	{
		for ( ulong seed = 1; seed <= 4; seed++ )
		{
			var s = Session( rules, map, seed, AiDifficulty.Normal );
			Assert.AreEqual( MatchPhase.Battle, s.Phase );
			RunToEnd( s );
			Assert.AreEqual( MatchPhase.Finished, s.Phase, $"{rules}/{map}/{seed}" );
			Assert.AreEqual( 0, s.RejectedCommands );
			Assert.IsTrue( s.Winner is 0 or 1 );
			Assert.IsNotNull( s.FinalEnemyFleet );
		}
	}

	[TestMethod]
	public void SameSeed_PlaysTheSameMatch()
	{
		var a = Session( seed: 42, auto: AiDifficulty.Hard );
		var b = Session( seed: 42, auto: AiDifficulty.Hard );
		RunToEnd( a );
		RunToEnd( b );
		Assert.AreEqual( a.Winner, b.Winner );
		Assert.AreEqual( a.Turns, b.Turns );
		CollectionAssert.AreEqual( a.Match.Commands.Select( Describe ).ToList(), b.Match.Commands.Select( Describe ).ToList() );
	}

	private static string Describe( MatchCommand c ) => c is FireCommand f ? $"fire {f.Seat} {string.Join( ",", f.Targets )}" : c.ToString();

	[TestMethod]
	public void AiThinkTime_IsBetween06And14Seconds()
	{
		var ai = new AiController( new NormalAi(), new DeterministicRng( 1 ), new DeterministicRng( 2 ) );
		var board = new TargetBoard( MapPresets.OpenSea, RuleSetPresets.Classic() );
		for ( var i = 0; i < 200; i++ )
		{
			ai.BeginTurn( board, board.Rules, 1 );
			Assert.IsTrue( ai.ThinkTime is >= AiController.MinThink and <= AiController.MaxThink );
			Assert.IsFalse( ai.Advance( AiController.MinThink * 0.99f ) );
			Assert.IsTrue( ai.Advance( AiController.MaxThink ) );
		}
	}

	[TestMethod]
	public void Human_CanOnlyFireOnTheirTurnAndAfterPresentation()
	{
		var s = Session( seed: 3 );
		Assert.IsFalse( s.RequestFire( new Coord( 0, 0 ) ), "no firing during placement" );
		Assert.IsTrue( s.Ready() );
		Assert.IsFalse( s.Ready(), "ready only once" );

		// Let the AI play until it's the human's turn.
		for ( var i = 0; i < 100 && !(s.CurrentSeat == MatchSession.HumanSeat && s.IsInputUnlocked); i++ )
		{
			s.Tick( 0.2f, true );
		}

		Assert.AreEqual( MatchSession.HumanSeat, s.CurrentSeat );
		s.Tick( 0f, presentationIdle: false );
		Assert.IsFalse( s.IsInputUnlocked, "locked while shots are still shown" );
		Assert.IsFalse( s.RequestFire( new Coord( 0, 0 ) ) );

		s.Tick( 0f, true );
		var target = s.BoardOf( MatchSession.HumanSeat ).Shape.AllCells.First( c => s.BoardOf( MatchSession.HumanSeat ).CanTarget( c ) );
		Assert.IsTrue( s.RequestFire( target ) );
		Assert.AreEqual( 1, s.ShotsBy( MatchSession.HumanSeat ) );
		Assert.AreEqual( target, s.LastVolley[0].Target );
		Assert.AreEqual( 0, s.RejectedCommands );
	}

	[TestMethod]
	public void Human_CannotTargetAShotCell()
	{
		var s = Session( seed: 3 );
		s.Ready();
		var fired = new List<Coord>();
		for ( var turn = 0; turn < 6; turn++ )
		{
			for ( var i = 0; i < 100 && !(s.CurrentSeat == MatchSession.HumanSeat && s.IsInputUnlocked); i++ )
			{
				s.Tick( 0.2f, true );
			}

			if ( fired.Count > 0 )
			{
				Assert.IsFalse( s.RequestFire( fired[0] ) );
			}

			var board = s.BoardOf( MatchSession.HumanSeat );
			var c = board.Shape.AllCells.First( board.CanTarget );
			Assert.IsTrue( s.RequestFire( c ) );
			fired.Add( c );
		}

		Assert.AreEqual( 0, s.RejectedCommands );
	}

	[TestMethod]
	public void Salvo_FiresWhenTheVolleyIsFull_AndPicksCanBeTakenBack()
	{
		var s = Session( "salvo", seed: 5 );
		s.Ready();
		for ( var i = 0; i < 100 && !(s.CurrentSeat == MatchSession.HumanSeat && s.IsInputUnlocked); i++ )
		{
			s.Tick( 0.2f, true );
		}

		Assert.AreEqual( 5, s.Human!.ShotCount, "one shot per surviving ship" );
		var board = s.BoardOf( MatchSession.HumanSeat );
		var cells = board.Shape.AllCells.Where( board.CanTarget ).Take( 6 ).ToList();
		Assert.IsTrue( s.RequestFire( cells[0] ) );
		Assert.IsFalse( s.RequestFire( cells[0] ), "no duplicate pick" );
		Assert.IsTrue( s.CancelPick( cells[0] ) );
		Assert.AreEqual( 0, s.ShotsBy( MatchSession.HumanSeat ) );
		for ( var i = 1; i <= 5; i++ )
		{
			Assert.IsTrue( s.RequestFire( cells[i] ) );
		}

		Assert.AreEqual( 5, s.ShotsBy( MatchSession.HumanSeat ) );
		Assert.AreEqual( 5, s.LastVolley.Count );
		Assert.AreEqual( 0, s.RejectedCommands );
	}

	[TestMethod]
	public void ExtraShot_KeepsTheTurnAfterAHit()
	{
		var events = new List<MatchEvent>();
		var s = Session( "full_fleet", seed: 9, auto: AiDifficulty.Hard );
		RunToEnd( s, events );
		Assert.IsTrue( events.OfType<TurnStarted>().Any( t => t.Cause == TurnCause.ExtraShot ) );
		Assert.AreEqual( 0, s.RejectedCommands );
	}

	[TestMethod]
	public void SunkShips_AreRevealedToTheAttacker()
	{
		var s = Session( seed: 11, auto: AiDifficulty.Hard );
		RunToEnd( s );
		var winner = s.Winner;
		Assert.AreEqual( RuleSetPresets.Classic().ShipCount, s.RevealedTo( winner ).Count );
	}

	[TestMethod]
	public void Forfeit_EndsTheMatch()
	{
		var s = Session();
		s.Ready();
		s.Forfeit();
		Assert.AreEqual( MatchPhase.Finished, s.Phase );
		Assert.AreEqual( MatchSession.AiSeat, s.Winner );
	}

	[TestMethod]
	public void Placement_EditsAreValidated()
	{
		var rules = RuleSetPresets.FullFleet(); // no contact
		var p = new FleetPlacement( MapPresets.OpenSea, rules );
		Assert.IsFalse( p.IsComplete );
		Assert.IsNull( p.ToFleet() );

		Assert.IsTrue( p.TryPlace( 0, new Coord( 0, 0 ), Orientation.Horizontal ).IsValid );
		var touch = p.TryPlace( 1, new Coord( 0, 1 ), Orientation.Horizontal );
		Assert.AreEqual( PlacementError.Touches, touch.Reason );
		Assert.AreEqual( 0, touch.ConflictShip, "conflict is reported as a slot index" );
		Assert.IsNull( p[1] );

		Assert.AreEqual( PlacementError.OutOfBounds, p.TryPlace( 1, new Coord( 8, 5 ), Orientation.Horizontal ).Reason );
		Assert.IsTrue( p.TryPlace( 1, new Coord( 0, 5 ), Orientation.Horizontal ).IsValid );
		Assert.IsTrue( p.TryMove( 1, new Coord( 2, 5 ) ).IsValid );
		Assert.AreEqual( new Coord( 2, 5 ), p[1]!.Origin );
		Assert.IsTrue( p.TryRotate( 1 ).IsValid );
		Assert.AreEqual( Orientation.Vertical, p[1]!.Orientation );

		// A vertical carrier at H1 fits; rotated to horizontal it would leave the grid, so it stays vertical.
		Assert.IsTrue( p.TryPlace( 0, new Coord( 7, 0 ), Orientation.Vertical ).IsValid );
		Assert.AreEqual( PlacementError.OutOfBounds, p.TryRotate( 0 ).Reason );
		Assert.AreEqual( Orientation.Vertical, p[0]!.Orientation );

		var changes = 0;
		p.Changed += () => changes++;
		p.Remove( 1 );
		Assert.IsNull( p[1] );
		Assert.IsTrue( p.Randomize( new DeterministicRng( 3 ) ) );
		Assert.IsTrue( p.IsComplete );
		Assert.IsNotNull( p.ToFleet() );
		p.Clear();
		Assert.AreEqual( 0, p.Placed.Count );
		Assert.AreEqual( 3, changes );
	}

	[TestMethod]
	public void Ready_RefusesAnIncompleteFleet()
	{
		var s = Session();
		s.Placement.Clear();
		Assert.IsFalse( s.Ready() );
		Assert.AreEqual( MatchPhase.Placement, s.Phase );
		Assert.IsTrue( s.RandomizePlacement() );
		Assert.IsTrue( s.Ready() );
		Assert.AreEqual( MatchPhase.Battle, s.Phase );
		Assert.IsFalse( s.RandomizePlacement(), "no changes after ready" );
	}
}
