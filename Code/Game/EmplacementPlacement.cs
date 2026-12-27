#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Ai;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Core.Util;

namespace Schiffe.Game;

/// <summary>Whether an emplacement can be built on a cell.</summary>
public enum EmplacementCheck
{
	/// <summary>It can.</summary>
	Ok,

	/// <summary>Not an island cell.</summary>
	NotLand,

	/// <summary>A mine needs open water.</summary>
	NotWater,

	/// <summary>One of the player's ships lies there.</summary>
	OnShip,

	/// <summary>The player already has as many as allowed, and none of them stands on this island to be replaced.</summary>
	TooMany,
}

/// <summary>
/// The local player's emplacements while they are being placed (GDD §4.6), the counterpart of <see cref="FleetPlacement"/>. Every state is a
/// legal part of a set. Building on an island that is taken replaces what stands there; only the dummy doesn't count towards the limit.
/// </summary>
public sealed class EmplacementPlacement
{
	private readonly List<Emplacement> _placed = new();
	private readonly GridShape _grid;
	private readonly int[] _islands;
	private readonly Func<Coord, bool> _hasShip;

	/// <summary>Creates an empty placement; <paramref name="active"/> is false in a match without emplacements. <paramref name="hasShip"/> tells where the player's ships lie.</summary>
	public EmplacementPlacement( GridShape grid, bool active, Func<Coord, bool>? hasShip = null )
	{
		_hasShip = hasShip ?? (_ => false);
		_grid = grid;
		_islands = Emplacements.Islands( grid );
		IsActive = active;
	}

	/// <summary>True if this match is played with emplacements.</summary>
	public bool IsActive { get; }

	/// <summary>True once nothing is missing (always, in a match without emplacements).</summary>
	public bool IsComplete => !IsActive || Emplacements.IsValid( _grid, _placed );

	/// <summary>What has been built so far.</summary>
	public IReadOnlyList<Emplacement> Placed => _placed;

	/// <summary>Raised after every change.</summary>
	public event Action? Changed;

	/// <summary>How many of <see cref="Emplacements.Choices"/> are built.</summary>
	public int Chosen
	{
		get
		{
			var n = 0;
			foreach ( var e in _placed )
			{
				n += e.Kind == EmplacementKind.Dummy ? 0 : 1;
			}

			return n;
		}
	}

	/// <summary>The cell an emplacement stands on, or null.</summary>
	public Coord? CellOf( EmplacementKind kind )
	{
		foreach ( var e in _placed )
		{
			if ( e.Kind == kind )
			{
				return e.Cell;
			}
		}

		return null;
	}

	/// <summary>The emplacement on a cell, or null.</summary>
	public EmplacementKind? At( Coord cell )
	{
		foreach ( var e in _placed )
		{
			if ( e.Cell == cell )
			{
				return e.Kind;
			}
		}

		return null;
	}

	/// <summary>Whether <see cref="TryPlace"/> would work.</summary>
	public EmplacementCheck Check( EmplacementKind kind, Coord cell )
	{
		if ( !IsActive || !Emplacements.FitsTerrain( _grid, kind, cell ) )
		{
			return kind == EmplacementKind.Mine ? EmplacementCheck.NotWater : EmplacementCheck.NotLand;
		}

		if ( kind == EmplacementKind.Mine && _hasShip( cell ) )
		{
			return EmplacementCheck.OnShip;
		}

		if ( kind == EmplacementKind.Dummy )
		{
			return EmplacementCheck.Ok;
		}

		var others = 0;
		foreach ( var e in _placed )
		{
			others += e.Kind == kind || e.Kind == EmplacementKind.Dummy || SameIsland( e.Cell, cell ) ? 0 : 1;
		}

		return others < Emplacements.PerSide ? EmplacementCheck.Ok : EmplacementCheck.TooMany;
	}

	/// <summary>Builds or moves an emplacement.</summary>
	public EmplacementCheck TryPlace( EmplacementKind kind, Coord cell )
	{
		var check = Check( kind, cell );
		if ( check == EmplacementCheck.Ok )
		{
			_placed.RemoveAll( e => e.Kind == kind || SameIsland( e.Cell, cell ) );
			_placed.Add( new Emplacement( kind, cell ) );
			Changed?.Invoke();
		}

		return check;
	}

	/// <summary>Takes one away. False if it wasn't built.</summary>
	public bool Remove( EmplacementKind kind )
	{
		if ( _placed.RemoveAll( e => e.Kind == kind ) == 0 )
		{
			return false;
		}

		Changed?.Invoke();
		return true;
	}

	/// <summary>Takes the mine away if a ship was put on it.</summary>
	public void ClearCoveredMine()
	{
		if ( CellOf( EmplacementKind.Mine ) is { } cell && _hasShip( cell ) )
		{
			Remove( EmplacementKind.Mine );
		}
	}

	/// <summary>Takes everything away.</summary>
	public void Clear()
	{
		_placed.Clear();
		Changed?.Invoke();
	}

	/// <summary>Takes over a finished set (online, when the placement timer built it).</summary>
	public void Set( IReadOnlyList<Emplacement> emplacements )
	{
		_placed.Clear();
		_placed.AddRange( emplacements );
		Changed?.Invoke();
	}

	/// <summary>A random legal set.</summary>
	public void Randomize( DeterministicRng rng )
	{
		if ( !IsActive )
		{
			return;
		}

		_placed.Clear();
		_placed.AddRange( AiEmplacements.Place( _grid, _hasShip, rng ) );
		Changed?.Invoke();
	}

	// Water is no island: a mine never shares one.
	private bool SameIsland( Coord a, Coord b ) => _grid.IsLand( a ) && _islands[_grid.IndexOf( a )] == _islands[_grid.IndexOf( b )];
}
