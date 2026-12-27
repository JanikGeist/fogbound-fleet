#nullable enable

using System;

namespace Schiffe.Core.Grid;

/// <summary>
/// A cell on the board. <see cref="X"/> is the zero-based column (0 = "A"), <see cref="Y"/> is the zero-based row
/// (0 = row "1"). Only the text form is one-based: <c>new Coord( 2, 6 )</c> prints as "C7".
/// </summary>
/// <param name="X">Zero-based column.</param>
/// <param name="Y">Zero-based row.</param>
public readonly record struct Coord( int X, int Y ) : IComparable<Coord>
{
	/// <summary>Largest number of columns that has a letter name (A-Z).</summary>
	public const int MaxLetterColumns = 26;

	/// <summary>Returns the cell moved by the given offsets.</summary>
	public Coord Offset( int dx, int dy ) => new( X + dx, Y + dy );

	/// <summary>Returns the "C7" style name, or "(x,y)" when the column has no letter.</summary>
	public override string ToString()
	{
		if ( X < 0 || X >= MaxLetterColumns )
		{
			return $"({X},{Y})";
		}

		return ((char)('A' + X)).ToString() + (Y + 1);
	}

	/// <summary>Parses "C7" (case-insensitive, one letter A-Z followed by a row number of at least 1).</summary>
	public static bool TryParse( string? text, out Coord coord )
	{
		coord = default;
		if ( text is null )
		{
			return false;
		}

		var s = text.Trim();
		if ( s.Length < 2 )
		{
			return false;
		}

		var letter = char.ToUpperInvariant( s[0] );
		if ( letter < 'A' || letter > 'Z' )
		{
			return false;
		}

		var row = 0;
		for ( var i = 1; i < s.Length; i++ )
		{
			var c = s[i];
			if ( c < '0' || c > '9' || row > 100000 )
			{
				return false;
			}

			row = (row * 10) + (c - '0');
		}

		if ( row < 1 )
		{
			return false;
		}

		coord = new Coord( letter - 'A', row - 1 );
		return true;
	}

	/// <summary>Row-major order (rows first, then columns), so sorted cells read like the board.</summary>
	public int CompareTo( Coord other )
	{
		var byRow = Y.CompareTo( other.Y );
		return byRow != 0 ? byRow : X.CompareTo( other.X );
	}
}
