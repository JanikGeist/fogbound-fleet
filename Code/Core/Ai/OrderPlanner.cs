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
/// The parts of giving fleet orders that the difficulties share: when to give which one, and how to find the best aim for a value per cell.
/// Like the strategies it only sees the public board and the strengths of its own ships.
/// </summary>
internal static class OrderPlanner
{
	/// <summary>Chance (percent) per turn to open the search with a scouting order while nothing is hit.</summary>
	public const int ScoutPercent = 35;

	private static readonly OrderKind[] Scouting = { OrderKind.SpotterPlane, OrderKind.Sonar, OrderKind.AirStrike, OrderKind.Torpedo };
	private static readonly EmplacementKind[] WorthAShot = { EmplacementKind.AntiAir, EmplacementKind.ListeningPost, EmplacementKind.JammingStation, EmplacementKind.CoastalBattery };
	private static readonly OrderKind[] CloseIn = { OrderKind.Broadside, OrderKind.Bracket, OrderKind.RapidFire };

	/// <summary>
	/// When to give an order: a damaged ship gives its order while it still can, an open hit is finished with broadside or rapid fire, and
	/// the search is opened now and then with a scouting order. A bracket waits for an open hit. Null means a normal shot.
	/// </summary>
	public static AvailableOrder? Pick( IReadOnlyList<AvailableOrder> available, TargetBoard board, DeterministicRng rng )
	{
		// Any of the damaged ships: the first one would give every order until it sinks.
		AvailableOrder? damaged = null;
		var seen = 0;
		available = Useful( available, board );
		foreach ( var a in available )
		{
			if ( a.Strength < OrderRequirements.LengthOf( a.Kind ) && (++seen == 1 || rng.NextInt( seen ) == 0) )
			{
				damaged = a;
			}
		}

		if ( damaged is not null )
		{
			return damaged;
		}

		if ( board.UnresolvedHits > 0 )
		{
			return First( available, CloseIn );
		}

		return rng.NextInt( 100 ) < ScoutPercent ? First( available, Scouting ) : null;
	}

	/// <summary>
	/// The aim with the highest value: the sum of <paramref name="value"/> over the cells it would uncover, or for a torpedo the chance to
	/// meet a ship. Emplacements that can act are planned around: what they would stop counts nothing, and one of unknown kind counts by the
	/// chance that it is the one that stops it. Null if no aim has an open cell. <paramref name="value"/> is a chance (0–1) per cell index.
	/// </summary>
	public static FleetOrder? BestAim( OrderKind kind, int strength, TargetBoard board, double[] value, DeterministicRng rng )
	{
		var best = -1.0;
		var ties = 0;
		FleetOrder? found = null;
		foreach ( var order in Aims( kind, strength, board.Shape ) )
		{
			var score = 0.0;
			var miss = 1.0;
			var open = 0;
			var cells = OrderPattern.CellsOf( order, strength, board.Shape, board.HasEmplacements );
			var passes = PassChances( kind, cells, board );
			for ( var i = 0; i < cells.Count; i++ )
			{
				var c = cells[i];
				if ( passes[i] <= 0 || !board.CanTarget( c ) )
				{
					continue;
				}

				var v = value[board.Shape.IndexOf( c )] * passes[i];
				open++;
				score += v;
				miss *= 1 - v;
			}

			if ( open == 0 )
			{
				continue;
			}

			if ( kind == OrderKind.Torpedo )
			{
				score = 1 - miss;
			}

			if ( score > best + 1e-9 )
			{
				best = score;
				found = order;
				ties = 1;
			}
			else if ( score > best - 1e-9 && rng.NextInt( ++ties ) == 0 )
			{
				found = order;
			}
		}

		return found;
	}

	// Chance per cell of the pattern that the order gets that far past the emplacements on the board.
	private static double[] PassChances( OrderKind order, List<Coord> cells, TargetBoard board )
	{
		var pass = new double[cells.Count];
		Array.Fill( pass, 1.0 );
		if ( board.Sites.Count == 0 || order is not (OrderKind.AirStrike or OrderKind.SpotterPlane or OrderKind.Torpedo) )
		{
			return pass;
		}

		var threat = order == OrderKind.Torpedo ? EmplacementKind.TorpedoNet : EmplacementKind.AntiAir;
		foreach ( var s in board.Sites )
		{
			var chance = !s.IsReady ? 0 : s.Kind is { } known ? (known == threat ? 1.0 : 0) : ChanceOf( threat, board );
			if ( chance <= 0 )
			{
				continue;
			}

			for ( var i = Emplacements.CellsLeft( threat, s.Cell, order, cells, board.Shape ); i < pass.Length; i++ )
			{
				pass[i] *= 1 - chance;
			}
		}

		return pass;
	}

	/// <summary>
	/// The chance that an emplacement of unknown kind is this one. Only scans leave one unknown, so it stands on land: any of those kinds that is
	/// not known to be elsewhere, all equally likely.
	/// </summary>
	public static double ChanceOf( EmplacementKind kind, TargetBoard board )
	{
		var open = new List<EmplacementKind>( Emplacements.Choices );
		open.RemoveAll( Emplacements.IsAfloat );
		foreach ( var s in board.Sites )
		{
			open.RemoveAll( k => k == s.Kind );
		}

		return open.Contains( kind ) ? 1.0 / open.Count : 0;
	}

