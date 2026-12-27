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
	public Fleet Fleet { get; }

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
