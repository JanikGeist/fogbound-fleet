using Schiffe.Core.Ai;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

[TestClass]
public class OnlineSessionTests
{
	[TestMethod]
	public void AllPresetsAndRevealModesPlayToVerifiedAgreement()
	{
		var difficulties = Enum.GetValues<AiDifficulty>();
		var games = 0;
		var salvos = 0;
		var extraShots = 0;
		foreach ( var mapId in MapPresets.AllIds )
		{
			foreach ( var preset in RuleSetPresets.AllIds )
			{
				foreach ( var reveal in Enum.GetValues<RevealOnSunk>() )
				{
					var rules = RuleSetPresets.All().First( r => r.Id == preset );
					rules.RevealOnSunk = reveal;
					if ( !Compatibility.IsPlayable( MapPresets.ById( mapId )!, rules ) )
					{
						continue;
					}

					var link = new Link( rules, mapId, $"m-{games}", (ulong)games + 1, (ulong)games * 7 + 3 );
					link.RunToEnd( difficulties[games % 3], difficulties[(games / 3) % 3] );
					games++;

					foreach ( var s in new[] { link.Host, link.Guest } )
					{
						var r = s.Result!;
						Assert.AreEqual( OnlineEndReason.FleetDestroyed, r.Reason, $"{mapId}/{preset}/{reveal}: {r.Detail}" );
						Assert.IsTrue( r.Verified );
						Assert.AreEqual( -1, r.Culprit );
						Assert.AreEqual( link.Host.Match!.Winner, r.Winner );
						Assert.AreEqual( MatchPhase.Finished, s.Match!.Phase );
						Assert.AreEqual( OnlineSessionPhase.Finished, s.Phase );
					}

					CollectionAssert.AreEquivalent( link.Guest.LocalFleet!.Ships.ToList(), link.Host.OpponentFleet!.ToList(), "the verified reveal is the guest's fleet" );
					CollectionAssert.AreEquivalent( link.Host.LocalFleet!.Ships.ToList(), link.Guest.OpponentFleet!.ToList() );

					Assert.AreEqual( link.Host.Match!.ToRecord().ToJson(), link.Guest.Match!.ToRecord().ToJson(), "both peers ran the same match" );
					var turns = link.Events[0].OfType<MatchEventRaised>().Select( e => e.Event ).OfType<TurnStarted>().ToList();
					salvos += turns.Count( t => t.ShotCount > 1 );
					extraShots += turns.Count( t => t.Cause == TurnCause.ExtraShot );
				}
			}
		}

		Assert.IsTrue( games >= 20, $"only {games} games" );
		Assert.IsTrue( salvos > 0, "no salvo volley was played" );
		Assert.IsTrue( extraShots > 0, "no extra shot was played" );
	}

