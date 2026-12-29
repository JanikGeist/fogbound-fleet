#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Fleets;

/// <summary>Why a placement or fleet is not legal.</summary>
public enum PlacementError
{
	/// <summary>Legal.</summary>
	None = 0,

	/// <summary>A cell lies outside the grid.</summary>
	OutOfBounds,

	/// <summary>A cell lies on land.</summary>
	OnLand,

	/// <summary>Two ships share a cell.</summary>
	Overlaps,

	/// <summary>Two ships touch where the adjacency rule forbids it.</summary>
	Touches,

	/// <summary>The class id is not part of the rule set.</summary>
	UnknownClass,

	/// <summary>The ship's length differs from its class definition.</summary>
	WrongLength,

	/// <summary>The ships don't match the fleet composition (missing or surplus ships).</summary>
	WrongComposition,
}

/// <summary>
/// Outcome of a placement check.
/// </summary>
/// <param name="Reason">What is wrong, or <see cref="PlacementError.None"/>.</param>
/// <param name="ShipIndex">Index of the offending ship in the checked fleet, or -1 when not applicable
/// (a single candidate check, or a composition problem).</param>
/// <param name="ConflictShip">Index of the other ship involved (overlap or contact), or -1. The UI can show
/// "touches Cruiser" by looking up this ship.</param>
/// <param name="Cell">The offending cell of the checked ship, if one applies.</param>
public readonly record struct PlacementResult( PlacementError Reason, int ShipIndex = -1, int ConflictShip = -1, Coord? Cell = null )
{
	/// <summary>True when nothing is wrong.</summary>
	public bool IsValid => Reason == PlacementError.None;

	/// <summary>The legal result.</summary>
	public static PlacementResult Ok => new( PlacementError.None );
}

/// <summary>Checks ships against the grid and the rule set. Pure and stateless.</summary>
public static class PlacementValidator
{
	/// <summary>
	/// Checks one candidate against the grid and against ships already placed. Class and length are not checked
	/// here (see <see cref="ValidateFleet"/>). <see cref="PlacementResult.ConflictShip"/> is an index into
	/// <paramref name="others"/>. Use this for live feedback while the player drags a ship.
	/// </summary>
	public static PlacementResult CheckPlacement(
		GridShape grid, AdjacencyRule adjacency, ShipPlacement candidate, IReadOnlyList<ShipPlacement> others )
	{
		foreach ( var c in candidate.Cells )
		{
			if ( !grid.Contains( c ) )
			{
				return new PlacementResult( PlacementError.OutOfBounds, Cell: c );
			}
		}

		foreach ( var c in candidate.Cells )
		{
			if ( grid.IsLand( c ) )
			{
				return new PlacementResult( PlacementError.OnLand, Cell: c );
			}
		}

		for ( var i = 0; i < others.Count; i++ )
		{
			foreach ( var c in candidate.Cells )
			{
				if ( others[i].Covers( c ) )
				{
					return new PlacementResult( PlacementError.Overlaps, ConflictShip: i, Cell: c );
				}
			}
		}

		if ( adjacency != AdjacencyRule.Allowed )
		{
			for ( var i = 0; i < others.Count; i++ )
			{
				foreach ( var c in candidate.Cells )
				{
					if ( Touches( c, others[i], adjacency ) )
					{
						return new PlacementResult( PlacementError.Touches, ConflictShip: i, Cell: c );
					}
				}
			}
		}

		return PlacementResult.Ok;
	}

	/// <summary>
	/// Checks a complete fleet: every ship's class and length, bounds, land, overlap and adjacency, then the
	/// composition against the rule set. Returns the first problem found, ships in index order.
	/// </summary>
	public static PlacementResult ValidateFleet( GridShape grid, RuleSet rules, Fleet fleet )
	{
		for ( var i = 0; i < fleet.Count; i++ )
		{
			var ship = fleet[i];
			var def = rules.FindClass( ship.ClassId );
			if ( def is null )
			{
				return new PlacementResult( PlacementError.UnknownClass, ShipIndex: i );
			}

			if ( def.Length != ship.Length )
			{
				return new PlacementResult( PlacementError.WrongLength, ShipIndex: i );
			}

			var others = new List<ShipPlacement>( fleet.Count - 1 );
			var map = new List<int>( fleet.Count - 1 );
			for ( var j = 0; j < fleet.Count; j++ )
			{
				if ( j != i )
				{
					others.Add( fleet[j] );
					map.Add( j );
				}
			}

			var r = CheckPlacement( grid, rules.Adjacency, ship, others );
			if ( !r.IsValid )
			{
				return new PlacementResult( r.Reason, i, r.ConflictShip >= 0 ? map[r.ConflictShip] : -1, r.Cell );
			}
		}

		return MatchesComposition( rules, fleet ) ? PlacementResult.Ok : new PlacementResult( PlacementError.WrongComposition );
	}

	/// <summary>True if the fleet has exactly the ship classes and counts of the rule set, or is one a player may choose.</summary>
	public static bool MatchesComposition( RuleSet rules, Fleet fleet )
	{
		if ( rules.ChooseShips )
		{
			var ships = new List<ShipClassDef>();
			foreach ( var s in fleet.Ships )
			{
				ships.Add( new ShipClassDef( s.ClassId, s.Length ) );
			}

			return rules.IsLegalFleet( ships );
		}

		var counts = new Dictionary<ShipClassId, int>();
		foreach ( var s in fleet.Ships )
		{
			counts[s.ClassId] = counts.TryGetValue( s.ClassId, out var n ) ? n + 1 : 1;
		}

		foreach ( var e in rules.Fleet )
		{
			if ( !counts.TryGetValue( e.Class.Id, out var have ) || have != e.Count )
			{
				return false;
			}

			counts.Remove( e.Class.Id );
		}

		return counts.Count == 0;
	}

	private static bool Touches( Coord c, ShipPlacement other, AdjacencyRule rule )
	{
		// Distance 1 in X and Y: 4-neighbourhood = edge contact, 8-neighbourhood adds diagonals.
		for ( var dy = -1; dy <= 1; dy++ )
		{
			for ( var dx = -1; dx <= 1; dx++ )
			{
				if ( (dx == 0 && dy == 0) || (rule == AdjacencyRule.NoEdgeContact && dx != 0 && dy != 0) )
				{
					continue;
				}

				if ( other.Covers( c.Offset( dx, dy ) ) )
				{
					return true;
				}
			}
		}

		return false;
	}
}
