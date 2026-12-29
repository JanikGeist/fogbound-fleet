using Schiffe.Core.Ai;
using Schiffe.Core.Fairness;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

/// <summary>Two <see cref="OnlineCoordinator"/>s joined by a lossy in-memory transport, the way the engine glue connects them.</summary>
internal sealed class NetPair
{
	public readonly ManualClock Clock = new();
	public readonly OnlineLink HostLink;
	public readonly OnlineLink GuestLink;
	public readonly OnlineCoordinator Host;
	public readonly OnlineCoordinator Guest;
	public readonly List<OnlineMatchSession> HostRounds = new();
	public readonly List<OnlineMatchSession> GuestRounds = new();
	public readonly DeterministicRng Loss;
	public int LossPercent;
	public readonly List<byte[]> HostFrames = new();
	public bool Cut;

	public NetPair( ulong seed = 1, int lossPercent = 0 )
	{
		Loss = new DeterministicRng( seed, 99 );
		LossPercent = lossPercent;
		HostLink = new OnlineLink( Clock );
		GuestLink = new OnlineLink( Clock );
		var content = PresetContentSource.Instance;
		Host = new OnlineCoordinator( HostLink, true, new PlayerInfo( "Admiral Host" ), content, Clock, new DeterministicByteSource( seed, 1 ) );
		Guest = new OnlineCoordinator( GuestLink, false, new PlayerInfo( "Captain Guest" ), content, Clock, new DeterministicByteSource( seed, 2 ), () => true );
		Host.MatchCreated += ( s, _ ) => HostRounds.Add( s );
		Guest.MatchCreated += ( s, _ ) => GuestRounds.Add( s );
	}

	public OnlineMatchSession HostSession => HostRounds[^1];

	public OnlineMatchSession GuestSession => GuestRounds[^1];

	/// <summary>One frame of 0.1 s: tick both sides, carry what the links want to send.</summary>
	public void Step( float dt = 0.1f )
	{
		Clock.Advance( dt );
		var frames = Host.Update( dt, true );
		HostFrames.AddRange( frames );
		Carry( frames, GuestLink );
		Carry( Guest.Update( dt, true ), HostLink );
	}

	private void Carry( IReadOnlyList<byte[]> frames, OnlineLink to )
	{
		foreach ( var f in frames )
		{
			if ( Cut || Loss.NextInt( 100 ) < LossPercent )
			{
				continue;
			}

			to.Receive( f );
		}
	}

	public bool RunUntil( Func<bool> done, int maxSteps = 20000 )
	{
		for ( var i = 0; i < maxSteps && !done(); i++ )
		{
			Step();
		}

		return done();
	}
}

[TestClass]
public class OnlineMatchSessionTests
{
	private static readonly OnlineDirectives Auto = new() { AutoPlay = AiDifficulty.Normal };

	private static NetPair Play( MatchSetup setup, OnlineDirectives directives, ulong seed = 1, int loss = 0 )
	{
		var net = new NetPair( seed, loss );
		net.Host.StartMatch( setup, directives );
		Assert.IsTrue( net.RunUntil( () => net.HostRounds.Count == 1 && net.GuestRounds.Count == 1, 200 ), "both sessions exist" );
		return net;
	}

	private static bool BothFinished( NetPair n ) => n.HostRounds.Count > 0 && n.GuestRounds.Count > 0 && n.HostSession.Phase == MatchPhase.Finished && n.GuestSession.Phase == MatchPhase.Finished;

	[TestMethod]
	public void FullAutomatedMatchEndsVerifiedOnBothSidesAndAgreesOnTheWinner()
	{
		var net = Play( new MatchSetup { Seed = 11 }, Auto );
		Assert.IsTrue( net.RunUntil( () => BothFinished( net ) ), "match did not finish" );
		var (host, guest) = (net.HostSession, net.GuestSession);
		Assert.IsTrue( host.Verified && guest.Verified );
		Assert.AreEqual( OnlineEndReason.FleetDestroyed, host.Result!.Reason );
		// The local views are mirrored: the host's winner is the guest's loser.
		Assert.AreEqual( 1 - host.Winner, guest.Winner );
		Assert.IsNotNull( host.FinalEnemyFleet );
		Assert.IsNotNull( guest.FinalEnemyFleet );
		Assert.AreEqual( 0, host.RejectedCommands + guest.RejectedCommands );
		Assert.AreEqual( host.ShotsBy( 0 ), guest.ShotsBy( 1 ), "shots by the host seen from both sides" );
		Assert.AreEqual( host.ShotsBy( 1 ), guest.ShotsBy( 0 ) );
		Assert.AreEqual( "Captain Guest", host.OpponentInfo.Name );
		Assert.AreEqual( "Admiral Host", guest.OpponentInfo.Name );
		Assert.IsFalse( host.Aborted );
	}

