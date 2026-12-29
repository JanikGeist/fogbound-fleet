#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Ai;

/// <summary>Random unshot cell; after a hit, half of the time probes a neighbour of an unresolved hit.</summary>
public sealed class EasyAi : AiStrategyBase
{
	/// <summary>Chance (percent) to probe next to a hit when one is open.</summary>
	public const int ProbePercent = 50;

	/// <summary>Chance (percent) per turn to give an order, whatever the situation.</summary>
	public const int OrderPercent = 20;

	/// <inheritdoc />
	/// <remarks>A random order with a random aim.</remarks>
	public override FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available, DeterministicRng rng )
	{
		if ( available.Count == 0 || rng.NextInt( 100 ) >= OrderPercent )
		{
			return null;
		}

		var pick = Pick( available, rng );
		if ( pick.Kind == OrderKind.RapidFire )
		{
			return FleetOrder.Rapid( [.. ChooseSalvo( board, rules, rng, OrderPattern.RapidShots( pick.Strength, board ) )] );
		}

		if ( pick.Kind == OrderKind.Sonar )
		{
			var water = new List<Coord>( board.Shape.WaterCells );
			return FleetOrder.Ping( water[rng.NextInt( water.Count )] );
		}

		// Aim at an open cell, so the order always has something to find.
		var aim = Pick( UnknownCells( board ), rng );
		var order = FleetOrder.Aimed( pick.Kind, aim, rng.NextInt( 4 ) );
		return OrderPattern.OpenCells( order, pick.Strength, board ).Count > 0 ? order : null;
	}

	/// <inheritdoc />
	public override Coord ChooseTarget( TargetBoard board, RuleSet rules, DeterministicRng rng )
	{
		var unknown = UnknownCells( board );
		if ( board.Count( CellState.Hit ) > 0 && rng.NextInt( 100 ) < ProbePercent )
		{
			var near = new List<Coord>();
			foreach ( var c in unknown )
			{
				foreach ( var n in board.Shape.Neighbours4( c ) )
				{
					if ( board.StateAt( n ) == CellState.Hit )
					{
						near.Add( c );
						break;
					}
				}
			}

			if ( near.Count > 0 )
			{
				return Pick( near, rng );
			}
		}

		return Pick( unknown, rng );
	}
}
