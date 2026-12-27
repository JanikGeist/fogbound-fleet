#nullable enable

using System.Collections.Generic;
using System.Text;

namespace Schiffe.Core.Grid;

/// <summary>
/// Text form of a land layout: one line per row (top row first), one character per cell,
/// <see cref="LandChar"/> for land and <see cref="WaterChar"/> for water. This is how maps store their land cells.
/// </summary>
public static class LandMask
{
	/// <summary>Character of a land cell.</summary>
	public const char LandChar = '#';

	/// <summary>Character of a water cell.</summary>
	public const char WaterChar = '.';

	/// <summary>
	/// Reads the land cells of a mask. Lenient: missing rows or columns count as water, anything beyond the
	/// grid and any character other than <see cref="LandChar"/> is ignored. Use <see cref="IsWellFormed"/> to be strict.
	/// </summary>
	public static List<Coord> Parse( int width, int height, string? mask )
	{
		var land = new List<Coord>();
		if ( string.IsNullOrEmpty( mask ) )
		{
			return land;
		}

		var rows = Split( mask );
		for ( var y = 0; y < rows.Length && y < height; y++ )
		{
			for ( var x = 0; x < rows[y].Length && x < width; x++ )
			{
				if ( rows[y][x] == LandChar )
				{
					land.Add( new Coord( x, y ) );
				}
			}
		}

		return land;
	}

	/// <summary>True if the mask has exactly <paramref name="height"/> rows of <paramref name="width"/> characters, all land or water.</summary>
	public static bool IsWellFormed( int width, int height, string? mask )
	{
		if ( mask is null )
		{
			return false;
		}

		var rows = Split( mask );
		if ( rows.Length != height )
		{
			return false;
		}

		foreach ( var row in rows )
		{
			if ( row.Length != width )
			{
				return false;
			}

			foreach ( var ch in row )
			{
				if ( ch != LandChar && ch != WaterChar )
				{
					return false;
				}
			}
		}

		return true;
	}

	/// <summary>Writes land cells (cells outside the grid are ignored) as a mask.</summary>
	public static string Format( int width, int height, IEnumerable<Coord> landCells )
	{
		var cells = new char[width * height];
		for ( var i = 0; i < cells.Length; i++ )
		{
			cells[i] = WaterChar;
		}

		foreach ( var c in landCells )
		{
			if ( c.X >= 0 && c.Y >= 0 && c.X < width && c.Y < height )
			{
				cells[(c.Y * width) + c.X] = LandChar;
			}
		}

		var sb = new StringBuilder();
		for ( var y = 0; y < height; y++ )
		{
			if ( y > 0 )
			{
				sb.Append( '\n' );
			}

			sb.Append( cells, y * width, width );
		}

		return sb.ToString();
	}

	/// <summary>Writes a grid's land cells as a mask.</summary>
	public static string Format( GridShape shape ) => Format( shape.Width, shape.Height, shape.LandCells );

	private static string[] Split( string mask ) => mask.Replace( "\r", string.Empty ).Split( '\n' );
}
