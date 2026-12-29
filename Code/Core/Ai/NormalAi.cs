#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Ai;

/// <summary>
/// Hunt / target. Target: while hits are unresolved, extend the longest straight run of hits (so a line is finished
/// at both ends); lone hits are probed on all sides. Hunt: shoot a parity class whose step is the shortest remaining
/// ship, which hits every ship at least once with far fewer shots than random.
/// </summary>
public sealed class NormalAi : AiStrategyBase
{
	/// <inheritdoc />
	/// <remarks>Simple habits: scouting orders go where most water is unknown, close-in orders next to the open hit.</remarks>
	public override FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available, DeterministicRng rng )
	{
		if ( OrderPlanner.Pick( available, board, rng ) is not { } pick )
		{
			return null;
		}

		if ( pick.Kind == OrderKind.RapidFire )
		{
			return FleetOrder.Rapid( [.. ChooseSalvo( board, rules, rng, OrderPattern.RapidShots( pick.Strength, board ) )] );
		}

		if ( pick.Kind == OrderKind.Bracket )
		{
			return OrderPlanner.BestBracket( pick.Strength, board, Values, rng );
		}

		var values = Values( board );
		return pick.Kind == OrderKind.Sonar ? OrderPlanner.BestPing( pick.Strength, board, values, rng ) : OrderPlanner.BestAim( pick.Kind, pick.Strength, board, values, rng );

		double[] Values( TargetBoard b ) => Interest( b, pick.Kind is OrderKind.Broadside or OrderKind.Bracket );
	}

	// A rough chance per cell: any unknown one a little, for close-in orders those beside an open hit much more.
	private static double[] Interest( TargetBoard board, bool closeIn )
	{
		var value = new double[board.Shape.CellCount];
		var follow = closeIn && board.UnresolvedHits > 0 ? FollowUp( board, new HashSet<Coord>() ) : new List<Coord>();
		foreach ( var c in UnknownCells( board ) )
		{
			value[board.Shape.IndexOf( c )] = follow.Contains( c ) ? 0.5 : 0.05;
		}

		return value;
	}

	/// <inheritdoc />
	public override Coord ChooseTarget( TargetBoard board, RuleSet rules, DeterministicRng rng )
	{
		var unknown = UnknownCells( board );
		if ( UnexplainedHits( board, rules ) > 0 )
		{
			var follow = FollowUp( board, WreckCells( board, rules ) );
			if ( follow.Count > 0 )
			{
				return Pick( follow, rng );
			}
		}

		return Pick( HuntCells( board, Scouted( board, unknown ) ), rng );
	}

	/// <summary>
	/// With <c>ClassOnly</c> sunk ships stay <c>Hit</c>. Guess which hits they are: a straight, isolated run of hits whose
	/// length equals a sunk ship's length is treated as that wreck (each sunk ship consumes one run) and not followed up.
	/// A wrong guess only costs a few probes: the unexplained-hit count still decides whether to follow at all.
	/// </summary>
	private static HashSet<Coord> WreckCells( TargetBoard board, RuleSet rules )
	{
		var wreck = new HashSet<Coord>();
		if ( rules.RevealOnSunk != RevealOnSunk.ClassOnly || board.SunkShipCount == 0 )
		{
			return wreck;
		}

		var lengths = new List<int>();
		foreach ( var id in board.SunkClasses )
		{
			lengths.Add( rules.FindClass( id )?.Length ?? 0 );
		}

		var seen = new HashSet<Coord>();
		foreach ( var start in board.Shape.WaterCells )
		{
			if ( board.StateAt( start ) != CellState.Hit || !seen.Add( start ) )
			{
				continue;
			}

			var comp = new List<Coord> { start };
			for ( var i = 0; i < comp.Count; i++ )
			{
				foreach ( var n in board.Shape.Neighbours4( comp[i] ) )
				{
					if ( board.StateAt( n ) == CellState.Hit && seen.Add( n ) )
					{
						comp.Add( n );
					}
				}
			}

			var straight = true;
			foreach ( var c in comp )
			{
				straight &= c.X == start.X || c.Y == start.Y;
			}

			straight &= comp.TrueForAll( c => c.X == comp[0].X ) || comp.TrueForAll( c => c.Y == comp[0].Y );
			var match = straight ? lengths.IndexOf( comp.Count ) : -1;
			if ( match >= 0 )
			{
				lengths.RemoveAt( match );
				wreck.UnionWith( comp );
			}
		}

		return wreck;
	}

	/// <summary>What the scans leave worth shooting: certain ships first, then areas with ships left, never cells known to be empty.</summary>
	private static List<Coord> Scouted( TargetBoard board, List<Coord> unknown )
	{
		if ( !board.IsScouted )
		{
			return unknown;
		}

		var certain = unknown.FindAll( c => board.SpottedAt( c ) == SpottedState.Ship );
		if ( certain.Count > 0 )
		{
			return certain;
		}

		var open = unknown.FindAll( c => board.SpottedAt( c ) != SpottedState.Empty );
		var inside = new List<Coord>();
		foreach ( var area in board.SpottedAreas )
		{
			if ( board.LeftIn( area ).Ships > 0 )
			{
				inside.AddRange( open.FindAll( c => System.Array.IndexOf( area.Cells, c ) >= 0 && !inside.Contains( c ) ) );
			}
		}

		foreach ( var echo in board.Echoes )
		{
			inside.AddRange( board.OpenIn( echo ).FindAll( c => !inside.Contains( c ) ) );
		}

		return inside.Count > 0 ? inside : open.Count > 0 ? open : unknown;
	}

	private static List<Coord> FollowUp( TargetBoard board, HashSet<Coord> ignore )
	{
		var best = new List<Coord>();
		var bestRun = 0;
		var shape = board.Shape;
		foreach ( var h in shape.WaterCells )
		{
			if ( board.StateAt( h ) != CellState.Hit || ignore.Contains( h ) )
			{
				continue;
			}

			foreach ( var (dx, dy) in Dirs )
			{
				var target = h.Offset( dx, dy );
				if ( !board.CanTarget( target ) )
				{
					continue;
				}

				// Run of hits behind h, so the candidate extends an existing line.
				var run = 1;
				var back = h.Offset( -dx, -dy );
				while ( shape.Contains( back ) && board.StateAt( back ) == CellState.Hit && !ignore.Contains( back ) )
				{
					run++;
					back = back.Offset( -dx, -dy );
				}

				if ( run > bestRun )
				{
					bestRun = run;
					best.Clear();
				}

				if ( run == bestRun && !best.Contains( target ) )
				{
					best.Add( target );
				}
			}
		}

		return best;
	}

	private static List<Coord> HuntCells( TargetBoard board, List<Coord> unknown )
	{
		var step = ShortestRemaining( board );
		if ( step <= 1 )
		{
			return unknown;
		}

		// Stateless choice of the parity class: the one with most open cells (lowest index on ties).
		var counts = new int[step];
		foreach ( var c in unknown )
		{
			counts[(c.X + c.Y) % step]++;
		}

		var cls = 0;
		for ( var i = 1; i < step; i++ )
		{
			if ( counts[i] > counts[cls] )
			{
				cls = i;
			}
		}

		var cells = new List<Coord>( counts[cls] );
		foreach ( var c in unknown )
		{
			if ( (c.X + c.Y) % step == cls )
			{
				cells.Add( c );
			}
		}

		return cells;
	}

	private static readonly (int, int)[] Dirs = { (0, -1), (1, 0), (0, 1), (-1, 0) };
}
