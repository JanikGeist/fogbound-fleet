#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Fleets;

/// <summary>
/// Places a fleet at random (AI fleets, "auto place", online timeout). Longest ships first, every candidate position
/// weighted so fleets hugging the edges or all lined up the same way are unlikely (GDD §7). A dead end restarts
/// the attempt; after a bounded number of attempts it gives up, so impossible map and rule combinations return
/// <c>false</c> instead of looping. Deterministic for a given RNG state.
/// </summary>
public static class RandomPlacer
{
	/// <summary>Default number of restarts before giving up.</summary>
	public const int DefaultMaxAttempts = 300;

	/// <summary>
	/// Tries to build a legal fleet. Ship numbers follow <paramref name="ships"/> or <see cref="RuleSet.ExpandFleet"/>.
	/// </summary>
	/// <param name="grid">The map.</param>
	/// <param name="rules">A valid rule set.</param>
	/// <param name="rng">Randomness source; its state advances.</param>
	/// <param name="fleet">The fleet on success.</param>
	/// <param name="maxAttempts">Restart budget.</param>
	/// <param name="ships">The chosen ships (<see cref="RuleSet.IsLegalFleet"/>); null for the standard fleet.</param>
	/// <returns>False if no fleet was found (rules invalid, too little water, or the budget ran out).</returns>
	public static bool TryPlace( GridShape grid, RuleSet rules, DeterministicRng rng, [NotNullWhen( true )] out Fleet? fleet, int maxAttempts = DefaultMaxAttempts, List<ShipClassDef>? ships = null )
	{
		fleet = null;
		var classes = ships ?? rules.ExpandFleet();
		if ( classes.Count == 0 || !rules.IsValid || rules.TotalShipCells > grid.WaterCount )
		{
			return false;
		}

		// Longest first: they have the fewest legal spots, so place them while there is room.
		var order = new List<int>();
		for ( var i = 0; i < classes.Count; i++ )
		{
			order.Add( i );
		}

		order.Sort( ( a, b ) =>
		{
			var byLength = classes[b].Length.CompareTo( classes[a].Length );
			return byLength != 0 ? byLength : a.CompareTo( b );
		} );

		for ( var attempt = 0; attempt < maxAttempts; attempt++ )
		{
			var result = new ShipPlacement?[classes.Count];
			if ( !TryAttempt( grid, rules.Adjacency, classes, order, rng, result ) )
			{
				continue;
			}

			var placed = new List<ShipPlacement>( result.Length );
			foreach ( var p in result )
			{
				placed.Add( p! );
			}

			// Reject obvious patterns while there is slack; accept anything legal for the last half of the budget.
			if ( attempt < maxAttempts / 2 && LooksObvious( grid, placed ) )
			{
				continue;
			}

			fleet = new Fleet( placed );
			return true;
		}

		return false;
	}

	private static bool TryAttempt( GridShape grid, AdjacencyRule adjacency, List<ShipClassDef> classes, List<int> order, DeterministicRng rng, ShipPlacement?[] result )
	{
		var blocked = new bool[grid.CellCount];
		foreach ( var land in grid.LandCells )
		{
			blocked[grid.IndexOf( land )] = true;
		}

		var candidates = new List<ShipPlacement>();
		var weights = new List<double>();
		foreach ( var shipIndex in order )
		{
			var def = classes[shipIndex];
			candidates.Clear();
			weights.Clear();
			var total = 0.0;
			for ( var o = 0; o < 2; o++ )
			{
				var orientation = (Orientation)o;
				var maxX = orientation == Orientation.Horizontal ? grid.Width - def.Length : grid.Width - 1;
				var maxY = orientation == Orientation.Vertical ? grid.Height - def.Length : grid.Height - 1;
				for ( var y = 0; y <= maxY; y++ )
				{
					for ( var x = 0; x <= maxX; x++ )
					{
						var p = new ShipPlacement( def.Id, new Coord( x, y ), orientation, def.Length );
						if ( !IsFree( grid, blocked, p ) )
						{
							continue;
						}

						var w = Weight( grid, p );
						candidates.Add( p );
						weights.Add( w );
						total += w;
					}
				}
			}

			if ( candidates.Count == 0 )
			{
				return false;
			}

			var pick = rng.NextDouble() * total;
			var chosen = candidates.Count - 1;
			for ( var i = 0; i < candidates.Count; i++ )
			{
				pick -= weights[i];
				if ( pick < 0 )
				{
					chosen = i;
					break;
				}
			}

			var ship = candidates[chosen];
			result[shipIndex] = ship;
			Block( grid, blocked, ship, adjacency );
		}

		return true;
	}

	private static bool IsFree( GridShape grid, bool[] blocked, ShipPlacement p )
	{
		foreach ( var c in p.Cells )
		{
			if ( blocked[grid.IndexOf( c )] )
			{
				return false;
			}
		}

		return true;
	}

	private static void Block( GridShape grid, bool[] blocked, ShipPlacement p, AdjacencyRule adjacency )
	{
		foreach ( var c in p.Cells )
		{
			blocked[grid.IndexOf( c )] = true;
			if ( adjacency == AdjacencyRule.Allowed )
			{
				continue;
			}

			var around = adjacency == AdjacencyRule.NoContact ? grid.Neighbours8( c ) : grid.Neighbours4( c );
			foreach ( var n in around )
			{
				blocked[grid.IndexOf( n )] = true;
			}
		}
	}

	/// <summary>Edge cells are less attractive: 1.0 for an all-interior ship, down to 0.3 for one lying on the rim.</summary>
	private static double Weight( GridShape grid, ShipPlacement p )
	{
		var edge = 0;
		foreach ( var c in p.Cells )
		{
			if ( grid.IsEdge( c ) )
			{
				edge++;
			}
		}

		return 1.0 - (0.7 * edge / p.Length);
	}

	/// <summary>Obvious fleets: every ship on the rim, or (with 3+ ships) every ship in the same direction.</summary>
	private static bool LooksObvious( GridShape grid, List<ShipPlacement> ships )
	{
		var allEdge = true;
		var allSame = true;
		foreach ( var s in ships )
		{
			var touchesEdge = false;
			foreach ( var c in s.Cells )
			{
				touchesEdge |= grid.IsEdge( c );
			}

			allEdge &= touchesEdge;
			allSame &= s.Orientation == ships[0].Orientation;
		}

		return ships.Count >= 3 && (allEdge || allSame);
	}
}
