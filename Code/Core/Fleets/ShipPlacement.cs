#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using Schiffe.Core.Grid;

namespace Schiffe.Core.Fleets;

/// <summary>
/// One ship on the board. <see cref="Origin"/> is the cell with the smallest X and Y; the ship extends from it towards
/// +X (<see cref="Orientation.Horizontal"/>) or +Y (<see cref="Orientation.Vertical"/>). Immutable.
/// </summary>
public sealed class ShipPlacement : IEquatable<ShipPlacement>
{
	private Coord[]? _cells;

	/// <summary>Creates a placement. <paramref name="length"/> must be at least 1.</summary>
	public ShipPlacement( ShipClassId classId, Coord origin, Orientation orientation, int length )
	{
		if ( length < 1 )
		{
			throw new ArgumentOutOfRangeException( nameof( length ), "must be at least 1" );
		}

		ClassId = classId;
		Origin = origin;
		Orientation = orientation;
		Length = length;
	}

	/// <summary>Ship class id.</summary>
	public ShipClassId ClassId { get; }

	/// <summary>First cell (smallest X / Y).</summary>
	public Coord Origin { get; }

	/// <summary>Direction of extension.</summary>
	public Orientation Orientation { get; }

	/// <summary>Number of cells.</summary>
	public int Length { get; }

	/// <summary>The covered cells, starting at <see cref="Origin"/>. Not bounds-checked.</summary>
	public IReadOnlyList<Coord> Cells
	{
		get
		{
			if ( _cells is null )
			{
				var cells = new Coord[Length];
				for ( var i = 0; i < Length; i++ )
				{
					cells[i] = Orientation == Orientation.Horizontal ? Origin.Offset( i, 0 ) : Origin.Offset( 0, i );
				}

				_cells = cells;
			}

			return _cells;
		}
	}

	/// <summary>True if the ship covers the cell.</summary>
	public bool Covers( Coord c )
	{
		return Orientation == Orientation.Horizontal
			? c.Y == Origin.Y && c.X >= Origin.X && c.X < Origin.X + Length
			: c.X == Origin.X && c.Y >= Origin.Y && c.Y < Origin.Y + Length;
	}

	/// <summary>
	/// Canonical byte encoding, used as input for fairness commitments (hashing). Layout, in this exact order:
	/// <list type="number">
	/// <item><description><c>u16</c> little-endian: byte length of the UTF-8 class id</description></item>
	/// <item><description>the UTF-8 bytes of the class id</description></item>
	/// <item><description><c>i32</c> little-endian: origin X</description></item>
	/// <item><description><c>i32</c> little-endian: origin Y</description></item>
	/// <item><description><c>u8</c>: orientation (0 = horizontal, 1 = vertical)</description></item>
	/// <item><description><c>i32</c> little-endian: length</description></item>
	/// </list>
	/// Two placements are equal exactly when their encodings are equal. The layout is frozen: changing it breaks
	/// commitments made by older versions.
	/// </summary>
	public byte[] ToCanonicalBytes()
	{
		var id = Encoding.UTF8.GetBytes( ClassId.Value );
		if ( id.Length > ushort.MaxValue )
		{
			throw new InvalidOperationException( "ship class id is too long to encode" );
		}

		var bytes = new byte[2 + id.Length + 4 + 4 + 1 + 4];
		bytes[0] = (byte)(id.Length & 0xFF);
		bytes[1] = (byte)((id.Length >> 8) & 0xFF);
		Array.Copy( id, 0, bytes, 2, id.Length );
		var p = 2 + id.Length;
		WriteInt32( bytes, p, Origin.X );
		WriteInt32( bytes, p + 4, Origin.Y );
		bytes[p + 8] = (byte)Orientation;
		WriteInt32( bytes, p + 9, Length );
		return bytes;
	}

	/// <summary>
	/// Strict inverse of <see cref="ToCanonicalBytes"/>: fails unless the input has exactly the canonical layout
	/// (non-empty valid UTF-8 class id, orientation 0 or 1, length of at least 1, no trailing bytes). Used to
	/// derive the real placement from revealed commitment bytes.
	/// </summary>
	public static bool TryFromCanonicalBytes( ReadOnlySpan<byte> bytes, out ShipPlacement placement )
	{
		placement = null!;
		if ( bytes.Length < 2 )
		{
			return false;
		}

		var idLen = bytes[0] | (bytes[1] << 8);
		if ( idLen == 0 || bytes.Length != 2 + idLen + 13 )
		{
			return false;
		}

		string id;
		try
		{
			id = new UTF8Encoding( false, true ).GetString( bytes.Slice( 2, idLen ) );
		}
		catch ( ArgumentException )
		{
			return false;
		}

		var p = 2 + idLen;
		var x = ReadInt32( bytes, p );
		var y = ReadInt32( bytes, p + 4 );
		var o = bytes[p + 8];
		var length = ReadInt32( bytes, p + 9 );
		if ( o > 1 || length < 1 || string.IsNullOrEmpty( id ) )
		{
			return false;
		}

		placement = new ShipPlacement( new ShipClassId( id ), new Coord( x, y ), (Orientation)o, length );
		return true;
	}

	private static int ReadInt32( ReadOnlySpan<byte> b, int o ) => b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);

	/// <inheritdoc />
	public bool Equals( ShipPlacement? other )
	{
		return other is not null && ClassId == other.ClassId && Origin == other.Origin
			&& Orientation == other.Orientation && Length == other.Length;
	}

	/// <inheritdoc />
	public override bool Equals( object? obj ) => Equals( obj as ShipPlacement );

	/// <inheritdoc />
	public override int GetHashCode() => HashCode.Combine( ClassId, Origin, Orientation, Length );

	/// <inheritdoc />
	public override string ToString() => $"{ClassId} {Origin} {Orientation} x{Length}";

	internal static void WriteInt32( byte[] buffer, int offset, int value )
	{
		buffer[offset] = (byte)(value & 0xFF);
		buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
		buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
		buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
	}
}
