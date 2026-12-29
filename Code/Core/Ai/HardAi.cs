#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Ai;

/// <summary>
/// Probability density. Every placement of every remaining ship that is consistent with the board adds weight to the
/// cells it covers; the unshot cell with the most weight is shot (ties broken by the rng). Consistent means: only
/// unshot or unresolved-hit cells, and, when positions of sunk ships are known, not touching them as the adjacency rule
/// forbids. A placement over unresolved hits is weighted <see cref="HitBoost"/> per hit, which makes the AI finish
/// what it has hit.
/// </summary>
/// <remarks>
/// Reveal modes: <c>ClassAndPosition</c> blocks sunk cells; <c>ClassOnly</c> only knows which classes are gone, and
/// hit cells stay open to placements while some hit is not explained by the sunk lengths (when all are explained they
/// belong to sunk ships and block); <c>Nothing</c> keeps the whole fleet and treats all hits as open.
/// Fleet orders: a ship that gave away its quarter only has placements whose middle cell lies there, and the weights inside and outside a
/// scanned area are scaled to the number of ship cells left in it.
/// </remarks>
public sealed class HardAi : AiStrategyBase
{
	/// <summary>Weight factor per covered unresolved hit.</summary>
	public const double HitBoost = 40.0;

	/// <inheritdoc />
	/// <remarks>Scores every aim with the expected hits from the density.</remarks>
	public override FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available, DeterministicRng rng )
	{
		if ( OrderPlanner.Pick( available, board, rng ) is not { } pick )
		{
			return null;
		}

		return pick.Kind switch
		{
			OrderKind.RapidFire => FleetOrder.Rapid( [.. ChooseSalvo( board, rules, rng, OrderPattern.RapidShots( pick.Strength, board ) )] ),
			OrderKind.Bracket => OrderPlanner.BestBracket( pick.Strength, board, b => HitChances( b, rules ), rng ),
			OrderKind.Sonar => OrderPlanner.BestPing( pick.Strength, board, HitChances( board, rules ), rng ),
			_ => OrderPlanner.BestAim( pick.Kind, pick.Strength, board, HitChances( board, rules ), rng ),
		};
	}

	/// <inheritdoc />
	public override Coord ChooseTarget( TargetBoard board, RuleSet rules, DeterministicRng rng )
	{
		if ( OrderPlanner.EmplacementToShell( board ) is { } site )
		{
			return site;
		}

		var unknown = UnknownCells( board );
		var density = Density( board, rules );
		var shape = board.Shape;

		var best = new List<Coord>();
		var bestScore = 0.0;
		foreach ( var c in unknown )
		{
			var s = density[shape.IndexOf( c )];
			if ( s > bestScore )
			{
				bestScore = s;
				best.Clear();
			}

			if ( s == bestScore && s > 0 )
			{
				best.Add( c );
			}
		}

		// No consistent placement (contradictory board, e.g. a custom rule set): fall back to random.
		return best.Count > 0 ? Pick( best, rng ) : Pick( unknown, rng );
	}

	/// <summary>Weight per cell index; exposed for tests.</summary>
	public static double[] Density( TargetBoard board, RuleSet rules )
	{
		var shape = board.Shape;
		var w = shape.Width;
		var h = shape.Height;
		var openHits = UnexplainedHits( board, rules ) > 0;

		// 0 = free, 1 = hit (open), 2 = blocked
		var kind = new byte[shape.CellCount];
		var sunkCells = new List<Coord>();
		for ( var i = 0; i < kind.Length; i++ )
		{
			switch ( board.StateAt( shape.CoordOf( i ) ) )
			{
				case CellState.Unknown:
					break;
				case CellState.Hit:
					kind[i] = openHits ? (byte)1 : (byte)2;
					break;
				case CellState.Sunk:
					sunkCells.Add( shape.CoordOf( i ) );
					kind[i] = 2;
					break;
				default:
					kind[i] = 2;
					break;
			}
		}

		// Cells a new ship may not occupy because they touch a known sunk ship.
		if ( rules.Adjacency != AdjacencyRule.Allowed )
		{
			foreach ( var s in sunkCells )
			{
				var around = rules.Adjacency == AdjacencyRule.NoContact ? shape.Neighbours8( s ) : shape.Neighbours4( s );
				foreach ( var n in around )
				{
					if ( kind[shape.IndexOf( n )] == 0 )
					{
						kind[shape.IndexOf( n )] = 2;
					}
				}
			}
		}

		// Scans can prove cells empty (blocked) or ships (as good as a hit).
		if ( board.IsScouted )
		{
			for ( var i = 0; i < kind.Length; i++ )
			{
				kind[i] = board.SpottedAt( shape.CoordOf( i ) ) switch
				{
					SpottedState.Empty => 2,
					SpottedState.Ship => 1,
					_ => kind[i],
				};
			}
		}

		// Ships of one length count together unless one of them gave away its quarter (-1 = unknown).
		var groups = new SortedDictionary<(int Length, int Quarter), int>();
		foreach ( var ship in board.RemainingShips )
		{
			var key = (ship.Length, board.QuarterOf( ship.Id ) ?? -1);
			groups[key] = groups.GetValueOrDefault( key ) + 1;
		}

		var density = new double[kind.Length];
		foreach ( var ((length, quarter), copies) in groups )
		{
			for ( var y = 0; y < h; y++ )
			{
				for ( var x = 0; x < w; x++ )
				{
					if ( x + length <= w && (quarter < 0 || Quarters.Contains( quarter, new Coord( x + (length / 2), y ), shape )) )
					{
						AddPlacement( kind, density, shape.IndexOf( new Coord( x, y ) ), 1, length, copies );
					}

					if ( length > 1 && y + length <= h && (quarter < 0 || Quarters.Contains( quarter, new Coord( x, y + (length / 2) ), shape )) )
					{
						AddPlacement( kind, density, shape.IndexOf( new Coord( x, y ) ), w, length, copies );
					}
				}
			}
		}

		ScaleToScans( board, rules, density );
		ScaleToEchoes( board, rules, density );
		return density;
	}

	// One of the cells an echo came from holds a ship: raises their weight by what that rules out. Not while a hit is open, finishing it comes first.
	private static void ScaleToEchoes( TargetBoard board, RuleSet rules, double[] density )
	{
		if ( board.Echoes.Count == 0 || board.UnresolvedHits > 0 )
		{
			return;
		}

		foreach ( var echo in board.Echoes )
		{
			var open = board.OpenIn( echo );
			var sum = 0.0;
			foreach ( var c in board.Shape.WaterCells )
			{
				sum += board.CanTarget( c ) ? density[board.Shape.IndexOf( c )] : 0;
			}

			if ( open.Count == 0 || sum <= 0 )
			{
				continue;
			}

			var none = 1.0;
			foreach ( var c in open )
			{
				none *= 1 - System.Math.Min( 0.98, density[board.Shape.IndexOf( c )] / sum * ShipCellsLeft( board, rules ) );
			}

			foreach ( var c in open )
			{
				density[board.Shape.IndexOf( c )] *= none < 1 ? System.Math.Min( 20, 1 / (1 - none) ) : 1;
			}
		}
	}

	/// <summary>Chance per cell index that an unshot cell holds a ship: the density scaled to the ship cells still afloat.</summary>
	public static double[] HitChances( TargetBoard board, RuleSet rules )
	{
		var chances = Density( board, rules );
		var sum = 0.0;
		for ( var i = 0; i < chances.Length; i++ )
		{
			chances[i] = board.CanTarget( board.Shape.CoordOf( i ) ) ? chances[i] : 0;
			sum += chances[i];
		}

		var left = ShipCellsLeft( board, rules );
		for ( var i = 0; i < chances.Length; i++ )
		{
			chances[i] = sum > 0 ? System.Math.Min( 0.98, chances[i] / sum * left ) : 0;
		}

		return chances;
	}

	private static int ShipCellsLeft( TargetBoard board, RuleSet rules ) =>
		rules.TotalShipCells - board.Count( CellState.Hit ) - board.Count( CellState.Sunk );

	private static void ScaleToScans( TargetBoard board, RuleSet rules, double[] density )
	{
		foreach ( var area in board.SpottedAreas )
		{
			var (ships, unshot) = board.LeftIn( area );
			if ( ships == 0 || (ships >= unshot && !board.HulkPossible) )
			{
				continue; // already certain, handled cell by cell
			}

			var inside = new bool[density.Length];
			foreach ( var c in area.Cells )
			{
				inside[board.Shape.IndexOf( c )] = true;
			}

			var sumIn = 0.0;
			var sumOut = 0.0;
			for ( var i = 0; i < density.Length; i++ )
			{
				if ( !board.CanTarget( board.Shape.CoordOf( i ) ) )
				{
					continue;
				}

				if ( inside[i] )
				{
					sumIn += density[i];
				}
				else
				{
					sumOut += density[i];
				}
			}

			var scaleIn = sumIn > 0 ? ships / sumIn : 0;
			var scaleOut = sumOut > 0 ? System.Math.Max( 0, ShipCellsLeft( board, rules ) - ships ) / sumOut : 0;
			for ( var i = 0; i < density.Length; i++ )
			{
				density[i] *= inside[i] ? scaleIn : scaleOut;
			}
		}
	}

	private static void AddPlacement( byte[] kind, double[] density, int start, int step, int length, int copies )
	{
		var weight = (double)copies;
		for ( var i = 0; i < length; i++ )
		{
			var k = kind[start + (i * step)];
			if ( k == 2 )
			{
				return;
			}

			if ( k == 1 )
			{
				weight *= HitBoost;
			}
		}

		for ( var i = 0; i < length; i++ )
		{
			density[start + (i * step)] += weight;
		}
	}
}
