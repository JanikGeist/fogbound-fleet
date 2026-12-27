#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Ai;

/// <summary>Shared pieces: salvo selection and board queries that all strategies use.</summary>
public abstract class AiStrategyBase : IAiStrategy
{
	/// <inheritdoc />
	public abstract Coord ChooseTarget( TargetBoard board, RuleSet rules, DeterministicRng rng );

	/// <inheritdoc />
	/// <remarks>
	/// Shoots on a clone: every chosen cell is recorded there as a miss so the next pick is a different cell and the
	/// strategy spreads the shots. Pessimistic but needs no feedback, which a salvo doesn't have.
	/// </remarks>
	public IReadOnlyList<Coord> ChooseSalvo( TargetBoard board, RuleSet rules, DeterministicRng rng, int count )
	{
		var shots = new List<Coord>();
		var n = Math.Min( count, board.Count( CellState.Unknown ) );
		if ( n <= 0 )
		{
			return shots;
		}

		var scratch = board.Clone();
		for ( var i = 0; i < n; i++ )
		{
			var c = ChooseTarget( scratch, rules, rng );
			shots.Add( c );
			scratch.Apply( c, ShotResult.Miss );
		}

		return shots;
	}

	/// <inheritdoc />
	public abstract FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available, DeterministicRng rng );

	/// <summary>All cells that can still be targeted, in row-major order.</summary>
	protected static List<Coord> UnknownCells( TargetBoard board )
	{
		if ( board.Count( CellState.Unknown ) == 0 )
		{
			throw new InvalidOperationException( "no cell left to target" );
		}

		var list = new List<Coord>( board.Count( CellState.Unknown ) );
		foreach ( var c in board.Shape.WaterCells )
		{
			if ( board.StateAt( c ) == CellState.Unknown )
			{
				list.Add( c );
			}
		}

		return list;
	}

	/// <summary>
	/// How many hit cells are not explained by ships known to be sunk. With revealed positions every <c>Hit</c> cell is
	/// unresolved; with <c>ClassOnly</c> the sunk ships' cells are still <c>Hit</c>, so their length is subtracted;
	/// with <c>Nothing</c> there is no way to tell, so every hit counts.
	/// </summary>
	protected static int UnexplainedHits( TargetBoard board, RuleSet rules )
	{
		var hits = board.Count( CellState.Hit );
		if ( rules.RevealOnSunk != RevealOnSunk.ClassOnly )
		{
			return hits;
		}

		var explained = 0;
		foreach ( var id in board.SunkClasses )
		{
			explained += rules.FindClass( id )?.Length ?? 0;
		}

		return Math.Max( 0, hits - explained );
	}

	/// <summary>Length of the shortest ship that may still be afloat (smallest in the fleet if nothing is revealed).</summary>
	protected static int ShortestRemaining( TargetBoard board )
	{
		var min = int.MaxValue;
		foreach ( var s in board.RemainingShips )
		{
			min = Math.Min( min, s.Length );
		}

		return min == int.MaxValue ? 1 : min;
	}

	/// <summary>Picks a uniformly random element.</summary>
	protected static T Pick<T>( IReadOnlyList<T> list, DeterministicRng rng ) => list[rng.NextInt( list.Count )];
}
