#nullable enable

using System;
using System.Collections.Generic;

namespace Schiffe.Core.Grid;

/// <summary>
/// The playable board: its size and which cells are land. Immutable. Land cells can't hold ships and can't be shot at.
/// </summary>
public sealed class GridShape
{
	private readonly bool[] _land;
	private readonly Coord[] _landCells;

	/// <summary>Creates a grid. Land cells outside the grid are rejected, duplicates are ignored.</summary>
	public GridShape( int width, int height, IEnumerable<Coord>? landCells = null )
	{
		if ( width < 1 )
		{
			throw new ArgumentOutOfRangeException( nameof( width ), "must be positive" );
		}

		if ( height < 1 )
		{
			throw new ArgumentOutOfRangeException( nameof( height ), "must be positive" );
		}

		Width = width;
		Height = height;
		_land = new bool[width * height];
		var list = new List<Coord>();
		if ( landCells is not null )
		{
			foreach ( var c in landCells )
			{
				if ( !Contains( c ) )
				{
					throw new ArgumentException( $"land cell {c} is outside the {width}x{height} grid", nameof( landCells ) );
				}

				var i = IndexOf( c );
				if ( !_land[i] )
				{
					_land[i] = true;
					list.Add( c );
				}
			}
		}

		list.Sort();
		_landCells = list.ToArray();
	}

	/// <summary>Number of columns.</summary>
	public int Width { get; }

	/// <summary>Number of rows.</summary>
	public int Height { get; }

	/// <summary>Total number of cells (land and water).</summary>
	public int CellCount => Width * Height;

	/// <summary>Land cells in row-major order.</summary>
	public IReadOnlyList<Coord> LandCells => _landCells;

	/// <summary>Number of land cells.</summary>
	public int LandCount => _landCells.Length;

	/// <summary>Number of water cells.</summary>
	public int WaterCount => CellCount - LandCount;

	/// <summary>True if the cell lies on the grid.</summary>
	public bool Contains( Coord c ) => c.X >= 0 && c.Y >= 0 && c.X < Width && c.Y < Height;

	/// <summary>True if the cell is on the grid and is land.</summary>
	public bool IsLand( Coord c ) => Contains( c ) && _land[IndexOf( c )];

	/// <summary>True if the cell is on the grid and is not land.</summary>
	public bool IsWater( Coord c ) => Contains( c ) && !_land[IndexOf( c )];

	/// <summary>True if the cell is on the outermost ring of the grid.</summary>
	public bool IsEdge( Coord c ) => Contains( c ) && (c.X == 0 || c.Y == 0 || c.X == Width - 1 || c.Y == Height - 1);

	/// <summary>Row-major index of a cell (<c>Y * Width + X</c>). The cell must be on the grid.</summary>
	public int IndexOf( Coord c ) => (c.Y * Width) + c.X;

	/// <summary>Inverse of <see cref="IndexOf"/>.</summary>
	public Coord CoordOf( int index ) => new( index % Width, index / Width );

	/// <summary>All cells in row-major order (land included).</summary>
	public IEnumerable<Coord> AllCells
	{
		get
		{
			for ( var y = 0; y < Height; y++ )
			{
				for ( var x = 0; x < Width; x++ )
				{
					yield return new Coord( x, y );
				}
			}
		}
	}

	/// <summary>All water cells in row-major order.</summary>
	public IEnumerable<Coord> WaterCells
	{
		get
		{
			foreach ( var c in AllCells )
			{
				if ( !_land[IndexOf( c )] )
				{
					yield return c;
				}
			}
		}
	}

	/// <summary>The up to four on-grid cells sharing an edge with <paramref name="c"/> (land included).</summary>
	public IEnumerable<Coord> Neighbours4( Coord c )
	{
		foreach ( var (dx, dy) in Offsets4 )
		{
			var n = c.Offset( dx, dy );
			if ( Contains( n ) )
			{
				yield return n;
			}
		}
	}

	/// <summary>The up to eight on-grid cells around <paramref name="c"/>, diagonals included (land included).</summary>
	public IEnumerable<Coord> Neighbours8( Coord c )
	{
		foreach ( var (dx, dy) in Offsets8 )
		{
			var n = c.Offset( dx, dy );
			if ( Contains( n ) )
			{
				yield return n;
			}
		}
	}

	private static readonly (int, int)[] Offsets4 = { (0, -1), (1, 0), (0, 1), (-1, 0) };

	private static readonly (int, int)[] Offsets8 =
	{
		(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1),
	};
}
