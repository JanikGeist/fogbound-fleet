#nullable enable

using System;
using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>
/// The Coord ↔ zone-plane math, engine-free so it is unit tested (tests/Schiffe.Core.Tests/ZoneGridMathTests.cs).
/// Only <see cref="ZoneFrame"/> uses it; nothing else in the game converts between cells and positions.
/// <para>Local zone plane: origin at the zone centre, Source axes (+X forward = away from the tactical camera,
/// +Y left). Column 0 ("A") is on the camera's left (+Y), row 0 ("1") is the far row (+X), as in the PoC.</para>
/// <para>Overlay texture: the engine's <c>WaterOverlay</c> projects texture U along +X and V along +Y, starting at
/// the −X/−Y corner, which is mirrored on both axes against the cell convention (PoC finding F3). Pixel (0, 0)
/// is therefore the near-right corner, cell (last column, last row).</para>
/// </summary>
public readonly struct ZoneGridMath
{
	/// <summary>Creates the math for a grid of <paramref name="columns"/> × <paramref name="rows"/> cells.</summary>
	public ZoneGridMath( int columns, int rows, float cellSize )
	{
		if ( columns <= 0 || rows <= 0 || cellSize <= 0f )
		{
			throw new ArgumentOutOfRangeException( nameof( columns ), "grid size and cell size must be positive" );
		}

		Columns = columns;
		Rows = rows;
		CellSize = cellSize;
	}

	/// <summary>Cells along the column axis (letters, world −Y).</summary>
	public int Columns { get; }

	/// <summary>Cells along the row axis (numbers, world −X).</summary>
	public int Rows { get; }

	/// <summary>Edge length of a cell in world units.</summary>
	public float CellSize { get; }

	/// <summary>Zone extent along local X (rows) and Y (columns): the overlay footprint.</summary>
	public (float X, float Y) Extent => (Rows * CellSize, Columns * CellSize);

	/// <summary>Centre of a cell on the local plane.</summary>
	public (float X, float Y) CellCentre( Coord c )
	{
		return ((((Rows - 1) * 0.5f) - c.Y) * CellSize, (((Columns - 1) * 0.5f) - c.X) * CellSize);
	}

	/// <summary>The cell under a local point, if it lies inside the zone.</summary>
	public bool TryCellAt( float x, float y, out Coord cell )
	{
		var col = (int)MathF.Floor( (Columns * 0.5f) - (y / CellSize) );
		var row = (int)MathF.Floor( (Rows * 0.5f) - (x / CellSize) );
		cell = new Coord( col, row );
		return col >= 0 && row >= 0 && col < Columns && row < Rows;
	}

	/// <summary>Overlay texture size for <paramref name="pixelsPerCell"/> (width follows U = +X = rows).</summary>
	public (int Width, int Height) TextureSize( int pixelsPerCell ) => (Rows * pixelsPerCell, Columns * pixelsPerCell);

	/// <summary>
	/// The cell under overlay pixel (<paramref name="px"/>, <paramref name="py"/>), plus where in the cell it lies:
	/// <c>Across</c> 0→1 from the cell's left edge to its right (camera view), <c>Down</c> 0→1 from its far edge
	/// to its near edge.
	/// </summary>
	public (Coord Cell, float Across, float Down) PixelToCell( int px, int py, int pixelsPerCell )
	{
		var (w, h) = TextureSize( pixelsPerCell );
		var u = 1f - ((px + 0.5f) / w); // mirrored (F3)
		var v = 1f - ((py + 0.5f) / h);
		var gx = v * Columns;
		var gy = u * Rows;
		var col = Math.Clamp( (int)gx, 0, Columns - 1 );
		var row = Math.Clamp( (int)gy, 0, Rows - 1 );
		return (new Coord( col, row ), gx - col, gy - row);
	}

	/// <summary>
	/// Top-left overlay pixel of a cell's square tile (each cell is a <paramref name="pixelsPerCell"/>² block, mirrored:
	/// see <see cref="TilePixel"/> for the layout inside the block).
	/// </summary>
	public (int Px, int Py) CellPixelOrigin( Coord c, int pixelsPerCell )
	{
		return ((Rows - 1 - c.Y) * pixelsPerCell, (Columns - 1 - c.X) * pixelsPerCell);
	}

	/// <summary>
	/// Position inside a cell of tile pixel (<paramref name="tx"/>, <paramref name="ty"/>), relative to
	/// <see cref="CellPixelOrigin"/>: texture x runs along the cell's down axis and y along its across axis, both
	/// mirrored. Agrees with <see cref="PixelToCell"/> for every pixel (unit tested), so a tile can be drawn once and
	/// copied into any cell.
	/// </summary>
	public static (float Across, float Down) TilePixel( int tx, int ty, int pixelsPerCell )
	{
		return (1f - ((ty + 0.5f) / pixelsPerCell), 1f - ((tx + 0.5f) / pixelsPerCell));
	}

	/// <summary>
	/// Where the engine projects the centre of overlay pixel (<paramref name="px"/>, <paramref name="py"/>) on the
	/// local plane (U along +X, V along +Y from the −X/−Y corner). Used by the tests to prove the mapping round-trips.
	/// </summary>
	public (float X, float Y) PixelToLocal( int px, int py, int pixelsPerCell )
	{
		var (w, h) = TextureSize( pixelsPerCell );
		var (ex, ey) = Extent;
		return ((((px + 0.5f) / w) - 0.5f) * ex, (((py + 0.5f) / h) - 0.5f) * ey);
	}
}
