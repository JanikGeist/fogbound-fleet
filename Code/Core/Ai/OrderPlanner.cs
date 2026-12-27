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

	private static readonly OrderKind[] Scouting = { OrderKind.SpotterPlane, OrderKind.AirStrike, OrderKind.Torpedo };
	private static readonly OrderKind[] CloseIn = { OrderKind.Broadside, OrderKind.RapidFire };

	/// <summary>
	/// When to give an order: a damaged ship gives its order while it still can, an open hit is finished with broadside or rapid fire, and
	/// the search is opened now and then with a scouting order. Null means a normal shot.
	/// </summary>
	public static AvailableOrder? Pick( IReadOnlyList<AvailableOrder> available, TargetBoard board, DeterministicRng rng )
	{
		// Any of the damaged ships: the first one would give every order until it sinks.
		AvailableOrder? damaged = null;
		var seen = 0;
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
	/// The chance that an emplacement of unknown kind is this one, from what is known about the others: the dummy is free, so it is
	/// expected somewhere (a player may leave it out, which nobody can see); of the other kinds each player has only some.
	/// </summary>
	public static double ChanceOf( EmplacementKind kind, TargetBoard board )
	{
		var dummy = 1.0;
		var open = new List<EmplacementKind>( Emplacements.Choices );
		foreach ( var s in board.Sites )
		{
			dummy = s.Kind == EmplacementKind.Dummy ? 0 : dummy;
			open.RemoveAll( k => k == s.Kind );
		}

		if ( !open.Contains( kind ) )
		{
			return 0;
		}

		// How likely each unseen kind was chosen at all; the mine never stands on land.
		var each = (Emplacements.PerSide - (Emplacements.Choices.Length - open.Count)) / (double)open.Count;
		open.Remove( EmplacementKind.Mine );
		return each <= 0 ? 0 : each / (dummy + (each * open.Count));
	}

	/// <summary>
	/// An emplacement worth a shot while no ship is hit (finishing a ship comes first): a battery or listening post, or one of unknown kind that
	/// may be either. A dummy draws fire that way. Null if there is none.
	/// </summary>
	public static Coord? EmplacementToShell( TargetBoard board )
	{
		if ( board.UnresolvedHits > 0 )
		{
			return null;
		}

		foreach ( var s in board.Sites )
		{
			if ( !s.Destroyed && board.CanShell( s.Cell ) && (s.Kind is EmplacementKind.AntiAir or EmplacementKind.ListeningPost
				|| (s.Kind is null && ChanceOf( EmplacementKind.AntiAir, board ) + ChanceOf( EmplacementKind.ListeningPost, board ) > 0)) )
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
