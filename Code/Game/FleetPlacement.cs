#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Game;

/// <summary>
/// The local player's fleet while it is being placed: one slot per ship of the rule set (ship-number order of
/// <see cref="RuleSet.ExpandFleet"/>), each empty or holding a legal placement. Every change is checked with
/// <see cref="PlacementValidator"/>, so the slots are always a legal partial fleet. The placement UI drives it
/// (drag = <see cref="Check"/> for feedback, drop = <see cref="TryPlace"/>).
/// </summary>
public sealed class FleetPlacement
{
	private readonly ShipPlacement?[] _slots;
	private readonly List<ShipClassDef> _classes;

	/// <summary>Creates an empty placement for the rules on the grid. <paramref name="ships"/>: the ships to start with (null: the standard fleet).</summary>
	public FleetPlacement( GridShape grid, RuleSet rules, List<ShipClassDef>? ships = null )
	{
		Grid = grid;
		Rules = rules;
		_classes = ships ?? rules.ExpandFleet();
		_slots = new ShipPlacement?[Classes.Count];
	}

	/// <summary>The map.</summary>
	public GridShape Grid { get; }

	/// <summary>The rules (fleet composition, adjacency).</summary>
	public RuleSet Rules { get; }

	/// <summary>Class of each slot.</summary>
	public IReadOnlyList<ShipClassDef> Classes => _classes;

	/// <summary>Number of slots.</summary>
	public int Count => _slots.Length;

	/// <summary>Raised after every change (UI and presentation refresh).</summary>
	public event System.Action? Changed;

	/// <summary>The placement in a slot, or null.</summary>
	public ShipPlacement? this[int slot] => _slots[slot];

	/// <summary>True once every slot holds a ship.</summary>
	public bool IsComplete
	{
		get
		{
			foreach ( var s in _slots )
			{
				if ( s is null )
				{
					return false;
				}
			}

			return true;
		}
	}

	/// <summary>The placed ships, in slot order (empty slots skipped).</summary>
	public IReadOnlyList<ShipPlacement> Placed
	{
		get
		{
			var list = new List<ShipPlacement>();
			foreach ( var s in _slots )
			{
				if ( s is not null )
				{
					list.Add( s );
				}
			}

			return list;
		}
	}

	/// <summary>True if a placed ship covers the cell.</summary>
	public bool HasShip( Coord c )
	{
		foreach ( var ship in _slots )
		{
			if ( ship is not null && ship.Covers( c ) )
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Checks where slot <paramref name="slot"/> would go, against the grid and the other placed ships, without
	/// changing anything. <see cref="PlacementResult.ConflictShip"/> is a <b>slot</b> index.
	/// </summary>
	public PlacementResult Check( int slot, Coord origin, Orientation orientation )
	{
		var candidate = new ShipPlacement( Classes[slot].Id, origin, orientation, Classes[slot].Length );
		var others = new List<ShipPlacement>();
		var slotOf = new List<int>();
		for ( var i = 0; i < _slots.Length; i++ )
		{
			if ( i != slot && _slots[i] is { } p )
			{
				others.Add( p );
				slotOf.Add( i );
			}
		}

		var r = PlacementValidator.CheckPlacement( Grid, Rules.Adjacency, candidate, others );
		return r.ConflictShip >= 0 ? r with { ConflictShip = slotOf[r.ConflictShip] } : r;
	}

	/// <summary>Places (or moves) a slot's ship if legal. Returns the check result; nothing changes when invalid.</summary>
	public PlacementResult TryPlace( int slot, Coord origin, Orientation orientation )
	{
		var r = Check( slot, origin, orientation );
		if ( r.IsValid )
		{
			_slots[slot] = new ShipPlacement( Classes[slot].Id, origin, orientation, Classes[slot].Length );
			Changed?.Invoke();
		}

		return r;
	}

	/// <summary>Moves a placed ship to a new origin, keeping its orientation.</summary>
	public PlacementResult TryMove( int slot, Coord origin )
	{
		var o = _slots[slot]?.Orientation ?? Orientation.Horizontal;
		return TryPlace( slot, origin, o );
	}

	/// <summary>Rotates a placed ship around its origin. Fails (and keeps it) if the rotated ship doesn't fit.</summary>
	public PlacementResult TryRotate( int slot )
	{
		if ( _slots[slot] is not { } p )
		{
			return new PlacementResult( PlacementError.OutOfBounds, slot );
		}

		var o = p.Orientation == Orientation.Horizontal ? Orientation.Vertical : Orientation.Horizontal;
		return TryPlace( slot, p.Origin, o );
	}

	/// <summary>Every ship that fits a slot, the present one included; empty if there is nothing to choose.</summary>
	public IReadOnlyList<ShipClassDef> ChoicesFor( int slot )
	{
		var length = _classes[slot].Length;
		return Rules.HasChoice( length ) ? new List<ShipClassDef>( RuleSetPresets.Classes ).FindAll( c => c.Length == length ) : new List<ShipClassDef>();
	}

	/// <summary>True if this ship can take the slot: it is another one of the same length, and the fleet doesn't have it already.</summary>
	public bool CanChoose( int slot, ShipClassDef ship )
		=> ship != _classes[slot] && new List<ShipClassDef>( ChoicesFor( slot ) ).Contains( ship ) && _classes.FindAll( c => c == ship ).Count < Rules.MostOfOneClass( ship.Length );

	/// <summary>Puts another ship into a slot. A placed ship stays where it lies, both have the same length. False if <see cref="CanChoose"/> says no.</summary>
	public bool Choose( int slot, ShipClassDef ship )
	{
		if ( !CanChoose( slot, ship ) )
		{
			return false;
		}

		_classes[slot] = ship;
		if ( _slots[slot] is { } p )
		{
			_slots[slot] = new ShipPlacement( ship.Id, p.Origin, p.Orientation, p.Length );
		}

		Changed?.Invoke();
		return true;
	}

	/// <summary>Takes a ship off the grid.</summary>
	public void Remove( int slot )
	{
		if ( _slots[slot] is null )
		{
			return;
		}

		_slots[slot] = null;
		Changed?.Invoke();
	}

	/// <summary>Empties every slot.</summary>
	public void Clear()
	{
		for ( var i = 0; i < _slots.Length; i++ )
		{
			_slots[i] = null;
		}

		Changed?.Invoke();
	}

	/// <summary>Replaces the whole fleet with a valid random one. False (nothing changed) if the placer fails.</summary>
	public bool Randomize( DeterministicRng rng )
	{
		if ( !RandomPlacer.TryPlace( Grid, Rules, rng, out var fleet, ships: _classes ) )
		{
			return false;
		}

		// RandomPlacer returns ships in the order of the classes, the same order as the slots.
		var used = new bool[fleet.Count];
		for ( var i = 0; i < _slots.Length; i++ )
		{
			_slots[i] = null;
			for ( var j = 0; j < fleet.Count; j++ )
			{
				if ( !used[j] && fleet[j].ClassId == Classes[i].Id )
				{
					used[j] = true;
					_slots[i] = fleet[j];
					break;
				}
			}
		}

		Changed?.Invoke();
		return true;
	}

	/// <summary>The finished fleet if every slot is placed and the fleet is legal, else null.</summary>
	public Fleet? ToFleet()
	{
		if ( !IsComplete )
		{
			return null;
		}

		var fleet = new Fleet( Placed );
		return PlacementValidator.ValidateFleet( Grid, Rules, fleet ).IsValid ? fleet : null;
	}
}
