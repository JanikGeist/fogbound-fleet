#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>A buoy that carries a coordinate label: its place on the zone plane and its text.</summary>
public readonly record struct CoordBuoy( float X, float Y, string Label );

/// <summary>
/// Where the floats of one zone's grid lie, engine-free so it is unit tested (<c>FloatGridTests</c>). Positions are on the
/// local zone plane (see <see cref="ZoneGridMath"/>); <see cref="FloatGrid"/> lifts them onto the waves.
/// <para>Line beads sit on every cell edge (<see cref="BeadsPerCell"/> per cell, edges between two land cells get none),
/// border beads are denser (<see cref="BorderBeadsPerCell"/>), four spar buoys mark the corners, and one coordinate buoy per
/// column and row sits <see cref="BuoyOffsetCells"/> beyond the edge (letters near, numbers left).</para>
/// </summary>
public static class FloatGridMath
{
	/// <summary>Beads per cell edge along inner lines.</summary>
	public const int BeadsPerCell = 2;

	/// <summary>Beads per cell edge along the zone border.</summary>
	public const int BorderBeadsPerCell = 4;

	/// <summary>How far beyond the outer edge (in cells, measured from the last cell's centre) a coordinate buoy floats.</summary>
	public const float BuoyOffsetCells = 0.8f;

	/// <summary>The text of a column label ("A".."Z").</summary>
	public static string ColumnLabel( int column ) => new Coord( column, 0 ).ToString().TrimEnd( '0', '1', '2', '3', '4', '5', '6', '7', '8', '9' );

	/// <summary>The text of a row label ("1".."n").</summary>
	public static string RowLabel( int row ) => (row + 1).ToString();

	/// <summary>Bead positions along the inner lines. <paramref name="isLand"/> is asked for cells inside the zone only.</summary>
	public static List<(float X, float Y)> LineBeads( ZoneGridMath math, Func<Coord, bool> isLand ) => Beads( math, isLand, border: false );

	/// <summary>Bead positions along the zone border (all four sides, denser than the inner lines).</summary>
	public static List<(float X, float Y)> BorderBeads( ZoneGridMath math, Func<Coord, bool> isLand ) => Beads( math, isLand, border: true );

	/// <summary>The four zone corners (far-left, far-right, near-left, near-right).</summary>
	public static (float X, float Y)[] Corners( ZoneGridMath math )
	{
		var (ex, ey) = math.Extent;
		return new[] { (ex * 0.5f, ey * 0.5f), (ex * 0.5f, -ey * 0.5f), (-ex * 0.5f, ey * 0.5f), (-ex * 0.5f, -ey * 0.5f) };
	}

	/// <summary>Coordinate buoys: columns A.. beyond the near edge, rows 1.. beyond the left edge.</summary>
	public static List<CoordBuoy> CoordBuoys( ZoneGridMath math )
	{
		var list = new List<CoordBuoy>( math.Columns + math.Rows );
		var offset = math.CellSize * BuoyOffsetCells;
		for ( var c = 0; c < math.Columns; c++ )
		{
			var (x, y) = math.CellCentre( new Coord( c, math.Rows - 1 ) );
			list.Add( new CoordBuoy( x - offset, y, ColumnLabel( c ) ) );
		}

		for ( var r = 0; r < math.Rows; r++ )
		{
			var (x, y) = math.CellCentre( new Coord( 0, r ) );
			list.Add( new CoordBuoy( x, y + offset, RowLabel( r ) ) );
		}

		return list;
	}

	/// <summary>
	/// The floats around one quarter of the grid (<see cref="Schiffe.Core.Orders.Quarters"/>), in order along its outline, one per
	/// cell; those standing between land cells only are left out.
	/// </summary>
	public static List<(float X, float Y)> QuarterLamps( ZoneGridMath math, GridShape grid, int quarter )
	{
		var (origin, w, h) = Schiffe.Core.Orders.Quarters.Area( quarter, grid );
		var result = new List<(float X, float Y)>();
		void Add( float column, float row )
		{
			// column and row are cell boundaries: 0 is the outer edge of the first cell.
			var water = false;
			foreach ( var c in new[] { MathF.Ceiling( column ) - 1f, MathF.Floor( column ) } )
			{
				foreach ( var r in new[] { MathF.Ceiling( row ) - 1f, MathF.Floor( row ) } )
				{
					water |= grid.IsWater( new Coord( (int)c, (int)r ) );
				}
			}

			if ( water )
			{
				result.Add( (((math.Rows * 0.5f) - row) * math.CellSize, ((math.Columns * 0.5f) - column) * math.CellSize) );
			}
		}

		for ( var i = 0; i < w; i++ )
		{
			Add( origin.X + i, origin.Y );
		}

		for ( var i = 0; i < h; i++ )
		{
			Add( origin.X + w, origin.Y + i );
		}

		for ( var i = 0; i < w; i++ )
		{
			Add( origin.X + w - i, origin.Y + h );
		}

		for ( var i = 0; i < h; i++ )
		{
			Add( origin.X, origin.Y + h - i );
		}

		return result;
	}

	private static List<(float X, float Y)> Beads( ZoneGridMath math, Func<Coord, bool> isLand, bool border )
	{
		var result = new List<(float X, float Y)>();
		var seen = new HashSet<(int, int)>();
		var n = border ? BorderBeadsPerCell : BeadsPerCell;
		var cs = math.CellSize;
		int cols = math.Columns, rows = math.Rows;

		bool Land( int c, int r ) => c >= 0 && r >= 0 && c < cols && r < rows && isLand( new Coord( c, r ) );

		var (halfX, halfY) = (rows * cs * 0.5f, cols * cs * 0.5f);

		void Add( float x, float y )
		{
			// An inner line's end point on the border belongs to the border beads, so no bead is drawn twice.
			if ( !border && (MathF.Abs( MathF.Abs( x ) - halfX ) < 1f || MathF.Abs( MathF.Abs( y ) - halfY ) < 1f) )
			{
				return;
			}

			if ( seen.Add( ((int)MathF.Round( x / 8f ), (int)MathF.Round( y / 8f )) ) )
			{
				result.Add( (x, y) );
			}
		}

		// Lines between rows: boundary k lies between row k-1 and row k, at x = (rows/2 - k) cells, running over columns.
		for ( var k = 0; k <= rows; k++ )
		{
			var outer = k == 0 || k == rows;
			if ( outer != border )
			{
				continue;
			}

			var x = ((rows * 0.5f) - k) * cs;
			for ( var c = 0; c < cols; c++ )
			{
				if ( !outer && Land( c, k - 1 ) && Land( c, k ) )
				{
					continue;
				}

				for ( var i = 0; i <= n; i++ )
				{
					Add( x, ((cols * 0.5f) - c - ((float)i / n)) * cs );
				}
			}
		}

		// Lines between columns: boundary k lies between column k-1 and column k, at y = (cols/2 - k) cells, running over rows.
		for ( var k = 0; k <= cols; k++ )
		{
			var outer = k == 0 || k == cols;
			if ( outer != border )
			{
				continue;
			}

			var y = ((cols * 0.5f) - k) * cs;
			for ( var r = 0; r < rows; r++ )
			{
				if ( !outer && Land( k - 1, r ) && Land( k, r ) )
				{
					continue;
				}

				for ( var i = 0; i <= n; i++ )
				{
					Add( ((rows * 0.5f) - r - ((float)i / n)) * cs, y );
				}
			}
		}

		return result;
	}
}