	/// <summary>
	/// An emplacement worth a shot while no ship is hit (finishing a ship comes first): anything but a net, or one of unknown kind that
	/// may be something else. Null if there is none.
	/// </summary>
	public static Coord? EmplacementToShell( TargetBoard board )
	{
		if ( board.UnresolvedHits > 0 )
		{
			return null;
		}

		foreach ( var s in board.Sites )
		{
			if ( !s.Destroyed && board.CanShell( s.Cell ) && (s.Kind is { } known ? Array.IndexOf( WorthAShot, known ) >= 0 : Array.Exists( WorthAShot, k => ChanceOf( k, board ) > 0 )) )
			{
				return s.Cell;
			}
		}

		return null;
	}

	/// <summary>Every aim that gives a different pattern.</summary>
	public static IEnumerable<FleetOrder> Aims( OrderKind kind, int strength, GridShape grid )
	{
		if ( kind is OrderKind.AirStrike or OrderKind.Torpedo )
		{
			for ( var y = 0; y < grid.Height; y++ )
			{
				yield return FleetOrder.Aimed( kind, new Coord( 0, y ), 0 );
				yield return FleetOrder.Aimed( kind, new Coord( 0, y ), 2 );
			}

			for ( var x = 0; x < grid.Width; x++ )
			{
				yield return FleetOrder.Aimed( kind, new Coord( x, 0 ), 1 );
				yield return FleetOrder.Aimed( kind, new Coord( x, 0 ), 3 );
			}

			yield break;
		}

		var rotations = !OrderPattern.CanRotate( kind, strength ) ? 1 : kind == OrderKind.SpotterPlane ? 2 : 4;
		foreach ( var c in grid.AllCells )
		{
			for ( var r = 0; r < rotations; r++ )
			{
				yield return FleetOrder.Aimed( kind, c, r );
			}
		}
	}

	// A bracket walks outwards from a hit, so it waits for an open one. A ping takes the shot, so it waits until no hit is open.
	private static IReadOnlyList<AvailableOrder> Useful( IReadOnlyList<AvailableOrder> available, TargetBoard board )
	{
		var list = new List<AvailableOrder>();
		foreach ( var a in available )
		{
			var useful = a.Kind switch
			{
				OrderKind.Bracket => board.UnresolvedHits > 0,
				OrderKind.Sonar => board.UnresolvedHits == 0,
				_ => true,
			};
			if ( useful )
			{
				list.Add( a );
			}
		}

		return list;
	}

	/// <summary>
	/// The bracket through an open hit with the most hits to expect, or null without one. <paramref name="values"/> is the chance per cell index for a
	/// board; it is asked again after every hit in the look-ahead, because the next cell in line is then far more likely.
	/// </summary>
	public static FleetOrder? BestBracket( int strength, TargetBoard board, Func<TargetBoard, double[]> values, DeterministicRng rng )
	{
		var now = values( board );
		var best = 0.0;
		var ties = 0;
		FleetOrder? found = null;
		foreach ( var c in board.Shape.WaterCells )
		{
			if ( board.StateAt( c ) != CellState.Hit )
			{
				continue;
			}

			for ( var r = 0; r < 4; r++ )
			{
				var order = FleetOrder.Aimed( OrderKind.Bracket, c, r );
				var score = Expect( new BracketRun( order, strength ), board, now, values );
				if ( score > best + 1e-9 )
				{
					best = score;
					found = order;
					ties = 1;
				}
				else if ( found is not null && score > best - 1e-9 && rng.NextInt( ++ties ) == 0 )
				{
					found = order;
				}
			}
		}

		return found;
	}

	private static double Expect( BracketRun run, TargetBoard board, double[] value, Func<TargetBoard, double[]> values )
	{
		if ( run.Next( board ) is not { } c )
		{
			return 0;
		}

		var chance = board.CanTarget( c ) ? value[board.Shape.IndexOf( c )] : 0;
		var missed = board.Clone();
		missed.Apply( c, ShotResult.Miss );
		var afterMiss = run.Copy();
		afterMiss.Landed( ShotResult.Miss );
		var score = (1 - chance) * Expect( afterMiss, missed, value, values );
		if ( chance > 0 )
		{
			var hit = board.Clone();
			hit.Apply( c, ShotResult.Hit );
			run.Landed( ShotResult.Hit );
			score += chance * (1 + (run.ShellsLeft > 0 ? Expect( run, hit, values( hit ), values ) : 0));
		}

		return score;
	}

	/// <summary>The ping that tells most: where the answer is hardest to predict from <paramref name="value"/>, the chance of a ship per cell index.</summary>
	public static FleetOrder BestPing( int strength, TargetBoard board, double[] value, DeterministicRng rng )
	{
		var range = Sonar.RangeOf( strength, board.Shape );
		var best = -1.0;
		Coord found = default;
		foreach ( var c in board.Shape.WaterCells )
		{
			var score = Surprise( board, c, range, value ) + (1e-6 * rng.NextDouble());
			if ( score > best )
			{
				best = score;
				found = c;
			}
		}

		return FleetOrder.Ping( found );
	}

	// Entropy of the answer.
	private static double Surprise( TargetBoard board, Coord ping, int range, double[] value )
	{
		var silent = 1.0;
		var sum = 0.0;
		for ( var d = 0; d <= range && silent > 1e-3; d++ )
		{
			var before = silent;
			foreach ( var c in Sonar.Ring( board, ping, d ) )
			{
				silent *= 1 - value[board.Shape.IndexOf( c )];
			}

			sum += Share( before - silent );
		}

		return sum + Share( silent );

		static double Share( double p ) => p > 0 ? -p * Math.Log( p ) : 0;
	}

	private static AvailableOrder? First( IReadOnlyList<AvailableOrder> available, OrderKind[] wanted )
	{
		foreach ( var kind in wanted )
		{
			foreach ( var a in available )
			{
				if ( a.Kind == kind )
				{
					return a;
				}
			}
		}

		return null;
	}
}
