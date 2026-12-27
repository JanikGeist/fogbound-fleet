#nullable enable

using System;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;

namespace Schiffe.Presentation;

/// <summary>
/// Per-cell opacity of the sea fog over enemy waters (GDD §6.2, art direction §4.3): 1 where the attacker has no
/// information, <see cref="KnownLevel"/> where a shot was resolved (the fog thins, it does not lift), 0 after the reveal.
/// A cell that is shot thins over a short time instead of jumping.
/// <para>Fairness: it is built from the attacker's public <see cref="TargetBoard"/> and from presented
/// <see cref="ClearCell"/> calls only, so there is no path from here to a hidden fleet. Engine-free so it is unit tested.</para>
/// </summary>
public sealed class FogField
{
	private readonly float[] _level;
	private readonly float[] _target;
	private readonly bool[] _hit;

	/// <summary>How much more of the veil a hit cell gives way once it has thinned, so its fire reads (neighbours keep their fog).</summary>
	public const float ReliefStrength = 0.6f;

	/// <summary>Opacity left over a shot cell: a thin veil, so the sea fog reads as one bank over enemy waters.</summary>
	public const float KnownLevel = 0.45f;

	/// <summary>Creates a field with every cell fogged.</summary>
	public FogField( int columns, int rows )
	{
		if ( columns <= 0 || rows <= 0 )
		{
			throw new ArgumentOutOfRangeException( nameof( columns ), "grid size must be positive" );
		}

		Columns = columns;
		Rows = rows;
		_level = new float[columns * rows];
		_target = new float[columns * rows];
		_hit = new bool[columns * rows];
		Array.Fill( _level, 1f );
		Array.Fill( _target, 1f );
	}

	/// <summary>Cells along the letter axis.</summary>
	public int Columns { get; }

	/// <summary>Cells along the number axis.</summary>
	public int Rows { get; }

	/// <summary>True when every cell has reached its target (nothing animates).</summary>
	public bool IsSettled
	{
		get
		{
			for ( var i = 0; i < _level.Length; i++ )
			{
				if ( _level[i] != _target[i] )
				{
					return false;
				}
			}

			return true;
		}
	}

	/// <summary>Current opacity of a cell, 0 to 1. Cells outside the grid report the nearest border cell.</summary>
	public float Level( int column, int row ) => _level[(Math.Clamp( row, 0, Rows - 1 ) * Columns) + Math.Clamp( column, 0, Columns - 1 )];

	/// <summary>Opacity a cell is moving toward: 1, <see cref="KnownLevel"/> or 0.</summary>
	public float TargetLevel( Coord c ) => _target[(c.Y * Columns) + c.X];

	/// <summary>
	/// Takes the fog state from the attacker's board: unknown cells and land are fogged (the banks roll over the islands,
	/// and the fog shader keeps those visible), shot cells are thinned to <see cref="KnownLevel"/>.
	/// With <paramref name="snap"/> the levels jump to the targets (new match, rebuild); otherwise they dissolve.
	/// </summary>
	public void SyncFrom( TargetBoard board, bool snap )
	{
		for ( var y = 0; y < Rows; y++ )
		{
			for ( var x = 0; x < Columns; x++ )
			{
				var i = (y * Columns) + x;
				var state = board.StateAt( new Coord( x, y ) );
				_target[i] = state is CellState.Unknown or CellState.Land ? 1f : KnownLevel;
				_hit[i] = state is CellState.Hit or CellState.Sunk;
				if ( snap )
				{
					_level[i] = _target[i];
				}
			}
		}
	}

	/// <summary>A shot at <paramref name="c"/> was presented: the cell starts to thin to <see cref="KnownLevel"/>.</summary>
	public void ClearCell( Coord c )
	{
		if ( c.X >= 0 && c.Y >= 0 && c.X < Columns && c.Y < Rows )
		{
			var i = (c.Y * Columns) + c.X;
			_target[i] = Math.Min( _target[i], KnownLevel );
		}
	}

	/// <summary>
	/// A shot at <paramref name="c"/> hit a ship (public result): the cell clears and its fire and smoke get relief, see <see cref="Relief"/>.
	/// </summary>
	public void MarkHit( Coord c )
	{
		if ( c.X >= 0 && c.Y >= 0 && c.X < Columns && c.Y < Rows )
		{
			_hit[(c.Y * Columns) + c.X] = true;
		}

		ClearCell( c );
	}

	/// <summary>
	/// 0 to <see cref="ReliefStrength"/>: how much more the fog over a hit cell gives way, so its fire and smoke read. Only the hit cell
	/// itself: a neighbour that was never shot keeps its fog. Grows as the cell thins (full at <see cref="KnownLevel"/>). Built from
	/// public hits only, so it shows nothing the board does not.
	/// </summary>
	public float Relief( int column, int row )
	{
		if ( column < 0 || row < 0 || column >= Columns || row >= Rows )
		{
			return 0f;
		}

		var i = (row * Columns) + column;
		return _hit[i] ? ReliefStrength * Math.Clamp( (1f - _level[i]) / (1f - KnownLevel), 0f, 1f ) : 0f;
	}

	/// <summary>Clears the whole field (end of match, the fleet is revealed).</summary>
	public void ClearAll() => Array.Fill( _target, 0f );

	/// <summary>Moves every level toward its target. Returns true if anything changed.</summary>
	public bool Advance( float dt, float dissolveSeconds )
	{
		var step = dissolveSeconds <= 0f ? 1f : dt / dissolveSeconds;
		var changed = false;
		for ( var i = 0; i < _level.Length; i++ )
		{
			if ( _level[i] == _target[i] )
			{
				continue;
			}

			var delta = _target[i] - _level[i];
			_level[i] = Math.Abs( delta ) <= step ? _target[i] : _level[i] + (Math.Sign( delta ) * step);
			changed = true;
		}

		return changed;
	}
}
