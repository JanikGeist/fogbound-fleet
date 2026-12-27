using Schiffe.Core.Ai;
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
	private static Link Honest( ulong seed, string map = "open_sea" )
	{
		var link = new Link( RuleSetPresets.FleetOrders(), map, $"orders-{seed}", seed, seed + 50 );
		link.Begin();
		link.PlaceBoth( seed * 7 );
		link.RunToEnd( AiDifficulty.Hard, AiDifficulty.Hard, begin: false, place: false );
		return link;
	}

	/// <summary>The guest (seat 1) lies through <paramref name="tamper"/>; the honest host must win and name the culprit.</summary>
	private static void Lie( Func<OnlineMessage, OnlineMessage?> tamper, OnlineEndReason reason, string? detail = null, AiDifficulty liar = AiDifficulty.Hard, bool always = false )
	{
		for ( ulong seed = 1; seed <= 60; seed++ )
		{
			var lied = false;
			var link = new Link( RuleSetPresets.FleetOrders(), "open_sea", $"lie-{seed}", seed, seed + 9 );
			link.Filter = ( from, m ) =>
			{
				if ( from != 1 || (lied && !always) || tamper( m ) is not { } changed )
				{
					return m;
				}

				lied = true;
				return changed;
			};
			link.Begin();
			link.PlaceBoth( seed * 11 );
			link.RunToEnd( AiDifficulty.Hard, liar, () => link.Host.Result is not null, begin: false, place: false );
			if ( !lied )
			{
				continue;
			}

			var r = link.Host.Result!;
			Assert.AreEqual( reason, r.Reason, r.Detail );
			Assert.AreEqual( 0, r.Winner );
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

	[TestMethod]
	public void ClaimingTheWrongQuarterIsCaught()
	{
		// Late in the match, so no repeat of the order follows and only the final check can tell.
		Lie( m => m is OrderMessage { TurnNumber: > 44, Quarter: >= 0 and < 4 and var q } o ? o with { Quarter = (q + 1) % 4 } : null, OnlineEndReason.Cheating, "quarter" );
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
