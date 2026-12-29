using System.Text;
using Schiffe.Core.Ai;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Tests;

/// <summary>Fleet Orders over the protocol: honest matches verify, and every kind of lie loses the match.</summary>
[TestClass]
public class FleetOrdersOnlineTests
{
	private static Link Honest( ulong seed, string map = "open_sea", List<ShipClassDef>? host = null, List<ShipClassDef>? guest = null )
	{
		var link = new Link( Rules(), map, $"orders-{seed}", seed, seed + 50 );
		link.Begin();
		link.Place( 0, seed * 7, host );
		link.Place( 1, (seed * 7) + 1, guest );
		link.RunToEnd( AiDifficulty.Hard, AiDifficulty.Hard, begin: false, place: false );
		return link;
	}

	private static RuleSet Rules()
	{
		var rules = RuleSetPresets.FleetOrders();
		rules.OfferChoice();
		return rules;
	}

	/// <summary>Carrier, battlecruiser, frigate, submarine, destroyer.</summary>
	private static List<ShipClassDef> NewShips() => Rules().FleetOf( new[] { "carrier", "battlecruiser", "frigate", "submarine", "destroyer" } )!;

	/// <summary>
	/// The guest (seat 1) lies through <paramref name="tamper"/>; the honest host must win and name the culprit. <paramref name="ships"/>: what both
	/// play with. <paramref name="search"/>: the lie may also break the match in another way, so further matches are tried until it is caught as expected.
	/// <paramref name="when"/>: asked before every message of the liar.
	/// </summary>
	private static void Lie( Func<OnlineMessage, OnlineMessage?> tamper, OnlineEndReason reason, string? detail = null, AiDifficulty liar = AiDifficulty.Hard, bool always = false,
		List<ShipClassDef>? ships = null, bool search = false, Func<Link, bool>? when = null )
	{
		for ( ulong seed = 1; seed <= 60; seed++ )
		{
			var lied = false;
			var link = new Link( Rules(), "open_sea", $"lie-{seed}", seed, seed + 9 );
			link.Filter = ( from, m ) =>
			{
				if ( from != 1 || (lied && !always) || when?.Invoke( link ) == false || tamper( m ) is not { } changed )
				{
					return m;
				}

				lied = true;
				return changed;
			};
			link.Begin();
			link.Place( 0, seed * 11, ships );
			link.Place( 1, (seed * 11) + 1, ships );
			var rounds = 0; // a lie can leave each side waiting for the other
			link.RunToEnd( AiDifficulty.Hard, liar, () => link.Host.Result is not null || (search && (link.Guest.Result is not null || rounds++ > 1000)), begin: false, place: false );
			if ( !lied || (search && link.Host.Result is null) )
			{
				continue;
			}

			var r = link.Host.Result!;
			Assert.AreEqual( 0, r.Winner );
			if ( search && (r.Reason != reason || !r.Detail.Contains( detail ?? "" )) )
			{
				continue;
			}

			Assert.AreEqual( reason, r.Reason, r.Detail );
			Assert.AreEqual( 1, r.Culprit );
			Assert.IsFalse( r.Verified );
			if ( detail is not null )
			{
				StringAssert.Contains( r.Detail, detail );
			}

			return;
		}

		Assert.Fail( "the lie was never told" );
	}

	[TestMethod]
	[DataRow( "open_sea" )]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	public void HonestMatchesAreVerifiedOnBothSides( string map )
	{
		var kinds = new HashSet<OrderKind>();
		for ( ulong seed = 1; seed <= 6; seed++ )
		{
			var link = Honest( seed, map );
			foreach ( var s in new[] { link.Host, link.Guest } )
			{
				Assert.IsTrue( s.Result!.Verified, s.Result.Detail );
				Assert.AreEqual( OnlineEndReason.FleetDestroyed, s.Result.Reason );
			}

			Assert.AreEqual( link.Host.Match!.ToRecord().ToJson(), link.Guest.Match!.ToRecord().ToJson(), "both peers logged the same match" );
			kinds.UnionWith( link.Host.Match.Commands.OfType<GiveOrderCommand>().Select( c => c.Order.Kind ) );
		}

		Assert.AreEqual( 5, kinds.Count, "every order was used" );
	}

