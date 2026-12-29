#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Match;

/// <summary>
/// Holds a <see cref="Fleet"/> in memory and answers shots against it, tracking hits per ship.
/// Used for the AI seat and for the player's own fleet. What a sunk ship reveals is applied here, following
/// <see cref="RuleSet.RevealOnSunk"/>, so the returned <see cref="ShotResult"/> is already the public answer.
/// </summary>
public sealed class LocalFleetKeeper : IFleetKeeper
{
	private readonly GridShape _shape;
	private readonly RuleSet _rules;
	private readonly int[] _hitsPerShip;
	private readonly HashSet<Coord> _shot = new();

	/// <summary>Creates a keeper. The fleet is not validated here, use <c>PlacementValidator</c> beforehand.</summary>
	public LocalFleetKeeper( GridShape shape, RuleSet rules, Fleet fleet, IReadOnlyList<Emplacement>? emplacements = null )
	{
		Emplacements = emplacements ?? Array.Empty<Emplacement>();
		_shape = shape;
		_rules = rules;
		Fleet = fleet;
		_hitsPerShip = new int[fleet.Count];
		ShipsAfloat = fleet.Count;
	}

	/// <summary>The hidden fleet. Only the owner's side and the end-of-match reveal may use this.</summary>
	public Fleet Fleet { get; private set; }

	/// <inheritdoc />
	public IReadOnlyList<Emplacement> Emplacements { get; }

	/// <inheritdoc />
	public bool AllSunk => ShipsAfloat == 0;

	/// <inheritdoc />
	public int ShipsAfloat { get; private set; }

	/// <summary>True if ship <paramref name="index"/> has been sunk.</summary>
	public bool IsSunk( int index ) => _hitsPerShip[index] >= Fleet[index].Length;

	/// <summary>Number of hits ship <paramref name="index"/> has taken.</summary>
	public int HitsOn( int index ) => _hitsPerShip[index];

	/// <summary>The cells of ship <paramref name="index"/> that were hit.</summary>
	public Coord[] HitCellsOf( int index )
	{
		var hit = new List<Coord>();
		foreach ( var c in Fleet[index].Cells )
		{
			if ( _shot.Contains( c ) )
			{
				hit.Add( c );
			}
		}

		return hit.ToArray();
	}

	/// <summary>An independent copy.</summary>
	public LocalFleetKeeper Copy()
	{
		var copy = new LocalFleetKeeper( _shape, _rules, Fleet, Emplacements ) { ShipsAfloat = ShipsAfloat };
		copy._shot.UnionWith( _shot );
		Array.Copy( _hitsPerShip, copy._hitsPerShip, _hitsPerShip.Length );
		return copy;
	}

	/// <summary>Follows a test tool the match accepted for this fleet's seat (<see cref="AdminCommand"/>).</summary>
	public void Follow( AdminCommand command )
	{
		switch ( command.Action )
		{
			case AdminAction.Shell:
				Answer( command.Cells![0] );
				break;
			case AdminAction.Repair:
				var ship = Fleet.ShipIndexAt( command.Cells![0] );
				ShipsAfloat += IsSunk( ship ) ? 1 : 0;
				_hitsPerShip[ship] = 0;
				_shot.ExceptWith( command.Cells );
				break;
			case AdminAction.ResetSide:
				_shot.Clear();
				Array.Clear( _hitsPerShip, 0, _hitsPerShip.Length );
				ShipsAfloat = Fleet.Count;
				break;
		}
	}

	/// <summary>Test tool: moves a ship that was not hit yet to water nobody has shot at. False, and nothing changes, if it can't lie there.</summary>
	public bool TryMove( int index, Coord origin, Orientation orientation )
	{
		if ( _hitsPerShip[index] > 0 )
		{
			return false;
		}

		var ships = new List<ShipPlacement>( Fleet.Ships );
		ships[index] = new ShipPlacement( ships[index].ClassId, origin, orientation, ships[index].Length );
		foreach ( var c in ships[index].Cells )
		{
			if ( _shot.Contains( c ) )
			{
				return false;
			}

			foreach ( var e in Emplacements )
			{
				if ( e.Cell == c )
				{
					return false;
				}
			}
		}

		var moved = new Fleet( ships );
		if ( !PlacementValidator.ValidateFleet( _shape, _rules, moved ).IsValid )
		{
			return false;
		}

		Fleet = moved;
		return true;
	}

	/// <inheritdoc />
	public int StrengthOf( OrderKind order )
	{
		var i = IndexOf( order );
		return i < 0 ? 0 : Math.Max( 0, Fleet[i].Length - _hitsPerShip[i] );
	}

	/// <inheritdoc />
	/// <exception cref="InvalidOperationException">The fleet has no such ship.</exception>
	public int QuarterOf( OrderKind order, int level )
	{
		var i = IndexOf( order );
		return i < 0 ? throw new InvalidOperationException( $"no ship gives {order}" ) : Quarters.Of( Fleet[i], _shape, level );
	}

	/// <inheritdoc />
	public int CountShips( IReadOnlyList<Coord> cells )
	{
		var n = 0;
		foreach ( var c in cells )
		{
			n += Fleet.ShipIndexAt( c ) >= 0 ? 1 : 0;
		}

		return n;
	}

	private int IndexOf( OrderKind order )
	{
		var id = FleetOrders.ClassOf( order );
		for ( var i = 0; i < Fleet.Count; i++ )
		{
			if ( Fleet[i].ClassId == id )
			{
				return i;
			}
		}

		return -1;
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException">The cell is off the grid, or land without emplacements.</exception>
	/// <exception cref="InvalidOperationException">The cell was already shot.</exception>
	public ShotResult Answer( Coord cell )
	{
		if ( !_shape.IsWater( cell ) && !(Emplacements.Count > 0 && _shape.IsLand( cell )) )
		{
			throw new ArgumentException( $"{cell} is off the grid or land", nameof( cell ) );
		}

		if ( !_shot.Add( cell ) )
		{
			throw new InvalidOperationException( $"{cell} was already shot" );
		}

		foreach ( var e in Emplacements )
		{
			if ( e.Cell == cell )
			{
				return e.Kind == EmplacementKind.Mine ? ShotResult.Mine : ShotResult.Destroyed( e.Kind );
			}
		}

		var index = Fleet.ShipIndexAt( cell );
		if ( index < 0 )
		{
			return ShotResult.Miss;
		}

		_hitsPerShip[index]++;
		if ( !IsSunk( index ) )
		{
			return ShotResult.Hit;
		}

		ShipsAfloat--;
		var ship = Fleet[index];
		return _rules.RevealOnSunk switch
		{
			RevealOnSunk.ClassAndPosition => ShotResult.Sunk( ship.ClassId, ship ),
			RevealOnSunk.ClassOnly => ShotResult.Sunk( ship.ClassId ),
			_ => ShotResult.Hit,
		};
	}
}