	[TestMethod]
	public void PeerLeftEndsTheMatchAtOnceInFavourOfTheStayer()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea", "left-1" );
		link.RunToEnd( stop: () => link.Host.Phase == OnlineSessionPhase.Battle );
		link.Guest.PeerLeft();
		Assert.AreEqual( OnlineEndReason.Disconnect, link.Guest.Result!.Reason );
		Assert.AreEqual( OnlineProtocol.GuestSeat, link.Guest.Result.Winner );
		Assert.AreEqual( -1, link.Guest.Result.Culprit, "leaving is not cheating" );
	}

	[TestMethod]
	public void ManySeedsOfTheDefaultRulesAgree()
	{
		for ( var seed = 1; seed <= 15; seed++ )
		{
			var link = new Link( RuleSetPresets.Classic(), "open_sea", "seed-" + seed, (ulong)seed, (ulong)seed );
			link.RunToEnd( AiDifficulty.Easy, AiDifficulty.Hard );
			Assert.IsTrue( link.Host.Result!.Verified && link.Guest.Result!.Verified );
		}
	}

	[TestMethod]
	public void HostFillsInTheOnlineTimerDefaults()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		Assert.AreEqual( OnlineProtocol.DefaultTurnSeconds, link.Host.Config!.Rules.TurnTimerSeconds );
		Assert.AreEqual( OnlineProtocol.DefaultPlacementSeconds, link.Host.Config.Rules.PlacementTimerSeconds );

		link.Begin();
		Assert.AreEqual( OnlineSessionPhase.Placement, link.Host.Phase );
		Assert.AreEqual( OnlineSessionPhase.Placement, link.Guest.Phase );
		Assert.AreEqual( 45, link.Guest.Config!.Rules.TurnTimerSeconds );
		Assert.IsTrue( link.Events[1].OfType<ConfigAccepted>().Any() );
		Assert.AreEqual( 90.0, link.Guest.PlacementDeadline );
		Assert.AreEqual( 0, link.Host.LocalSeat );
		Assert.AreEqual( 1, link.Guest.LocalSeat );
		Assert.AreEqual( 1, link.Host.OpponentSeat );
	}

	[TestMethod]
	public void HostConfigIsValidated()
	{
		var clock = new ManualClock();
		var random = new DeterministicByteSource( 1 );
		Assert.ThrowsExactly<ArgumentException>( () => OnlineSession.CreateHost( new MatchConfigMessage( "m", "nowhere", RuleSetPresets.Classic(), 1 ), clock, random ) );
		var broken = RuleSetPresets.Classic();
		broken.Fleet.Clear();
		Assert.ThrowsExactly<ArgumentException>( () => OnlineSession.CreateHost( new MatchConfigMessage( "m", "open_sea", broken, 1 ), clock, random ) );
		var huge = RuleSetPresets.Classic();
		huge.Fleet.Add( new FleetEntry( new Schiffe.Core.Fleets.ShipClassDef( "tiny", 1 ), 40 ) );
		Assert.ThrowsExactly<ArgumentException>( () => OnlineSession.CreateHost( new MatchConfigMessage( "m", "open_sea", huge, 1 ), clock, random ) );
		var tooBig = RuleSetPresets.Classic();
		tooBig.Fleet.Add( new FleetEntry( new Schiffe.Core.Fleets.ShipClassDef( "giant", 10 ), 9 ) );
		Assert.ThrowsExactly<ArgumentException>( () => OnlineSession.CreateHost( new MatchConfigMessage( "m", "open_sea", tooBig, 1 ), clock, random ) );
	}

	[TestMethod]
	public void SubmitFleetAndFireAreGuarded()
	{
		var link = new Link( RuleSetPresets.Classic(), "archipelago" );
		Assert.ThrowsExactly<InvalidOperationException>( () => link.Host.Receive( new Ping( 1 ) ) );
		Assert.ThrowsExactly<InvalidOperationException>( () => { link.Host.Begin(); link.Host.Begin(); } );
		link.Guest.Begin();
		link.Pump();
		Assert.IsFalse( link.Host.SubmitFleet( new Schiffe.Core.Fleets.Fleet( Array.Empty<Schiffe.Core.Fleets.ShipPlacement>() ) ), "not in placement" );
		Assert.AreEqual( RejectReason.WrongPhase, link.Host.TryFire( new[] { new Coord( 0, 0 ) } ).Reason );

		Assert.IsFalse( link.Host.SubmitFleet( new Schiffe.Core.Fleets.Fleet( Array.Empty<Schiffe.Core.Fleets.ShipPlacement>() ) ), "empty fleet" );
		Assert.IsTrue( link.Host.SubmitFleet( PlaceOnly( link ) ) );
		Assert.IsFalse( link.Host.SubmitFleet( PlaceOnly( link ) ), "second submit" );
	}

	private static Schiffe.Core.Fleets.Fleet PlaceOnly( Link l )
	{
		Assert.IsTrue( Schiffe.Core.Fleets.RandomPlacer.TryPlace( l.Grid, l.Rules, new DeterministicRng( 3 ), out var f ) );
		return f;
	}

	[TestMethod]
	public void FireIsValidatedBeforeItIsSent()
	{
		var link = new Link( RuleSetPresets.Classic(), "archipelago" );
		link.Begin();
		link.PlaceBoth();
		var shooter = link[link.Host.Match!.CurrentSeat];
		var other = link[1 - shooter.LocalSeat];
		Assert.AreEqual( RejectReason.NotYourTurn, other.TryFire( new[] { new Coord( 0, 0 ) } ).Reason );
		Assert.AreEqual( RejectReason.WrongShotCount, shooter.TryFire( new[] { new Coord( 0, 0 ), new Coord( 1, 0 ) } ).Reason );
		Assert.AreEqual( RejectReason.OutOfGrid, shooter.TryFire( new[] { new Coord( 50, 0 ) } ).Reason );
		Assert.AreEqual( RejectReason.OnLand, shooter.TryFire( new[] { new Coord( 1, 1 ) } ).Reason ); // B2
		Assert.IsTrue( shooter.TryFire( new[] { new Coord( 0, 0 ) } ).IsAccepted );
		link.Pump();
		// answered: the next turn belongs to someone, and A1 is spent
		var again = link[link.Host.Match.CurrentSeat];
		Assert.IsTrue( again.TryFire( new[] { new Coord( 0, 0 ) } ).IsAccepted );
		link.Pump();
		Assert.AreEqual( RejectReason.AlreadyShot, shooter.TryFire( new[] { new Coord( 0, 0 ) } ).Reason );
	}

	[TestMethod]
	public void SalvoVolleyValidation()
	{
		var link = new Link( RuleSetPresets.Salvo(), "open_sea" );
		link.Begin();
		link.PlaceBoth();
		var shooter = link[link.Host.Match!.CurrentSeat];
		Assert.AreEqual( RejectReason.DuplicateTarget, shooter.TryFire( Enumerable.Repeat( new Coord( 0, 0 ), 5 ).ToArray() ).Reason );
		Assert.IsTrue( shooter.TryFire( Enumerable.Range( 0, 5 ).Select( i => new Coord( i, 0 ) ).ToArray() ).IsAccepted );
		Assert.AreEqual( RejectReason.WrongPhase, shooter.TryFire( new[] { new Coord( 0, 5 ) } ).Reason, "volley already in the air" );
	}

	[TestMethod]
	public void PlacementTimerAutoPlacesAndTheMatchStarts()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		link.Place( 0, 4 );
		link.Advance( 89 );
		Assert.IsNull( link.Guest.Result, link.Guest.Result?.Detail );
		Assert.AreEqual( OnlineSessionPhase.Placement, link.Guest.Phase );
		link.Advance( 2 );
		Assert.IsNull( link.Guest.Result, link.Guest.Result?.Detail );
		Assert.IsTrue( link.Events[1].OfType<FleetAutoPlaced>().Any(), "guest was auto-placed" );
		Assert.IsFalse( link.Events[0].OfType<FleetAutoPlaced>().Any() );
		Assert.AreEqual( OnlineSessionPhase.Battle, link.Host.Phase );
		Assert.AreEqual( OnlineSessionPhase.Battle, link.Guest.Phase );
		Assert.IsNotNull( link.Guest.LocalFleet );
	}

	private static RuleSet Choosing( RuleSet rules )
	{
		rules.OfferChoice();
		return rules;
	}

	/// <summary>The placement timer uses the ships chosen so far, and the standard fleet if they are not legal or nothing can be chosen.</summary>
	[TestMethod]
	public void PlacementTimerPlacesTheChosenShips()
	{
		foreach ( var fleet in Choosing( RuleSetPresets.FleetOrders() ).LegalFleets() )
		{
			var link = new Link( Choosing( RuleSetPresets.FleetOrders() ), "archipelago" );
			link.Host.ChosenShips = () => fleet;
			link.Guest.ChosenShips = () => new List<ShipClassDef> { RuleSetPresets.Frigate, RuleSetPresets.Frigate };
			link.Begin();
			link.Advance( 91 );
			Assert.IsTrue( link.Events[0].OfType<FleetAutoPlaced>().Any() );
			CollectionAssert.AreEqual( fleet.Select( s => s.Id ).ToList(), link.Host.LocalFleet!.Ships.Select( s => s.ClassId ).ToList() );
			CollectionAssert.AreEqual( link.Rules.ExpandFleet().Select( s => s.Id ).ToList(), link.Guest.LocalFleet!.Ships.Select( s => s.ClassId ).ToList() );
			link.RunToEnd( begin: false, place: false );
			Assert.IsTrue( link.Host.Result!.Verified && link.Guest.Result!.Verified, link.Host.Result.Detail );
		}

		var fixedFleet = new Link( RuleSetPresets.FleetOrders(), "open_sea" );
		fixedFleet.Host.ChosenShips = () => Choosing( RuleSetPresets.FleetOrders() ).LegalFleets()[^1];
		fixedFleet.Begin();
		fixedFleet.Advance( 91 );
		CollectionAssert.AreEqual( fixedFleet.Rules.ExpandFleet().Select( s => s.Id ).ToList(), fixedFleet.Host.LocalFleet!.Ships.Select( s => s.ClassId ).ToList() );
	}

	[TestMethod]
	public void OtherShipsCanBeChosenAfterTakingReadyBack()
	{
		var link = new Link( Choosing( RuleSetPresets.FleetOrders() ), "open_sea" );
		link.Begin();
		foreach ( var fleet in link.Rules.LegalFleets() )
		{
			link.Place( 0, 4, fleet );
			Assert.IsTrue( link.Host.WithdrawFleet() );
			link.Pump();
		}

		var last = link.Rules.LegalFleets()[^1];
		link.Place( 0, 4, last );
		link.Place( 1, 5 );
		link.RunToEnd( begin: false, place: false );
		Assert.IsTrue( link.Host.Result!.Verified && link.Guest.Result!.Verified, link.Host.Result.Detail );
		CollectionAssert.AreEquivalent( last.Select( s => s.Id ).ToList(), link.Guest.OpponentFleet!.Select( s => s.ClassId ).ToList() );
	}

	/// <summary>Every legal fleet of every rule set, against another one: no order outside Fleet Orders, and both sides verify.</summary>
	[TestMethod]
	[DataRow( "classic" )]
	[DataRow( "salvo" )]
	[DataRow( "full_fleet" )]
	[DataRow( "fleet_orders" )]
	public void EveryLegalFleetPlaysAndVerifiesInEveryRuleSet( string id )
	{
		var fleets = Choosing( RuleSetPresets.All().Single( r => r.Id == id ) ).LegalFleets();
		Assert.IsTrue( fleets.Count > 1 );
		for ( var i = 0; i < fleets.Count; i++ )
		{
			var rules = Choosing( RuleSetPresets.All().Single( r => r.Id == id ) );
			var link = new Link( rules, "open_sea", $"choice-{i}", (ulong)i, (ulong)i + 30 );
			link.Begin();
			link.Place( 0, 3 + (ulong)i, fleets[i] );
			link.Place( 1, 4 + (ulong)i, fleets[(i + 1) % fleets.Count] );
			link.RunToEnd( AiDifficulty.Hard, AiDifficulty.Hard, begin: false, place: false );
			Assert.IsTrue( link.Host.Result!.Verified && link.Guest.Result!.Verified, link.Host.Result.Detail );
			CollectionAssert.AreEquivalent( link.Host.LocalFleet!.Ships.ToList(), link.Guest.OpponentFleet!.ToList() );
			CollectionAssert.AreEquivalent( link.Guest.LocalFleet!.Ships.ToList(), link.Host.OpponentFleet!.ToList() );
			Assert.IsTrue( rules.FleetOrders || !link.Sent.Any( s => s.Message is OrderMessage or SonarAnswer ) );
		}
	}

	/// <summary>
	/// The same match with other classes in the same places: until a ship acts or sinks, everything the opponent gets is the same but for the salted
	/// hashes. The number of a sunk ship tells nothing either: every class gets every number.
	/// </summary>
	[TestMethod]
	public void NothingTellsTheChoiceBeforeAShipActsOrSinks()
	{
		string? expected = null;
		foreach ( var fleet in Choosing( RuleSetPresets.FleetOrders() ).LegalFleets() )
		{
			var link = new Link( Choosing( RuleSetPresets.FleetOrders() ), "open_sea" );
			link.Begin();
			link.Place( 0, 4, fleet );
			link.Place( 1, 5 );
			foreach ( var c in link.Grid.WaterCells )
			{
				var seat = link.Host.Match!.CurrentSeat;
				if ( seat == 0 )
				{
					link.Host.TryFire( new[] { link.Grid.WaterCells.First( t => link.Host.Match.TargetBoardOf( 0 ).CanTarget( t ) && link.Guest.LocalFleet!.ShipIndexAt( t ) < 0 ) } );
				}
				else if ( link.Guest.Match!.TargetBoardOf( 1 ).CanTarget( c ) && (link.Host.LocalFleet!.ShipIndexAt( c ) is var i && (i < 0 || c != link.Host.LocalFleet[i].Cells[^1])) )
				{
					link.Guest.TryFire( new[] { c } );
				}

				link.Pump();
			}

			Assert.IsTrue( link.Sent.Any( s => s.Message is Answer { Outcome: ShotOutcome.Hit } ) && !link.Sent.Any( s => s.Message is Answer { Outcome: ShotOutcome.Sunk } ) );
			var said = string.Join( ' ', link.Sent.Where( s => s.From == 0 ).Select( s => s.Message is FleetCommitmentMessage or CoinTossCommit or CoinTossReveal
				? $"{s.Message.GetType().Name}:{MessageCodec.Encode( s.Message ).Length}" : Convert.ToHexString( MessageCodec.Encode( s.Message ) ) ) );
			Assert.AreEqual( expected ??= said, said );
		}

		var numbers = new HashSet<(string Class, int Number)>();
		for ( ulong seed = 1; seed <= 60; seed++ )
		{
			var link = new Link( Choosing( RuleSetPresets.Classic() ), "open_sea", "numbers", seed, seed );
			link.Begin();
			link.Place( 0, seed );
			link.Place( 1, seed + 1, link.Rules.LegalFleets()[^1] );
			link.RunToEnd( AiDifficulty.Hard, AiDifficulty.Hard, begin: false, place: false );
			foreach ( var r in link.Sent.Select( s => s.Message ).OfType<Answer>().Where( a => a.Reveal is not null ).Select( a => a.Reveal! ) )
			{
				Assert.IsTrue( ShipPlacement.TryFromCanonicalBytes( r.PlacementBytes, out var ship ) );
				numbers.Add( (ship.ClassId.Value, r.ShipIndex) );
			}
		}

		foreach ( var ships in numbers.GroupBy( n => n.Class ) )
		{
			Assert.AreEqual( 5, ships.Count(), ships.Key );
		}

		Assert.AreEqual( 7, numbers.Select( n => n.Class ).Distinct().Count() );
	}

	[TestMethod]
	public void AReadyFleetCanBeTakenBackAndPlacedAgain()
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			var link = new Link( RuleSetPresets.FleetOrders(), "archipelago" );
			link.Begin();
			Assert.IsFalse( link[seat].WithdrawFleet(), "nothing to take back" );
			for ( ulong round = 0; round < 3; round++ )
			{
				link.Place( seat, 4 + round );
				Assert.IsTrue( link[1 - seat].OpponentCommitted );
				Assert.IsTrue( link[seat].WithdrawFleet() );
				Assert.IsFalse( link[seat].WithdrawFleet(), "already asked" );
				link.Pump();
				Assert.IsNull( link[seat].LocalFleet );
				Assert.IsFalse( link[1 - seat].OpponentCommitted );
			}

			Assert.AreEqual( 3, link.Events[seat].OfType<FleetWithdrawn>().Count() );
			link.PlaceBoth();
			Assert.IsFalse( link[seat].WithdrawFleet(), "the match is on" );
			link.RunToEnd( begin: false, place: false );
			Assert.IsTrue( link.Host.Result!.Verified && link.Guest.Result!.Verified, link.Host.Result.Detail );
		}
	}

	[TestMethod]
	public void TakingReadyBackWhileTheOpponentGetsReadyStartsTheMatch()
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			var link = new Link( RuleSetPresets.Classic(), "open_sea" );
			link.Begin();
			var fleet = link.Place( seat, 4 );
			Assert.IsTrue( link[seat].WithdrawFleet() );
			link.Place( 1 - seat, 5 ); // committed before the withdrawal is delivered
			Assert.AreEqual( OnlineSessionPhase.Battle, link.Host.Phase, link.Host.Result?.Detail );
			Assert.AreEqual( OnlineSessionPhase.Battle, link.Guest.Phase, link.Guest.Result?.Detail );
			Assert.AreSame( fleet, link[seat].LocalFleet );
			Assert.IsFalse( link.Events[seat].OfType<FleetWithdrawn>().Any() );
		}
	}

	[TestMethod]
	public void AFleetTakenBackAsTheTimeRunsOutIsKept()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		var fleet = link.Place( 0, 4 );
		link.Advance( 89 );
		Assert.IsTrue( link.Host.WithdrawFleet() );
		link.Clock.Advance( 2 );
		link.Pump();
		Assert.AreSame( fleet, link.Host.LocalFleet );
		Assert.IsFalse( link.Host.WithdrawFleet(), "no time left" );
		link.Advance( 2 );
		Assert.AreEqual( OnlineSessionPhase.Battle, link.Host.Phase, link.Host.Result?.Detail );
		Assert.IsFalse( link.Events[0].OfType<FleetAutoPlaced>().Any() );
	}

	[TestMethod]
	public void WithdrawalsOutOfOrderAreViolations()
	{
		foreach ( var m in new OnlineMessage[] { new FleetWithdraw(), new FleetWithdrawAccepted() } )
		{
			var link = new Link( RuleSetPresets.Classic(), "open_sea" );
			link.Begin();
			link.Host.Receive( m );
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Host.Result!.Reason );

			link = new Link( RuleSetPresets.Classic(), "open_sea" );
			link.Begin();
			link.PlaceBoth();
			link.Guest.Receive( m );
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Guest.Result!.Reason, "in battle" );
		}
	}

	[TestMethod]
	public void BothPlayersTimingOutInPlacementStillStarts()
	{
		var link = new Link( RuleSetPresets.FullFleet(), "open_sea" );
		link.Begin();
		link.Advance( 91 );
		Assert.AreEqual( OnlineSessionPhase.Battle, link.Host.Phase );
		Assert.AreEqual( OnlineSessionPhase.Battle, link.Guest.Phase );
	}

	[TestMethod]
	public void OpponentThatNeverCommitsLosesAfterTheGracePeriod()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		link.Filter = ( from, m ) => from == 1 && m is FleetCommitmentMessage or CoinTossCommit or CoinTossReveal ? null : m;
		link.Place( 0, 4 );
		link.Advance( 99 );
		Assert.IsNull( link.Host.Result );
		link.Advance( 2 );
		Assert.AreEqual( OnlineEndReason.Timeout, link.Host.Result!.Reason );
		Assert.AreEqual( 0, link.Host.Result.Winner );
		Assert.AreEqual( MatchPhase.Finished, link.Host.Match!.Phase );
	}

	private static Link Battle( RuleSet? rules = null, string map = "open_sea" )
	{
		var link = new Link( rules ?? RuleSetPresets.Classic(), map );
		link.Begin();
		link.PlaceBoth();
		Assert.AreEqual( OnlineSessionPhase.Battle, link.Host.Phase );
		return link;
	}

	[TestMethod]
	public void TurnTimeoutSkipsTheTurnOnBothSides()
	{
		var link = Battle();
		var idle = link.Host.Match!.CurrentSeat;
		link.Advance( 44 );
		Assert.AreEqual( idle, link.Host.Match.CurrentSeat );
		link.Advance( 2 );
		Assert.AreEqual( 1 - idle, link.Host.Match.CurrentSeat );
		Assert.AreEqual( 1 - idle, link.Guest.Match!.CurrentSeat );
		Assert.IsNull( link.Host.Result );
		var timeouts = link.Events[1].OfType<MatchEventRaised>().Select( e => e.Event ).OfType<TurnStarted>().Where( t => t.Cause == TurnCause.Timeout );
		Assert.AreEqual( 1, timeouts.Count() );
	}

	[TestMethod]
	public void ThreeTimeoutsInARowForfeitTheSeat()
	{
		foreach ( var idle in new[] { 0, 1 } )
		{
			var link = Battle();
			var ai = new IAiStrategy?[2];
			ai[1 - idle] = AiFactory.Create( AiDifficulty.Easy );
			var rng = new[] { new DeterministicRng( 1 ), new DeterministicRng( 2 ) };
			for ( var step = 0; step < 400 && link.Host.Result is null; step++ )
			{
				link.PlayOnce( ai, rng );
				link.Advance( 1 );
			}

			foreach ( var s in new[] { link.Host, link.Guest } )
			{
				Assert.AreEqual( OnlineEndReason.Timeout, s.Result!.Reason, $"idle {idle}" );
				Assert.AreEqual( 1 - idle, s.Result.Winner );
			}

			Assert.AreEqual( 2, link.Events[0].OfType<MatchEventRaised>().Count( e => e.Event is TurnStarted { Cause: TurnCause.Timeout } ), "two skips, then the forfeit" );
		}
	}

	private static void FireAnywhere( Link link, int seat )
	{
		var s = link[seat];
		var board = s.Match!.TargetBoardOf( seat );
		var cell = board.Shape.AllCells.First( c => board.CanTarget( c ) );
		Assert.IsTrue( s.TryFire( new[] { cell } ).IsAccepted );
		link.Pump();
	}

	[TestMethod]
	public void FiringResetsTheTimeoutCount()
	{
		var link = Battle();
		var a = link.Host.Match!.CurrentSeat;
		var b = 1 - a;
		link.Advance( 46 ); // a: timeout 1
		FireAnywhere( link, b );
		link.Advance( 46 ); // a: timeout 2
		FireAnywhere( link, b );
		Assert.IsNull( link.Host.Result );
		FireAnywhere( link, a ); // resets a's count
		FireAnywhere( link, b );
		link.Advance( 46 ); // a: timeout 1 again
		FireAnywhere( link, b );
		link.Advance( 46 ); // a: timeout 2 again
		Assert.IsNull( link.Host.Result );
		Assert.IsNull( link.Guest.Result );
		FireAnywhere( link, b );
		link.Advance( 46 ); // a: the third timeout of this new run
		Assert.IsNotNull( link.Host.Result, "a fresh run of three in a row forfeits" );
	}

	[TestMethod]
	public void GuestVolleyThatRacesTheTimeoutNoticeIsDropped()
	{
		var link = Battle();
		if ( link.Host.Match!.CurrentSeat != 1 )
		{
			// make it the guest's turn: the host times out once
			link.Advance( 46 );
		}

		Assert.AreEqual( 1, link.Host.Match.CurrentSeat );
		var held = new List<OnlineMessage>();
		link.Filter = ( from, m ) =>
		{
			if ( from == 1 && m is Fire )
			{
				held.Add( m );
				return null;
			}

			return m;
		};

		link.Advance( 40 );
		Assert.IsTrue( link.Guest.TryFire( new[] { new Coord( 0, 0 ) } ).IsAccepted );
		link.Pump();
		Assert.AreEqual( 1, held.Count );
		Assert.AreEqual( RejectReason.WrongPhase, link.Guest.TryFire( new[] { new Coord( 1, 0 ) } ).Reason, "volley pending" );
		link.Advance( 6 ); // the host's timer runs out before the volley arrives
		Assert.AreEqual( 0, link.Host.Match.CurrentSeat );
		Assert.AreEqual( 0, link.Guest.Match!.CurrentSeat );
		link.Filter = null;
		link.Host.Receive( held[0] ); // stale: ignored, not a violation
		link.Pump();
		Assert.IsNull( link.Host.Result );
		Assert.IsNull( link.Guest.Result );
		Assert.AreEqual( 0, link.Guest.Match.TargetBoardOf( 1 ).ShotsFired );
	}

	[TestMethod]
	public void GuestRejectsATimeoutNoticeThatCameTooEarly()
	{
		var link = Battle();
		var current = link.Host.Match!.CurrentSeat;
		link.Guest.Receive( new TimeoutNotice( current, link.Host.Match.TurnNumber, 1 ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Guest.Result!.Reason );
		Assert.AreEqual( 1, link.Guest.Result.Winner );
		Assert.AreEqual( 0, link.Guest.Result.Culprit );
	}

	[TestMethod]
	public void HostRejectsATimeoutNotice()
	{
		var link = Battle();
		link.Host.Receive( new TimeoutNotice( 1, 1, 1 ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Host.Result!.Reason );
	}

	[TestMethod]
	public void SilentHostFreezesNobody()
	{
		var link = Battle();
		// the host stops talking and ticking altogether but the "connection" stays up (pings from the guest only)
		link.Filter = ( from, m ) => from == 0 ? null : m;
		for ( var i = 0; i < 100 && link.Guest.Result is null; i++ )
		{
			link.Clock.Advance( 1 );
			link.Guest.Tick();
			link.Pump();
		}

		Assert.IsNotNull( link.Guest.Result );
		Assert.AreEqual( 1, link.Guest.Result.Winner );
	}

	[TestMethod]
	public void StallingDefenderLosesAfterTheResponseTime()
	{
		var link = Battle();
		link.Filter = ( from, m ) => m is Answer ? null : m;
		var shooter = link[link.Host.Match!.CurrentSeat];
		Assert.IsTrue( shooter.TryFire( new[] { new Coord( 0, 0 ) } ).IsAccepted );
		link.Pump();
		link.Advance( 14 );
		Assert.IsNull( shooter.Result );
		link.Advance( 2 );
		Assert.AreEqual( OnlineEndReason.Timeout, shooter.Result!.Reason );
		Assert.AreEqual( shooter.LocalSeat, shooter.Result.Winner );
	}

	[TestMethod]
	public void DisconnectGraceThenForfeit()
	{
		var link = Battle();
		link.Host.PeerDisconnected();
		link.Host.PeerDisconnected(); // idempotent
		link.Pump();
		Assert.IsTrue( link.Host.PeerLost );
		Assert.AreEqual( 1, link.Events[0].OfType<PeerConnectionLost>().Count() );
		link.Advance( 29, tickGuest: false );
		Assert.IsNull( link.Host.Result );
		link.Advance( 2, tickGuest: false );
		Assert.AreEqual( OnlineEndReason.Disconnect, link.Host.Result!.Reason );
		Assert.AreEqual( 0, link.Host.Result.Winner );
	}

	[TestMethod]
	public void ReconnectWithinGraceKeepsTheMatch()
	{
		var link = Battle();
		link.Guest.PeerDisconnected();
		link.Advance( 20, tickGuest: false );
		link.Guest.PeerReconnected();
		link.Guest.PeerReconnected(); // idempotent
		Assert.IsFalse( link.Guest.PeerLost );
		link.Advance( 40 );
		Assert.IsNull( link.Guest.Result );
		Assert.IsTrue( link.Events[1].OfType<PeerRestored>().Any() );

		// a message from the peer restores the connection as well
		link.Host.PeerDisconnected();
		link.Advance( 5 );
		link.Host.Receive( new Ping( 1 ) );
		Assert.IsFalse( link.Host.PeerLost );
	}

	[TestMethod]
	public void SilenceStartsTheGraceAndForfeitsAfterwards()
	{
		var link = Battle();
		link.Filter = ( from, m ) => from == 1 ? null : m;
		link.Advance( 14, tickGuest: false );
		Assert.IsFalse( link.Host.PeerLost );
		link.Advance( 2, tickGuest: false );
		Assert.IsTrue( link.Host.PeerLost );
		link.Advance( 31, tickGuest: false );
		Assert.AreEqual( OnlineEndReason.Disconnect, link.Host.Result!.Reason );
	}

	[TestMethod]
	public void DisconnectBeforeTheMatchStartedEndsTheSession()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Host.Begin();
		link.Guest.Begin();
		link.Filter = ( _, _ ) => null;
		link.Host.PeerDisconnected();
		link.Advance( 31, tickGuest: false );
		Assert.AreEqual( OnlineEndReason.Disconnect, link.Host.Result!.Reason );
		Assert.IsNull( link.Host.Match );
	}

	[TestMethod]
	public void HandshakeStallEndsTheSession()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Host.Begin();
		link.Filter = ( _, _ ) => null;
		link.Advance( 29, tickGuest: false );
		Assert.IsNull( link.Host.Result );
		link.Advance( 2, tickGuest: false );
		Assert.AreEqual( OnlineEndReason.Timeout, link.Host.Result!.Reason );
	}

	[TestMethod]
	[DataRow( 7 )] // without chosen fleets
	[DataRow( OnlineProtocol.Version + 1 )]
	public void ProtocolVersionMismatchEndsBothSessionsWithoutAWinner( int version )
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Filter = ( from, m ) => m is Hello ? new Hello( version ) : m;
		link.Begin();
		foreach ( var s in new[] { link.Host, link.Guest } )
		{
			Assert.AreEqual( OnlineEndReason.VersionMismatch, s.Result!.Reason );
			Assert.AreEqual( -1, s.Result.Winner );
		}

		Assert.IsFalse( link.Guest.RequestRematch() );
	}

	[TestMethod]
	public void GuestRefusesBadConfigs()
	{
		foreach ( var variant in new[] { "map", "rules", "timers", "fit" } )
		{
			var rules = RuleSetPresets.Classic();
			rules.TurnTimerSeconds = 45;
			rules.PlacementTimerSeconds = 90;
			var map = "open_sea";
			switch ( variant )
			{
				case "map": map = "mars"; break;
				case "rules": rules.Fleet.Clear(); break;
				case "timers": rules.TurnTimerSeconds = null; break;
				case "fit": rules.Fleet.Add( new FleetEntry( new Schiffe.Core.Fleets.ShipClassDef( "giant", 10 ), 9 ) ); break;
			}

			var guest = OnlineSession.CreateGuest( new ManualClock(), new DeterministicByteSource( 1 ) );
			guest.Begin();
			guest.Receive( new Hello( OnlineProtocol.Version ) );
			guest.Receive( new MatchConfigMessage( "m", map, rules, 1 ) );
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, guest.Result!.Reason, variant );
			Assert.AreEqual( 1, guest.Result.Winner );
			Assert.IsNull( guest.Match );
		}
	}

	[TestMethod]
	public void ConcedingEndsTheMatchForBoth()
	{
		var link = Battle();
		link.Guest.Concede();
		link.Guest.Concede(); // second call is a no-op
		link.Pump();
		Assert.AreEqual( OnlineEndReason.Forfeit, link.Host.Result!.Reason );
		Assert.AreEqual( 0, link.Host.Result.Winner );
		Assert.AreEqual( 0, link.Guest.Result!.Winner );
		Assert.AreEqual( FinishReason.Forfeit, link.Host.Match!.Reason );
		Assert.IsFalse( link.Host.Result.Verified );
	}

	[TestMethod]
	public void ConcedingDuringPlacementWorks()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		link.Host.Concede();
		link.Pump();
		Assert.AreEqual( 1, link.Guest.Result!.Winner );
		Assert.AreEqual( OnlineEndReason.Forfeit, link.Guest.Result.Reason );
	}

	[TestMethod]
	public void RematchNeedsBothSidesAndCrossedRequestsAgree()
	{
		var link = Battle();
		Assert.IsFalse( link.Host.RequestRematch(), "not over yet" );
		Assert.IsFalse( link.Host.AcceptRematch() );
		link.Guest.Concede();
		link.Pump();

		Assert.IsTrue( link.Host.RequestRematch() );
		Assert.IsTrue( link.Host.RequestRematch(), "idempotent" );
		link.Pump();
		Assert.IsTrue( link.Events[1].OfType<RematchRequested>().Any() );
		Assert.IsFalse( link.Events[1].OfType<RematchAgreed>().Any() );
		Assert.IsTrue( link.Guest.AcceptRematch() );
		link.Pump();
		Assert.IsTrue( link.Events[1].OfType<RematchAgreed>().Any() );
		Assert.IsTrue( link.Events[0].OfType<RematchAgreed>().Any() );

		// crossed requests
		var other = Battle();
		other.Host.Concede();
		other.Pump();
		other.Filter = ( _, m ) => m is RematchRequest ? null : m;
		other.Host.RequestRematch();
		other.Guest.RequestRematch();
		other.Pump();
		other.Host.Receive( new RematchRequest() );
		other.Pump();
		Assert.IsTrue( other.Events[0].OfType<RematchAgreed>().Any() );

		// guest asks first, host answers with a plain request: that counts as acceptance
		var third = Battle();
		third.Host.Concede();
		third.Pump();
		third.Guest.RequestRematch();
		third.Pump();
		Assert.IsTrue( third.Host.RequestRematch() );
		third.Pump();
		Assert.IsTrue( third.Events[1].OfType<RematchAgreed>().Any() );
	}

	[TestMethod]
	public void PeerVerdictIsRecordedAndCompared()
	{
		var link = Battle();
		link.Guest.Concede();
		link.Pump();
		Assert.IsNotNull( link.Host.PeerVerdict );
		Assert.IsTrue( link.Events[0].OfType<PeerVerdictReceived>().Single().Agrees );
		link.Host.Receive( new Verdict( 1, OnlineEndReason.Cheating, 0 ) );
		link.Pump();
		Assert.IsFalse( link.Events[0].OfType<PeerVerdictReceived>().Last().Agrees );
		Assert.AreEqual( 0, link.Host.Result!.Winner, "advisory only" );
	}

	[TestMethod]
	public void MessagesAfterTheEndAreIgnored()
	{
		var link = Battle();
		link.Guest.Concede();
		link.Pump();
		var before = link.Host.Result;
		link.Host.Receive( new Fire( 1, new[] { new Coord( 0, 0 ) } ) );
		link.Host.ReceiveBytes( new byte[] { 0xFF } );
		link.Host.Receive( new RematchAccept() );
		link.Host.Tick();
		Assert.AreSame( before, link.Host.Result );
		Assert.AreEqual( OnlineSessionPhase.Finished, link.Host.Phase );
	}

	[TestMethod]
	public void RuleCombinationsWithoutTimersAreRefusedByTheGuestButTheHostFillsThem()
	{
		var rules = RuleSetPresets.Classic();
		rules.TurnTimerSeconds = 20;
		rules.PlacementTimerSeconds = 30;
		var link = new Link( rules, "open_sea" );
		link.Begin();
		link.PlaceBoth();
		var idle = link.Host.Match!.CurrentSeat;
		link.Advance( 21 );
		Assert.AreNotEqual( idle, link.Host.Match.CurrentSeat, "the custom 20 s turn timer applies" );
	}
}