	/// <summary>Every legal fleet on both sides, with all orders of its ships and none of the others.</summary>
	[TestMethod]
	[DataRow( "open_sea" )]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	public void EveryLegalFleetGivesItsOrdersAndVerifies( string map )
	{
		var fleets = Rules().LegalFleets();
		var given = new HashSet<OrderKind>();
		foreach ( var fleet in fleets )
		{
			for ( ulong seed = 1; seed <= 4; seed++ )
			{
				var other = fleets[(int)seed];
				var link = Honest( seed, map, seed % 2 == 0 ? fleet : other, seed % 2 == 0 ? other : fleet );
				Assert.IsTrue( link.Host.Result!.Verified && link.Guest.Result!.Verified, link.Host.Result.Detail + link.Guest.Result!.Detail );
				Assert.AreEqual( link.Host.Match!.ToRecord().ToJson(), link.Guest.Match!.ToRecord().ToJson(), "both peers logged the same match" );
				foreach ( var order in link.Host.Match.Commands.OfType<GiveOrderCommand>() )
				{
					CollectionAssert.Contains( FleetOrders.Of( link[order.Seat].LocalFleet! ), order.Order.Kind );
					given.Add( order.Order.Kind );
				}
			}
		}

		Assert.AreEqual( FleetOrders.All.Length, given.Count, string.Join( ", ", given ) );
	}

	[TestMethod]
	public void AFalseSonarAnswerIsCaught()
	{
		Lie( m => m is SonarAnswer a ? new SonarAnswer( a.Distances.Select( d => d == 1 ? 2 : 1 ).ToList() ) : null, OnlineEndReason.Cheating, "answered a sonar", ships: NewShips(), search: true );
		Lie( m => m is SonarAnswer a && a.Distances.Any( d => d > 0 ) ? new SonarAnswer( a.Distances.Select( _ => -1 ).ToList() ) : null, OnlineEndReason.Cheating, "answered a sonar", ships: NewShips(), search: true );
	}

	[TestMethod]
	public void AnImpossibleSonarAnswerIsCaughtAtOnce()
	{
		Lie( m => m is SonarAnswer ? new SonarAnswer( new[] { 90 } ) : null, OnlineEndReason.Cheating, "sonar answer contradicts", ships: NewShips() );
		Lie( m => m is SonarAnswer ? new SonarAnswer( Array.Empty<int>() ) : null, OnlineEndReason.Cheating, "sonar answer contradicts", ships: NewShips() );
		Lie( m => m is Answer ? new SonarAnswer( new[] { 1 } ) : null, OnlineEndReason.ProtocolViolation, "sonar answer without a ping", ships: NewShips() );
		Lie( m => m is Fire ? new SonarAnswer( new[] { 1 } ) : null, OnlineEndReason.ProtocolViolation, "unsolicited sonar answer", ships: NewShips() );
	}

	[TestMethod]
	[DataRow( ShotOutcome.Hit, ShotOutcome.Miss )]
	[DataRow( ShotOutcome.Miss, ShotOutcome.Hit )]
	public void AFalseAnswerToABracketShellIsCaught( ShotOutcome real, ShotOutcome told )
		=> Lie( m => m is Answer a && a.Outcome == real ? a with { Outcome = told } : null, OnlineEndReason.Cheating, "", ships: NewShips(), search: true,
			when: link => link.Guest.Match?.Commands.LastOrDefault( c => c is FireCommand or GiveOrderCommand ) is GiveOrderCommand { Seat: 0, Order.Kind: OrderKind.Bracket } );

	/// <summary>
	/// The guest plays with <see cref="NewShips"/> but has committed to a battleship in place of the battlecruiser: the ship that fires the bracket is
	/// not in the fleet. Whatever it shows when that ship sinks, the host wins.
	/// </summary>
	[TestMethod]
	public void GivingTheOrderOfAShipThatIsNotInTheFleetIsCaught()
	{
		var details = new HashSet<string>();
		foreach ( var showsTheRealShip in new[] { false, true } )
		{
			for ( ulong seed = 1; seed <= 40; seed++ )
			{
				var link = Pretend( seed, s => s.ClassId == RuleSetPresets.Battlecruiser.Id ? As( s, RuleSetPresets.Battleship ) : s, showsTheRealShip );
				if ( link.Host.Result is { Reason: OnlineEndReason.Cheating } r )
				{
					Assert.AreEqual( 0, r.Winner );
					Assert.AreEqual( 1, r.Culprit );
					details.Add( r.Detail );
				}
				else
				{
					Assert.IsFalse( link.Host.Result!.Verified && link.Host.Match!.Commands.OfType<GiveOrderCommand>().Any( c => c.Seat == 1 && c.Order.Kind == OrderKind.Bracket ), "a bracket went through" );
				}
			}
		}

		Assert.IsTrue( details.Any( d => d.Contains( "gave Bracket without a battleship" ) || d.Contains( "gave Bracket without a battlecruiser" ) ), string.Join( "; ", details ) );
		Assert.IsTrue( details.Any( d => d.Contains( "CommitmentMismatch" ) ), string.Join( "; ", details ) );
	}