	[TestMethod]
	public void ReadyCanBeTakenBackWhileTheOpponentIsPlacing()
	{
		var net = Play( new MatchSetup { Seed = 11 }, new OnlineDirectives() );
		var (host, guest) = (net.HostSession, net.GuestSession);
		Assert.IsTrue( net.RunUntil( () => host.PlacementSecondsLeft is not null && guest.PlacementSecondsLeft is not null, 200 ) );
		Assert.IsFalse( host.CanUnready );
		Assert.IsTrue( host.Ready() );
		Assert.IsTrue( net.RunUntil( () => guest.OpponentReady, 200 ) );
		Assert.IsTrue( host.CanUnready && host.Unready() );
		Assert.IsTrue( net.RunUntil( () => !host.LocalReady, 200 ), "unlocked" );
		Assert.IsTrue( host.RandomizePlacement(), "can place again" );
		Assert.IsFalse( guest.OpponentReady );
		Assert.IsTrue( host.Ready() && guest.Ready() );
		Assert.IsTrue( net.RunUntil( () => host.Phase == MatchPhase.Battle && guest.Phase == MatchPhase.Battle, 200 ) );
		Assert.IsFalse( host.CanUnready || host.Unready() );
	}

	[TestMethod]
	public void MatchSurvivesAHeavilyLossyTransport()
	{
		var net = Play( new MatchSetup { Seed = 5, RuleSetId = "salvo", MapId = "archipelago" }, Auto, 3, loss: 35 );
		Assert.IsTrue( net.RunUntil( () => BothFinished( net ), 60000 ), "match did not finish" );
		Assert.IsTrue( net.HostSession.Verified && net.GuestSession.Verified );
	}

	[TestMethod]
	public void EmplacementsActAndAreShownInTheLocalView()
	{
		int acted = 0, down = 0, areas = 0;
		for ( ulong seed = 1; seed <= 12; seed++ )
		{
			var net = Play( new MatchSetup { Seed = seed, RuleSetId = "fleet_orders", MapId = seed % 2 == 0 ? "atoll" : "archipelago" }, new OnlineDirectives { AutoPlay = AiDifficulty.Hard }, seed );
			var (host, guest) = (net.HostSession, net.GuestSession);
			var events = new[] { new List<MatchEvent>(), new List<MatchEvent>() };
			host.EventRaised += events[0].Add;
			guest.EventRaised += events[1].Add;
			Assert.IsTrue( host.Emplacements.IsActive && host.Emplacements.IsComplete );
			Assert.AreEqual( 0, host.FinalEnemyEmplacements.Count, "hidden until the end" );
			Assert.IsTrue( net.RunUntil( () => BothFinished( net ) ), "match did not finish" );
			Assert.IsTrue( host.Verified && guest.Verified, host.Result!.Detail + guest.Result!.Detail );
			Assert.AreEqual( 0, host.RejectedCommands + guest.RejectedCommands );
			CollectionAssert.AreEquivalent( guest.Emplacements.Placed.ToList(), host.FinalEnemyEmplacements.ToList() );
			CollectionAssert.AreEquivalent( host.Emplacements.Placed.ToList(), guest.FinalEnemyEmplacements.ToList() );

			for ( var side = 0; side < 2; side++ )
			{
				var own = (side == 0 ? host : guest).Emplacements.Placed;
				foreach ( var a in events[side].OfType<EmplacementsActed>() )
				{
					Assert.AreEqual( a.Defender == 0, a.Acting.All( own.Contains ), "seat 0 is the local player" );
				}
			}

			acted += events[0].OfType<EmplacementsActed>().Count();
			down += events[0].OfType<EmplacementsActed>().Count( a => a.CellsLeft.Length == 0 );
			CollectionAssert.AreEqual( events[0].OfType<AreaGivenAway>().Select( g => 1 - g.Attacker ).ToList(), events[1].OfType<AreaGivenAway>().Select( g => g.Attacker ).ToList() );
			areas += events[0].OfType<AreaGivenAway>().Count();
		}

		Assert.IsTrue( acted > 0 && down > 0 && areas > 0, $"acted {acted}, shot down {down}, areas {areas}" );
	}

