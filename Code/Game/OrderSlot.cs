#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Orders;
using CoreMatch = Schiffe.Core.Match.Match;

namespace Schiffe.Game;

/// <summary>What an order card says.</summary>
public enum OrderState
{
	/// <summary>Nobody has scored a hit yet.</summary>
	Locked = 0,

	/// <summary>The ship is whole.</summary>
	Ready = 1,

	/// <summary>The ship is damaged: fewer cells.</summary>
	Weakened = 2,

	/// <summary>The ship went down.</summary>
	Lost = 3,

	/// <summary>The ship gave its order, or the fleet any order, a short while ago: ready again after a few turns.</summary>
	Cooldown = 4,
}

/// <summary>One card of the player's order bar. Engine-free.</summary>
/// <param name="Kind">The order.</param>
/// <param name="State">What the card shows.</param>
/// <param name="Strength">Intact cells of the ship.</param>
/// <param name="Cells">Cells the order covers now on the longer side of the map (rapid fire and bracket: shots, sonar: how far it hears).</param>
/// <param name="FullCells">The same for an undamaged ship.</param>
/// <param name="Wait">Turns to play until it can be given (<see cref="OrderState.Cooldown"/>), otherwise 0.</param>
/// <param name="Hurried">True if a hit in the enemy's last turn shortened the wait.</param>
public readonly record struct OrderSlot( OrderKind Kind, OrderState State, int Strength, int Cells, int FullCells, int Wait = 0, bool Hurried = false )
{
	/// <summary>True if the order can be given on the player's turn.</summary>
	public bool IsUsable => State is OrderState.Ready or OrderState.Weakened;

	/// <summary>The cards of a seat; empty when the rules have no orders. <paramref name="strengthOf"/> is the seat's own fleet and
	/// <paramref name="kinds"/> the orders its ships give (null: those of the standard fleet).</summary>
	public static IReadOnlyList<OrderSlot> For( CoreMatch match, int seat, Func<OrderKind, int> strengthOf, IReadOnlyList<OrderKind>? kinds = null )
	{
		if ( !match.Settings.Rules.FleetOrders )
		{
			return Array.Empty<OrderSlot>();
		}

		var line = Math.Max( match.Settings.Grid.Width, match.Settings.Grid.Height );
		var list = new List<OrderSlot>();
		foreach ( var kind in kinds ?? FleetOrders.Of( match.Settings.Rules ) )
		{
			var wait = match.OrderCooldown( seat, kind );
			var length = OrderRequirements.LengthOf( kind );
			var strength = strengthOf( kind );
			var full = Reach( kind, length );
			var state = strength <= 0 ? OrderState.Lost
				: !match.OrdersUnlocked ? OrderState.Locked
				: wait > 0 ? OrderState.Cooldown
				: strength < length ? OrderState.Weakened : OrderState.Ready;
			list.Add( new OrderSlot( kind, state, strength, Reach( kind, strength ), full, state == OrderState.Cooldown ? wait : 0, state == OrderState.Cooldown && match.OrderCooldownCut( seat, kind ) ) );
		}

		return list;

		int Reach( OrderKind kind, int strength ) => kind != OrderKind.Sonar ? OrderPattern.Size( kind, strength, line )
			: strength <= 0 ? 0 : Sonar.RangeOf( strength, match.Settings.Grid );
	}
}