	/// <summary>Two frigates have the right sizes, but no legal fleet has them: the final reveal shows it, or a torpedo after both have sunk.</summary>
	[TestMethod]
	public void AFleetThatCannotBeChosenIsCaught()
	{
		var details = new HashSet<string>();
		for ( ulong seed = 1; seed <= 30; seed++ )
		{
			var result = Pretend( seed, s => s.ClassId == RuleSetPresets.Submarine.Id ? As( s, RuleSetPresets.Frigate ) : s, false ).Host.Result!;
			Assert.IsFalse( result.Verified );
			if ( result.Reason != OnlineEndReason.FleetDestroyed ) // the guest won or was found out; an honest loss is checked too
			{
				Assert.AreEqual( 1, result.Culprit );
				Assert.AreEqual( 0, result.Winner );
			}

			details.Add( result.Detail );
		}

		Assert.IsTrue( details.Any( d => d.Contains( "final verification failed" ) ), string.Join( "; ", details ) );
	}

	private static ShipPlacement As( ShipPlacement s, ShipClassDef other ) => new( other.Id, s.Origin, s.Orientation, s.Length );

	private static Link Pretend( ulong seed, Func<ShipPlacement, ShipPlacement> other, bool showsTheRealShip )
	{
		var id = $"pretend-{seed}";
		var link = new Link( Rules(), "open_sea", id, seed, seed + 9 );
		Fleet told = null!;
		Salt[] salts = null!;
		link.Filter = ( from, m ) =>
		{
			switch ( m )
			{
				case FleetCommitmentMessage c when from == 1:
					told = new Fleet( link.Guest.LocalFleet!.Ships.Select( other ) );
					return c with { Commitments = FleetCommitment.Create( Encoding.UTF8.GetBytes( id ), 1, told, new DeterministicByteSource( seed, 9 ), out salts ).All };
				case Answer { Reveal: not null } a when from == 1:
					var index = told.ShipIndexAt( a.Target );
					var shown = (showsTheRealShip ? link.Guest.LocalFleet! : told)[index];
					return a with { Reveal = new SunkReveal( index, shown.ToCanonicalBytes(), salts[index] ) };
				case FinalReveal f when from == 1:
					return f with { Ships = FleetCommitment.Reveal( told, salts ) };
				default:
					return m;
			}
		};
		link.Begin();
		link.Place( 0, seed * 11 );
		link.Place( 1, (seed * 11) + 1, NewShips() );
		link.RunToEnd( AiDifficulty.Normal, AiDifficulty.Hard, () => link.Host.Result is not null, begin: false, place: false );
		return link;
	}

	/// <summary>Nobody has both 4-cell ships or all three 3-cell ships, so their orders are refused as soon as one comes too many.</summary>
	[TestMethod]
	public void OrdersThatNoFleetHasTogetherAreAViolation()
	{
		TooMany( OrderKind.Bracket, OrderKind.Broadside );
		TooMany( OrderKind.Sonar, OrderKind.SpotterPlane, OrderKind.Torpedo );

		static void TooMany( OrderKind extra, params OrderKind[] first )
		{
			var match = "";
			var given = new HashSet<OrderKind>();
			Lie( m =>
			{
				if ( m is OrderMessage o )
				{
					given.Add( o.Order.Kind );
				}

				var cell = new Coord( 4, 4 );
				return m is Fire f && first.All( given.Contains ) ? new OrderMessage( f.TurnNumber, extra == OrderKind.Sonar ? FleetOrder.Ping( cell ) : FleetOrder.Aimed( extra, cell ), 3, 0 ) : null;
			}, OnlineEndReason.ProtocolViolation, "OrderNotAvailable", when: link =>
			{
				if ( match != link.Host.Config!.MatchId )
				{
					match = link.Host.Config.MatchId;
					given.Clear();
				}

				return true;
			} );
		}
	}

	[TestMethod]
	public void ClaimingTheWrongQuarterIsCaught()
	{
		// Late in the match, so no repeat of the order follows and only the final check can tell.
		Lie( m => m is OrderMessage { TurnNumber: > 44, Quarter: >= 0 and < 4 and var q } o ? o with { Quarter = (q + 1) % 4 } : null, OnlineEndReason.Cheating, "quarter", search: true );
	}

