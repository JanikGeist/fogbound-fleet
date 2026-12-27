#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fleets;

namespace Schiffe.Core.Rules;

/// <summary>How close ships may be to each other.</summary>
public enum AdjacencyRule
{
	/// <summary>Ships may touch.</summary>
	Allowed = 0,

	/// <summary>Ships may not share an edge, diagonal contact is fine.</summary>
	NoEdgeContact = 1,

	/// <summary>Ships may not touch at all, diagonals included.</summary>
	NoContact = 2,
}

/// <summary>What the opponent learns when a ship is sunk.</summary>
public enum RevealOnSunk
{
	/// <summary>The class and all of the ship's cells.</summary>
	ClassAndPosition = 0,

	/// <summary>Only the class.</summary>
	ClassOnly = 1,

	/// <summary>Nothing: the shot is reported as a plain hit.</summary>
	Nothing = 2,
}

/// <summary>Kind of <see cref="ShotPolicy"/>.</summary>
public enum ShotPolicyKind
{
	/// <summary>One shot per turn.</summary>
	One = 0,

	/// <summary>One shot per surviving ship of the shooter.</summary>
	Salvo = 1,

	/// <summary>A fixed number of shots per turn.</summary>
	Fixed = 2,
}

/// <summary>How many shots a player gets per turn.</summary>
public readonly record struct ShotPolicy( ShotPolicyKind Kind, int Count = 1 )
{
	/// <summary>One shot per turn.</summary>
	public static ShotPolicy One => new( ShotPolicyKind.One, 1 );

	/// <summary>One shot per surviving ship.</summary>
	public static ShotPolicy Salvo => new( ShotPolicyKind.Salvo, 0 );

	/// <summary>Always <paramref name="n"/> shots per turn.</summary>
	public static ShotPolicy Fixed( int n ) => new( ShotPolicyKind.Fixed, n );

	/// <summary>True if the policy is a valid one (a fixed count must be at least 1).</summary>
	public bool IsValid => Kind != ShotPolicyKind.Fixed || Count >= 1;

	/// <summary>Number of shots the shooter gets, given how many of the shooter's own ships are still afloat.</summary>
	public int ShotsFor( int shooterShipsAfloat )
	{
		return Kind switch
		{
			ShotPolicyKind.One => 1,
			ShotPolicyKind.Salvo => Math.Max( 1, shooterShipsAfloat ),
			_ => Count,
		};
	}
}

/// <summary>An entry of the fleet composition: a ship class and how many of it each side has.</summary>
public readonly record struct FleetEntry( ShipClassDef Class, int Count );

/// <summary>Reasons a <see cref="RuleSet"/> is invalid.</summary>
public enum RuleSetError
{
	/// <summary>The fleet composition is empty.</summary>
	EmptyFleet,

	/// <summary>An entry has a count below 1.</summary>
	NonPositiveCount,

	/// <summary>The same class id appears in more than one entry.</summary>
	DuplicateClass,

	/// <summary>Extra shot on hit requires <see cref="ShotPolicyKind.One"/>.</summary>
	ExtraShotWithMultiShot,

	/// <summary>A fixed shot count below 1.</summary>
	InvalidShotCount,

	/// <summary>A timer is set to zero or less (use null for "off").</summary>
	InvalidTimer,

	/// <summary>
	/// Fleet orders need one shot per turn without extra shots, sunk ships shown with their position, and exactly one ship per class,
	/// each with an order.
	/// </summary>
	InvalidFleetOrders,

	/// <summary>Emplacements only counter orders, so they need fleet orders.</summary>
	EmplacementsWithoutOrders,
}

/// <summary>
/// The rules of a match as plain data (GDD §4.2). The match engine only reads these values. The grid is not part of it:
/// it comes from the map. Mutable so data assets can fill it, call <see cref="Validate"/> before use.
/// </summary>
public sealed class RuleSet
{
	/// <summary>Stable id, e.g. "classic". Free text for custom rule sets.</summary>
	public string Id { get; set; } = "custom";

	/// <summary>Fleet composition. The order defines the ship numbers (see <see cref="ExpandFleet"/>).</summary>
	public List<FleetEntry> Fleet { get; set; } = new();

	/// <summary>Contact rule between ships.</summary>
	public AdjacencyRule Adjacency { get; set; } = AdjacencyRule.Allowed;