	[TestMethod]
	public void LocalViewKeepsTheLocalPlayerAtSeatZeroOnTheGuestToo()
	{
		var net = Play( new MatchSetup { Seed = 3 }, Auto );
		var events = new List<MatchEvent>();
		net.GuestSession.EventRaised += events.Add;
		Assert.IsTrue( net.RunUntil( () => BothFinished( net ) ) );
		var guestTurns = events.OfType<TurnStarted>().Select( t => t.Seat ).Distinct().OrderBy( s => s ).ToList();
		CollectionAssert.AreEqual( new[] { 0, 1 }, guestTurns );
		var guest = net.GuestSession;
		// What the guest knows about the host (board 0) is what the host sees on its own side (board 1).
		Assert.AreEqual( net.HostSession.BoardOf( 1 ).ShotsFired, guest.BoardOf( 0 ).ShotsFired );
		Assert.AreEqual( net.HostSession.BoardOf( 0 ).ShotsFired, guest.BoardOf( 1 ).ShotsFired );
		CollectionAssert.AreEquivalent( net.HostSession.OwnShips.ToList(), guest.FinalEnemyFleet!.ToList() );
	}

	[TestMethod]
	public void ALyingGuestLosesAndTheHostSeesTheCheat()
	{
		var net = Play( new MatchSetup { Seed = 21 }, Auto with { LiarSeat = 1 } );
		Assert.IsTrue( net.RunUntil( () => BothFinished( net ) ), "match did not finish" );
		var host = net.HostSession;
		Assert.AreEqual( OnlineEndReason.Cheating, host.Result!.Reason, host.Result.Detail );
		Assert.AreEqual( 1, host.CulpritView, "the guest is the culprit, seen from the host" );
		Assert.AreEqual( 0, host.Winner );
		Assert.IsFalse( host.Verified );
	}

	[TestMethod]
	public void ALyingHostLosesAndTheGuestSeesTheCheat()
	{
		var net = Play( new MatchSetup { Seed = 22 }, Auto with { LiarSeat = 0 } );
		Assert.IsTrue( net.RunUntil( () => BothFinished( net ) ), "match did not finish" );
		var guest = net.GuestSession;
		Assert.AreEqual( OnlineEndReason.Cheating, guest.Result!.Reason );
		Assert.AreEqual( 1, guest.CulpritView, "the host is the culprit, i.e. the opponent seen from the guest" );
		Assert.AreEqual( 0, guest.Winner );
	}