	[TestMethod]
	public void NamingTheWrongHalfOnARepeatIsCaught()
		=> Lie( m => m is OrderMessage { Quarter: >= 12 and var q } o ? // every time, so no further repeat gives it away
			 o with { Quarter = q < 20 ? q + 8 : q - 8 } : null, OnlineEndReason.Cheating, "quarter", always: true );

	[TestMethod]
	public void NamingTheSameQuarterAgainIsAViolation()
		=> Lie( m => m is OrderMessage { Quarter: >= 4 and < 12 and var q } o ? o with { Quarter = q % 4 } : null, OnlineEndReason.ProtocolViolation );

	[TestMethod]
	public void ClaimingLessStrengthIsCaught()
		=> Lie( m => m is OrderMessage { Strength: 2, Order.Kind: OrderKind.Broadside } o ? // same cells at 1 and 2, so only the final check can tell
			 o with { Strength = o.Strength - 1 } : null, OnlineEndReason.Cheating, "strength", AiDifficulty.Normal );

	[TestMethod]
	public void ClaimingMoreStrengthThanTheShipHasIsCaught()
		=> Lie( m => m is OrderMessage { Order.Kind: not OrderKind.RapidFire } o && o.Strength < OrderRequirements.LengthOf( o.Order.Kind ) ? o with { Strength = o.Strength + 1 } : null,
			OnlineEndReason.Cheating, "strength" );

	[TestMethod]
	public void AFalseScanCountIsCaught()
	{
		Lie( m => m is ScanAnswer { Count: > 0 } a ? new ScanAnswer( a.Count - 1 ) : null, OnlineEndReason.Cheating, "scan" );
		Lie( m => m is ScanAnswer { Count: 0 } ? new ScanAnswer( 1 ) : null, OnlineEndReason.Cheating, "scan" );
		Lie( m => m is ScanAnswer ? new ScanAnswer( 200 ) : null, OnlineEndReason.Cheating );
	}

	[TestMethod]
	public void IllegalOrdersAreAViolation()
	{
		Lie( m => m is OrderMessage o ? o with { Strength = 9 } : null, OnlineEndReason.ProtocolViolation );
		Lie( m => m is OrderMessage { Quarter: not null } o ? o with { Quarter = null } : null, OnlineEndReason.ProtocolViolation );
		Lie( m => m is OrderMessage o ? o with { TurnNumber = o.TurnNumber + 2 } : null, OnlineEndReason.ProtocolViolation );
		Lie( m => m is Fire f ? new ScanAnswer( 0 ) : null, OnlineEndReason.ProtocolViolation );
	}

	[TestMethod]
	public void AnOrderBeforeTheFirstHitIsRefusedLocallyAndPunishedRemotely()
	{
		var link = new Link( RuleSetPresets.FleetOrders(), "open_sea" );
		link.Begin();
		link.PlaceBoth();
		var seat = link.Host.Match!.CurrentSeat;
		var order = FleetOrder.Aimed( OrderKind.AirStrike, new Coord( 0, 0 ) );
		Assert.AreEqual( RejectReason.OrdersLocked, link[seat].TryOrder( order ).Reason );
		link[1 - seat].Receive( new OrderMessage( 1, order, 5, 0 ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link[1 - seat].Result!.Reason );
	}

	[TestMethod]
	public void AnOrderDuringTheCooldownIsAViolation()
	{
		// The guest turns its first plain shot after an order into another order.
		var ordered = false;
		var turn = 0;
		Lie( m =>
		{
			if ( m is OrderMessage { Order.Kind: not OrderKind.SpotterPlane } o )
			{
				(ordered, turn) = (true, o.TurnNumber);
			}

			return ordered && m is Fire f && f.TurnNumber == turn + 2
				? new OrderMessage( f.TurnNumber, FleetOrder.Aimed( OrderKind.SpotterPlane, new Coord( 4, 4 ) ), 3, 0 ) : null;
		}, OnlineEndReason.ProtocolViolation );
	}

	[TestMethod]
	public void AnOrderThatRacesATimeoutIsDropped()
	{
		var link = new Link( RuleSetPresets.FleetOrders(), "open_sea" );
		link.Begin();
		link.PlaceBoth();
		var seat = link.Host.Match!.CurrentSeat;
		var turn = link.Host.Match.TurnNumber;
		link.Advance( OnlineProtocol.DefaultTurnSeconds + 1 );
		Assert.IsTrue( link.Host.Match.TurnNumber > turn );
		link[1 - seat].Receive( new OrderMessage( turn, FleetOrder.Aimed( OrderKind.AirStrike, new Coord( 0, 0 ) ), 5, 0 ) );
		Assert.IsNull( link[1 - seat].Result, "a stale order is not cheating" );
	}
}