	/// <summary>Shots per turn.</summary>
	public ShotPolicy ShotPolicy { get; set; } = ShotPolicy.One;

	/// <summary>A hit grants another shot. Only valid with <see cref="ShotPolicy.One"/>.</summary>
	public bool ExtraShotOnHit { get; set; }

	/// <summary>What a sunk ship reveals.</summary>
	public RevealOnSunk RevealOnSunk { get; set; } = RevealOnSunk.ClassAndPosition;

	/// <summary>Every ship can give one special order per match (GDD §4.4, ADR-0036).</summary>
	public bool FleetOrders { get; set; }

	/// <summary>
	/// Both players build emplacements against orders on their islands (GDD §4.6). Needs <see cref="FleetOrders"/>; on a map without enough
	/// islands the match is played without them.
	/// </summary>
	public bool Emplacements { get; set; }

	/// <summary>Seconds per turn, or null for no limit.</summary>
	public int? TurnTimerSeconds { get; set; }

	/// <summary>Seconds for the placement phase, or null for no limit.</summary>
	public int? PlacementTimerSeconds { get; set; }

	/// <summary>Total number of ships per side.</summary>
	public int ShipCount
	{
		get
		{
			var n = 0;
			foreach ( var e in Fleet )
			{
				n += e.Count;
			}

			return n;
		}
	}

	/// <summary>Total number of ship cells per side.</summary>
	public int TotalShipCells
	{
		get
		{
			var n = 0;
			foreach ( var e in Fleet )
			{
				n += e.Count * e.Class.Length;
			}

			return n;
		}
	}

	/// <summary>One class definition per ship, in composition order (entry by entry). Index = ship number.</summary>
	public List<ShipClassDef> ExpandFleet()
	{
		var list = new List<ShipClassDef>();
		foreach ( var e in Fleet )
		{
			for ( var i = 0; i < e.Count; i++ )
			{
				list.Add( e.Class );
			}
		}

		return list;
	}

	/// <summary>Finds a class of the composition by id, or null.</summary>
	public ShipClassDef? FindClass( ShipClassId id )
	{
		foreach ( var e in Fleet )
		{
			if ( e.Class.Id == id )
			{
				return e.Class;
			}
		}

		return null;
	}

	/// <summary>Returns every problem with this rule set. An empty list means the rule set is valid.</summary>
	public IReadOnlyList<RuleSetError> Validate()
	{
		var errors = new List<RuleSetError>();
		if ( Fleet.Count == 0 )
		{
			errors.Add( RuleSetError.EmptyFleet );
		}

		var seen = new HashSet<ShipClassId>();
		var nonPositive = false;
		var duplicate = false;
		foreach ( var e in Fleet )
		{
			nonPositive |= e.Count < 1;
			duplicate |= !seen.Add( e.Class.Id );
		}

		if ( nonPositive )
		{
			errors.Add( RuleSetError.NonPositiveCount );
		}

		if ( duplicate )
		{
			errors.Add( RuleSetError.DuplicateClass );
		}

		if ( !ShotPolicy.IsValid )
		{
			errors.Add( RuleSetError.InvalidShotCount );
		}

		if ( ExtraShotOnHit && ShotPolicy.Kind != ShotPolicyKind.One )
		{
			errors.Add( RuleSetError.ExtraShotWithMultiShot );
		}

		if ( TurnTimerSeconds is <= 0 || PlacementTimerSeconds is <= 0 )
		{
			errors.Add( RuleSetError.InvalidTimer );
		}

		if ( FleetOrders && !FleetOrdersFit() )
		{
			errors.Add( RuleSetError.InvalidFleetOrders );
		}

		if ( Emplacements && !FleetOrders )
		{
			errors.Add( RuleSetError.EmplacementsWithoutOrders );
		}

		return errors;
	}

	private bool FleetOrdersFit()
	{
		if ( ShotPolicy.Kind != ShotPolicyKind.One || ExtraShotOnHit || RevealOnSunk != RevealOnSunk.ClassAndPosition )
		{
			return false;
		}

		foreach ( var e in Fleet )
		{
			if ( e.Count != 1 || Orders.FleetOrders.OrderOf( e.Class.Id ) is not { } kind || e.Class.Length != Orders.OrderRequirements.LengthOf( kind ) )
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>True if <see cref="Validate"/> finds no problem.</summary>
	public bool IsValid => Validate().Count == 0;
}