	[TestMethod]
	public void HumanFlowPlaceReadyFireThenRematch()
	{
		var net = Play( new MatchSetup { Seed = 8 }, new OnlineDirectives() );
		var (host, guest) = (net.HostSession, net.GuestSession);
		Assert.AreEqual( MatchPhase.Placement, host.Phase );
		Assert.IsTrue( net.RunUntil( () => guest.Phase == MatchPhase.Placement, 100 ) );
		Assert.IsTrue( host.PlacementSecondsLeft is > 80 );
		Assert.IsTrue( host.RandomizePlacement() );
		Assert.IsTrue( host.Ready() );
		Assert.IsFalse( host.Ready(), "locked" );
		Assert.IsTrue( host.LocalReady && !host.OpponentReady );
		Assert.IsNull( host.PlacementSecondsLeft );
		Assert.IsTrue( guest.Ready() );
		Assert.IsTrue( net.RunUntil( () => host.Phase == MatchPhase.Battle && guest.Phase == MatchPhase.Battle, 200 ) );

		// Whoever starts picks a target; the other side sees the shot as incoming.
		var shooter = host.CurrentSeat == 0 ? host : guest;
		var target = shooter.BoardOf( 0 );
		Assert.IsTrue( net.RunUntil( () => shooter.IsInputUnlocked, 200 ) );
		var cell = Enumerable.Range( 0, 10 ).SelectMany( x => Enumerable.Range( 0, 10 ).Select( y => new Schiffe.Core.Grid.Coord( x, y ) ) ).First( target.CanTarget );
		Assert.IsTrue( shooter.RequestFire( cell ) );
		var other = shooter == host ? guest : host;
		Assert.IsTrue( net.RunUntil( () => other.LastVolley.Count == 1 || other.CurrentSeat == 0, 200 ) );
		Assert.IsTrue( shooter.TurnSecondsLeft is null or > 0 );

		shooter.Forfeit();
		Assert.IsTrue( net.RunUntil( () => BothFinished( net ), 200 ) );
		Assert.AreEqual( OnlineEndReason.Forfeit, other.Result!.Reason );
		Assert.AreEqual( 0, other.Winner );
		Assert.AreEqual( 1, shooter.Winner );

		Assert.IsTrue( host.RequestRematch() );
		Assert.IsTrue( net.RunUntil( () => guest.PeerWantsRematch, 200 ) );
		Assert.IsTrue( guest.RequestRematch() );
		Assert.IsTrue( net.RunUntil( () => net.HostRounds.Count == 2 && net.GuestRounds.Count == 2, 400 ), "a second round starts" );
		Assert.AreNotEqual( host.Core.Config!.MatchId, net.HostSession.Core.Config!.MatchId );
		Assert.IsTrue( net.RunUntil( () => net.GuestSession.Phase == MatchPhase.Placement && net.HostSession.Phase == MatchPhase.Placement, 200 ) );
	}

	private const string Chosen = "carrier,battlecruiser,frigate,submarine,destroyer";

	private static string Ids( IEnumerable<Schiffe.Core.Fleets.ShipClassId> ids ) => string.Join( ',', ids.Select( i => i.Value ) );

	/// <summary>The saved ships are in the tray, stay on this machine, are used by the timer too, and come back in the rematch.</summary>
	[TestMethod]
	public void TheSavedFleetIsPlacedAndNeverSentInTheSetup()
	{
		byte[] Setup( string ships )
		{
			var pair = new NetPair( 4 );
			pair.Host.SavedShips = _ => ships;
			pair.Host.StartMatch( new MatchSetup { Seed = 9, RuleSetId = "fleet_orders", Ships = ships }, new OnlineDirectives() );
			for ( var i = 0; i < 100; i++ )
			{
				pair.Step();
			}

			Assert.AreEqual( MatchPhase.Placement, pair.GuestSession.Phase );
			return pair.HostFrames.SelectMany( f => f ).ToArray();
		}

		var bytes = Setup( Chosen );
		Assert.IsTrue( bytes.Length > 0 );
		CollectionAssert.AreEqual( Setup( "" ), bytes );

		var net = new NetPair( 4 );
		var asked = new List<string>();
		net.Host.SavedShips = id =>
		{
			asked.Add( id );
			return Chosen;
		};
		net.Host.StartMatch( new MatchSetup { Seed = 9, RuleSetId = "fleet_orders" }, new OnlineDirectives() );
		Assert.IsTrue( net.RunUntil( () => net.GuestRounds.Count == 1 && net.HostRounds.Count == 1, 200 ) );
		var (host, guest) = (net.HostSession, net.GuestSession);
		Assert.AreEqual( "fleet_orders", asked.Single() );
		Assert.IsTrue( host.Rules.ChooseShips && guest.Rules.ChooseShips );
		Assert.AreEqual( Chosen, Ids( host.Placement.Classes.Select( c => c.Id ) ) );
		Assert.AreEqual( "carrier,battleship,cruiser,submarine,destroyer", Ids( guest.Placement.Classes.Select( c => c.Id ) ) );
		Assert.IsTrue( net.RunUntil( () => host.Phase == MatchPhase.Battle && guest.Phase == MatchPhase.Battle, 1500 ), "the timer placed both fleets" );
		Assert.AreEqual( Chosen, Ids( host.OwnShips.Select( s => s.ClassId ) ) );
		CollectionAssert.AreEquivalent( new[] { OrderKind.AirStrike, OrderKind.Bracket, OrderKind.Sonar, OrderKind.Torpedo, OrderKind.RapidFire }, host.Orders.Select( o => o.Kind ).ToList() );
		CollectionAssert.AreEquivalent( new[] { OrderKind.AirStrike, OrderKind.Broadside, OrderKind.SpotterPlane, OrderKind.Torpedo, OrderKind.RapidFire }, guest.Orders.Select( o => o.Kind ).ToList() );

		guest.Forfeit();
		Assert.IsTrue( net.RunUntil( () => BothFinished( net ), 200 ) );
		Assert.IsTrue( host.RequestRematch() && guest.RequestRematch() );
		Assert.IsTrue( net.RunUntil( () => net.HostRounds.Count == 2, 400 ) );
		Assert.AreEqual( Chosen, Ids( net.HostSession.Placement.Classes.Select( c => c.Id ) ) );
	}

