#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;

namespace Schiffe.Core.Fleets;

/// <summary>
/// The ships of one side. The list index is the ship number <c>i</c> used across the game (shot answers, commitments).
/// Immutable. Whether the placements are legal is decided by <see cref="PlacementValidator"/>, not here.
/// </summary>
public sealed class Fleet
{
	private readonly ShipPlacement[] _ships;

	/// <summary>Creates a fleet from placements (copied).</summary>
	public Fleet( IEnumerable<ShipPlacement> ships )
	{
		if ( ships is null )
		{
			throw new ArgumentNullException( nameof( ships ) );
		}

		_ships = new List<ShipPlacement>( ships ).ToArray();
	}

	/// <summary>Placements; the index is the ship number.</summary>
	public IReadOnlyList<ShipPlacement> Ships => _ships;

	/// <summary>Number of ships.</summary>
	public int Count => _ships.Length;

	/// <summary>The placement of ship <paramref name="index"/>.</summary>
	public ShipPlacement this[int index] => _ships[index];

	/// <summary>Index of the ship covering the cell, or -1 if there is none.</summary>
	public int ShipIndexAt( Coord c )
	{
		for ( var i = 0; i < _ships.Length; i++ )
		{
			if ( _ships[i].Covers( c ) )
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>Total number of cells covered by ships.</summary>
	public int TotalCells
	{
		get
		{
			var n = 0;
			foreach ( var s in _ships )
			{
				n += s.Length;
			}

			return n;
		}
	}

	/// <summary>
	/// Canonical encoding of the whole fleet for commitments: <c>u16</c> little-endian ship count, then the
	/// <see cref="ShipPlacement.ToCanonicalBytes"/> of each ship in index order.
	/// </summary>
	public byte[] ToCanonicalBytes()
	{
		var parts = new List<byte[]>( _ships.Length );
		var total = 2;
		foreach ( var s in _ships )
		{
			var b = s.ToCanonicalBytes();
			parts.Add( b );
			total += b.Length;
		}

		var bytes = new byte[total];
		bytes[0] = (byte)(_ships.Length & 0xFF);
		bytes[1] = (byte)((_ships.Length >> 8) & 0xFF);
		var p = 2;
		foreach ( var b in parts )
		{
			Array.Copy( b, 0, bytes, p, b.Length );
			p += b.Length;
		}

		return bytes;
	}
}