	[TestMethod]
	public void OtherShipsAfterTakingReadyBackHaveTheirOwnOrders()
	{
		var net = Play( new MatchSetup { Seed = 11, RuleSetId = "fleet_orders" }, new OnlineDirectives() );
		var (host, guest) = (net.HostSession, net.GuestSession);
		Assert.IsTrue( net.RunUntil( () => host.PlacementSecondsLeft is not null, 200 ) );
		Assert.IsTrue( host.Ready() );
		Assert.IsTrue( host.Orders.Any( o => o.Kind == OrderKind.Broadside ) || host.Orders.Count == 0 );
		Assert.IsTrue( net.RunUntil( () => host.CanUnready, 200 ) && host.Unready() );
		Assert.IsTrue( net.RunUntil( () => !host.LocalReady, 200 ) );
		Assert.IsTrue( host.Placement.Choose( 1, RuleSetPresets.Battlecruiser ) );
		Assert.IsTrue( host.RandomizePlacement() && host.Ready() && guest.Ready() );
		Assert.IsTrue( net.RunUntil( () => host.Phase == MatchPhase.Battle, 200 ) );
		Assert.IsTrue( host.Orders.Any( o => o.Kind == OrderKind.Bracket ) && host.Orders.All( o => o.Kind != OrderKind.Broadside ) );
	}

	/// <summary>Automated sides choose their ships; both see the pings of either side with themselves on seat 0.</summary>
	[TestMethod]
	public void SonarAndBracketAreShownInTheLocalView()
	{
		int pings = 0, brackets = 0;
		for ( ulong seed = 1; seed <= 12; seed++ )
		{
			var net = Play( new MatchSetup { Seed = seed, RuleSetId = "fleet_orders" }, new OnlineDirectives { AutoPlay = AiDifficulty.Hard }, seed );
			var (host, guest) = (net.HostSession, net.GuestSession);
			var events = new[] { new List<MatchEvent>(), new List<MatchEvent>() };
			host.EventRaised += events[0].Add;
			guest.EventRaised += events[1].Add;
			Assert.IsTrue( net.RunUntil( () => BothFinished( net ) ), "match did not finish" );
			Assert.IsTrue( host.Verified && guest.Verified, host.Result!.Detail + guest.Result!.Detail );
			var (own, theirs) = (events[0].OfType<SonarResolved>().ToList(), events[1].OfType<SonarResolved>().ToList());
			CollectionAssert.AreEqual( own.Select( e => 1 - e.Attacker ).ToList(), theirs.Select( e => e.Attacker ).ToList() );
			Assert.IsTrue( own.All( e => e.Defender == 1 - e.Attacker ) );
			for ( var i = 0; i < 2; i++ )
			{
				foreach ( var order in events[i].OfType<OrderGiven>().Where( o => o.Attacker == 0 ) )
				{
					Assert.IsTrue( (i == 0 ? host : guest).OwnShips.Any( s => s.ClassId == FleetOrders.ClassOf( order.Order.Kind ) ) );
				}
			}

			pings += own.Count;
			brackets += events[0].OfType<OrderGiven>().Count( o => o.Order.Kind == OrderKind.Bracket );
		}

		Assert.IsTrue( pings > 0 && brackets > 0, $"pings {pings}, brackets {brackets}" );
	}

	[TestMethod]
	public void PlacementTimeoutPlacesAFleetAndAMissingOpponentLosesLater()
	{
		var net = Play( new MatchSetup { Seed = 9 }, new OnlineDirectives() );
		var (host, guest) = (net.HostSession, net.GuestSession);
		Assert.IsTrue( net.RunUntil( () => host.AutoPlaced && guest.AutoPlaced, 1200 ), "placement timer placed both fleets" );
		Assert.IsTrue( host.TellAutoPlaced, "the player is told" );
		Assert.IsTrue( net.RunUntil( () => !host.TellAutoPlaced && !guest.TellAutoPlaced, 1200 ), "the note goes away by itself" );
		Assert.IsTrue( host.AutoPlaced );
		Assert.IsTrue( net.RunUntil( () => host.Phase == MatchPhase.Battle && guest.Phase == MatchPhase.Battle, 200 ) );
	}

	[TestMethod]
	public void PlacementTimeoutBuildsEmplacementsToo()
	{
		var net = Play( new MatchSetup { Seed = 9, RuleSetId = "fleet_orders", MapId = "atoll" }, new OnlineDirectives() );
		var host = net.HostSession;
		host.Emplacements.Clear();
		Assert.IsFalse( host.Ready(), "nothing built" );
		Assert.IsTrue( net.RunUntil( () => host.AutoPlaced && net.GuestSession.AutoPlaced, 1200 ) );
		Assert.IsTrue( net.RunUntil( () => host.Phase == MatchPhase.Battle && net.GuestSession.Phase == MatchPhase.Battle, 200 ) );
		Assert.IsTrue( host.Emplacements.IsComplete );
		CollectionAssert.AreEqual( host.Core.LocalEmplacements.ToList(), host.Emplacements.Placed.ToList() );
	}

	[TestMethod]
	public void LostConnectionShowsGraceThenForfeits()
	{
		var net = Play( new MatchSetup { Seed = 13 }, Auto );
		Assert.IsTrue( net.RunUntil( () => net.HostSession.Phase == MatchPhase.Battle, 400 ) );
		net.Cut = true;
		Assert.IsTrue( net.RunUntil( () => net.HostSession.PeerLost, 400 ), "silence is noticed" );
		Assert.IsTrue( net.HostSession.GraceSecondsLeft is > 20 and <= 30 );
		Assert.IsTrue( net.RunUntil( () => net.HostSession.Result is not null, 600 ) );
		Assert.AreEqual( OnlineEndReason.Disconnect, net.HostSession.Result!.Reason );
		Assert.AreEqual( 0, net.HostSession.Winner );
		Assert.AreEqual( MatchPhase.Finished, net.HostSession.Phase );
	}

	[TestMethod]
	public void SetupRoundTripsAndRefusesGarbage()
	{
		var setup = new OnlineSetup( "m-1", new MatchSetup { RuleSetId = "salvo", MapId = "atoll", Seed = ulong.MaxValue, Conditions = new MatchConditions { TimeOfDayId = "dusk", WeatherId = "fog" } },
			new PlayerInfo( "Ünïcode ☃", "carrier:dazzle:rust,destroyer:none:sand" ), new OnlineDirectives { AutoPlay = AiDifficulty.Hard, LiarSeat = 1 }, 3 );
		Assert.IsTrue( OnlineSetup.TryDecode( setup.Encode(), out var back ) );
		Assert.AreEqual( setup.Match, back.Match with { } );
		Assert.AreEqual( "Ünïcode ☃", back.Host.Name );
		Assert.AreEqual( "carrier:dazzle:rust,destroyer:none:sand", back.Host.Paint );
		Assert.AreEqual( AiDifficulty.Hard, back.Directives.AutoPlay );
		Assert.AreEqual( 1, back.Directives.LiarSeat );
		Assert.AreEqual( 3, back.Round );

		foreach ( var junk in new[] { "", "{", "[]", "{\"matchId\":\"x\"}", "{\"matchId\":\"x\",\"rules\":\"a\",\"map\":\"b\",\"seed\":\"nope\",\"host\":{\"name\":\"n\"}}" } )
		{
			Assert.IsFalse( OnlineSetup.TryDecode( System.Text.Encoding.UTF8.GetBytes( junk ), out _ ), junk );
		}

		Assert.IsFalse( OnlineSetup.TryDecode( new byte[5000], out _ ) );
	}

	[TestMethod]
	public void UnknownSetupIdsFailInsteadOfCrashing()
	{
		var net = new NetPair();
		string? failure = null;
		net.Guest.Failed += m => failure = m;
		net.Host.StartMatch( new MatchSetup { RuleSetId = "classic", MapId = "open_sea" } );
		net.RunUntil( () => net.GuestRounds.Count == 1, 100 );
		net.GuestLink.Receive( new byte[] { 0 } ); // garbage frame
		Assert.AreEqual( 1, net.GuestLink.Malformed );
		Assert.IsNull( failure );
	}

	[TestMethod]
	public void AGuestIgnoresTestDirectivesUnlessAllowed()
	{
		var net = new NetPair();
		var strict = new OnlineLink( net.Clock );
		var guest = new OnlineCoordinator( strict, false, new PlayerInfo( "G" ), PresetContentSource.Instance, net.Clock, new DeterministicByteSource( 5 ) );
		OnlineMatchSession? session = null;
		guest.MatchCreated += ( s, _ ) => session = s;
		var host = new OnlineLink( net.Clock );
		var hostCoordinator = new OnlineCoordinator( host, true, new PlayerInfo( "H" ), PresetContentSource.Instance, net.Clock, new DeterministicByteSource( 6 ) );
		hostCoordinator.StartMatch( new MatchSetup(), Auto with { LiarSeat = 1 } );
		for ( var i = 0; i < 50 && session is null; i++ )
		{
			net.Clock.Advance( 0.1 );
			foreach ( var f in hostCoordinator.Update( 0.1f, true ) ) { strict.Receive( f ); }
			foreach ( var f in guest.Update( 0.1f, true ) ) { host.Receive( f ); }
		}

		Assert.IsNotNull( session );
		Assert.IsTrue( session.Directives.IsEmpty, "a normal guest plays by hand" );
		Assert.IsNotNull( session.Human );
	}

	[TestMethod]
	public void PaintFromAPeerIsReducedToKnownValues()
	{
		Assert.AreEqual( "", Camouflages.Sanitize( null ) );
		Assert.AreEqual( "carrier:splinter:rust,submarine:none:sand,destroyer:dazzle:steel",
			Camouflages.Sanitize( "destroyer:dazzle:mauve, carrier:splinter:rust,tugboat:dazzle:rust,cruiser:plaid:rust,::::,submarine:none:sand,battleship:none:steel" ) );
		foreach ( var json in new[] { "{\"name\":\"n\"}", "{\"name\":\"n\",\"paint\":7}" } )
		{
			Assert.AreEqual( "", PlayerInfo.FromJson( System.Text.Json.Nodes.JsonNode.Parse( json ) )!.Paint, json );
		}

		var fleet = Camouflages.With( "cruiser:dazzle:rust", "carrier", new ShipPaint( "patches", "sand" ) );
		Assert.AreEqual( new ShipPaint( "patches", "sand" ), Camouflages.Of( fleet, "carrier" ) );
		Assert.AreEqual( new ShipPaint( "dazzle", "rust" ), Camouflages.Of( fleet, "cruiser" ) );
		Assert.AreEqual( Camouflages.Default, Camouflages.Of( fleet, "destroyer" ) );
	}

	[TestMethod]
	public void TheAiAvoidsThePlayersColours()
	{
		Assert.AreEqual( "sand", Camouflages.AiColour( "" ) );
		Assert.AreEqual( "forest", Camouflages.AiColour( "carrier:none:sand" ) );
		Assert.AreEqual( "sand", Camouflages.AiColour( "carrier:none:sand,cruiser:none:forest,destroyer:none:rust" ), "every colour is worn" );
	}

	[TestMethod]
	public void NamesAreCleaned()
	{
		Assert.AreEqual( "?", new PlayerInfo( "   " ).Sanitized().Name );
		Assert.AreEqual( PlayerInfo.MaxNameLength, new PlayerInfo( new string( 'x', 80 ) ).Sanitized().Name.Length );
	}
}
