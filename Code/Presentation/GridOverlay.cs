using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>What the grid shows on a cell.</summary>
public enum CellMark
{
	/// <summary>Nothing known (open water).</summary>
	None = 0,

	/// <summary>An island cell.</summary>
	Land,

	/// <summary>Shot, missed: white ring.</summary>
	Miss,

	/// <summary>Shot, hit: red cross.</summary>
	Hit,

	/// <summary>Part of a sunk ship whose position is known: dark-red fill and cross.</summary>
	Sunk,
}

/// <summary>
/// The tactical grid of one zone: a <see cref="WaterOverlay"/> with a runtime RGBA texture (PoC F2), lines and
/// markers drawn on the CPU and redrawn <b>only when a cell changes</b> (architecture §5.3). Pixel ↔ cell mapping comes
/// from the zone's <see cref="ZoneFrame"/>. Hover and picks are separate small overlays (<see cref="CellHighlight"/>).
/// </summary>
public sealed class GridOverlay : Component, Component.ExecuteInEditor // the ocean preview shows it in the editor
{
	/// <summary>Texture resolution per cell (PoC: 96).</summary>
	[Property] public int PixelsPerCell { get; set; } = 96;

	/// <summary>Enemy waters: a faint haze over unknown cells.</summary>
	[Property] public bool Hazed { get; set; }

	/// <summary>High-contrast look (GDD §13): luminous cyan lines and a bright border instead of the natural foam lines.</summary>
	public bool HighContrast
	{
		get => _highContrast;
		set
		{
			if ( _highContrast != value )
			{
				_highContrast = value;
				_fullRedraw = true;
			}
		}
	}

	private bool _highContrast;

	/// <summary>Colour-blind palette of the markers (GDD §13): changes the ring, cross and sunk fill colours, never their shapes.</summary>
	public ColourBlindPalette Palette
	{
		get => _palette;
		set
		{
			if ( _palette != value )
			{
				_palette = value;
				_fullRedraw = true;
			}
		}
	}

	private ColourBlindPalette _palette;

	// How a cell edge is drawn.
	private enum EdgeKind : byte
	{
		None,
		Line,
		Shore,
		Border,
	}

	// Tint of the whole overlay: lines are baked at full strength with a faint dark outline and dimmed in clear weather,
	// lifted toward the stored maximum in overcast, rain, storm and dusk (ConditionsDirector.GridBoost).
	private const float ClearStrength = 0.8f;
	private const float BadStrength = 3.2f;
	private ConditionsDirector _conditions;
	private float _boost = -1f;

	private readonly Dictionary<int, byte[]> _tiles = new();
	private readonly HashSet<Coord> _dirtyCells = new();
	private CellMark[] _cells;
	/// <summary>
	/// <see cref="WaterOverlay.NormalDistortion"/> (inches, far too small to see) that marks an overlay as part of the tactical grid:
	/// the ocean shader holds those steady on screen (ADR-0034) and lets all others ride the waves.
	/// </summary>
	public const float SteadyMark = 0.001f;

	private WaterOverlay _overlay;
	private Texture _texture;
	private byte[] _data;
	private bool _fullRedraw = true;

	/// <summary>The zone this grid belongs to.</summary>
	public ZoneFrame Frame => Components.Get<ZoneFrame>();

	/// <summary>Number of texture uploads so far (diagnostics: proves the overlay isn't redrawn per frame).</summary>
	public int Redraws { get; private set; }

	private CellMark[] Cells => _cells ??= new CellMark[Frame.Columns * Frame.Rows];

	/// <summary>The mark on a cell.</summary>
	public CellMark Get( Coord c ) => Cells[(c.Y * Frame.Columns) + c.X];

	/// <summary>Sets a cell's mark; only that cell is redrawn, on the next frame, and only if it changed.</summary>
	public void Set( Coord c, CellMark mark )
	{
		if ( !this.IsValid() || Frame is null )
		{
			return; // torn down (match restarted mid-presentation): nothing to mark
		}

		var i = (c.Y * Frame.Columns) + c.X;
		if ( Cells[i] == mark )
		{
			return;
		}

		var landChanged = Cells[i] == CellMark.Land || mark == CellMark.Land;
		Cells[i] = mark;
		_dirtyCells.Add( c );
		if ( landChanged )
		{
			_fullRedraw = true; // shore lines of the neighbours change too
		}
	}

	/// <summary>Resets every cell: land from the map, everything else from <paramref name="board"/> (or open water).</summary>
	public void Rebuild( GridShape grid, TargetBoard board )
	{
		_cells = new CellMark[Frame.Columns * Frame.Rows];
		foreach ( var c in grid.AllCells )
		{
			Cells[(c.Y * Frame.Columns) + c.X] = grid.IsLand( c ) ? CellMark.Land : board is null ? CellMark.None : FromState( board.StateAt( c ) );
		}

		_fullRedraw = true;
	}

	/// <summary>Maps a public board state to a mark.</summary>
	public static CellMark FromState( CellState s ) => s switch
	{
		CellState.Land => CellMark.Land,
		CellState.Miss => CellMark.Miss,
		CellState.Hit => CellMark.Hit,
		CellState.Sunk => CellMark.Sunk,
		_ => CellMark.None,
	};

	protected override void OnStart()
	{
		_overlay = GameObject.AddComponent<WaterOverlay>();
		var e = Frame.Extent;
		_overlay.Size = new Vector2( e.x, e.y );
		_overlay.Tint = Color.White;
		_overlay.Roughness = 0.35f;
		_overlay.Transmission = 0.15f;
		_overlay.NormalDistortion = SteadyMark;
		_overlay.SortLayer = 10;
	}

	private void ApplyBoost()
	{
		_conditions ??= Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		var boost = _conditions.IsValid() ? _conditions.GridBoost : 0f;
		if ( MathF.Abs( boost - _boost ) < 0.004f )
		{
			return;
		}

		_boost = boost;
		var k = ClearStrength.LerpTo( BadStrength, boost );
		_overlay.Tint = new Color( MathF.Min( k, 3f ), MathF.Min( k, 3f ), MathF.Min( k, 3f ), MathF.Min( k, 1f ) );
	}

	protected override void OnUpdate()
	{
		if ( _overlay is not null )
		{
			ApplyBoost();
		}

		if ( _overlay is null || (!_fullRedraw && _dirtyCells.Count == 0) )
		{
			return;
		}

		if ( _fullRedraw || _texture is null )
		{
			RedrawAll();
		}
		else
		{
			RedrawCells();
		}

		_fullRedraw = false;
		_dirtyCells.Clear();
		Redraws++;
	}

	protected override void OnDestroy()
	{
		_texture?.Dispose();
		_texture = null;
	}

	// Each cell is a tile that depends only on its mark and its four edge kinds, so tiles are drawn once and copied.
	private void RedrawAll()
	{
		var math = Frame.GridMath;
		var ppc = PixelsPerCell;
		var (w, h) = math.TextureSize( ppc );
		_data = new byte[w * h * 4];
		for ( var row = 0; row < Frame.Rows; row++ )
		{
			for ( var col = 0; col < Frame.Columns; col++ )
			{
				CopyTile( new Coord( col, row ), w );
			}
		}

		_texture?.Dispose();
		_texture = Texture.Create( w, h, ImageFormat.RGBA8888 ).WithData( _data ).WithName( "zone_grid" ).Finish();
		_overlay.Texture = _texture;
	}

	private void RedrawCells()
	{
		var ppc = PixelsPerCell;
		var (w, _) = Frame.GridMath.TextureSize( ppc );
		foreach ( var c in _dirtyCells )
		{
			var tile = CopyTile( c, w );
			var (px, py) = Frame.GridMath.CellPixelOrigin( c, ppc );
			_texture.Update( new ReadOnlySpan<byte>( tile ), px, py, ppc, ppc );
		}
	}

	private byte[] CopyTile( Coord c, int textureWidth )
	{
		var ppc = PixelsPerCell;
		var tile = Tile( c );
		var (px, py) = Frame.GridMath.CellPixelOrigin( c, ppc );
		for ( var ty = 0; ty < ppc; ty++ )
		{
			Array.Copy( tile, ty * ppc * 4, _data, (((py + ty) * textureWidth) + px) * 4, ppc * 4 );
		}

		return tile;
	}

	private byte[] Tile( Coord c )
	{
		var mark = Get( c );
		var isLand = mark == CellMark.Land;
		EdgeKind Edge( int dx, int dy )
		{
			var n = c.Offset( dx, dy );
			var inside = n.X >= 0 && n.Y >= 0 && n.X < Frame.Columns && n.Y < Frame.Rows;
			if ( !inside )
			{
				return EdgeKind.Border;
			}

			var nLand = Get( n ) == CellMark.Land;
			return isLand && nLand ? EdgeKind.None : isLand || nLand ? EdgeKind.Shore : EdgeKind.Line;
		}

		var left = Edge( -1, 0 );
		var right = Edge( 1, 0 );
		var top = Edge( 0, -1 );
		var bottom = Edge( 0, 1 );
		var key = (int)mark | ((Hazed ? 1 : 0) << 4) | ((int)left << 5) | ((int)right << 7) | ((int)top << 9) | ((int)bottom << 11) | (PixelsPerCell << 13) | ((HighContrast ? 1 : 0) << 28) | ((int)Palette << 29);
		if ( _tiles.TryGetValue( key, out var cached ) )
		{
			return cached;
		}

		var ppc = PixelsPerCell;
		var tile = new byte[ppc * ppc * 4];
		for ( var ty = 0; ty < ppc; ty++ )
		{
			for ( var tx = 0; tx < ppc; tx++ )
			{
				var (across, down) = ZoneGridMath.TilePixel( tx, ty, ppc );
				var col = Shade( mark, left, right, top, bottom, across, down, ppc );
				var i = ((ty * ppc) + tx) * 4;
				tile[i + 0] = (byte)(System.Math.Clamp( col.r, 0, 1 ) * 255);
				tile[i + 1] = (byte)(System.Math.Clamp( col.g, 0, 1 ) * 255);
				tile[i + 2] = (byte)(System.Math.Clamp( col.b, 0, 1 ) * 255);
				tile[i + 3] = (byte)(System.Math.Clamp( col.a, 0, 1 ) * 255);
			}
		}

		_tiles[key] = tile;
		return tile;
	}

	private static float Coverage( float distancePx, float halfWidthPx ) => System.Math.Clamp( halfWidthPx + 0.75f - distancePx, 0f, 1.5f ) / 1.5f;

	private static Color Over( Color dst, Color src, float a )
	{
		a *= src.a;
		var outA = a + (dst.a * (1 - a));
		if ( outA <= 0 )
		{
			return Color.Transparent;
		}

		var rgb = ((new Vector3( src.r, src.g, src.b ) * a) + (new Vector3( dst.r, dst.g, dst.b ) * dst.a * (1 - a))) / outA;
		return new Color( rgb.x, rgb.y, rgb.z, outA );
	}

	// Look adapted from the PoC v0.3 (foam-white lines, yellow border); shape carries the meaning, colour reinforces it.
	private Color Shade( CellMark mark, EdgeKind left, EdgeKind right, EdgeKind top, EdgeKind bottom, float across, float down, float ppc )
	{
		var c = Color.Transparent;
		var line = HighContrast ? new Color( 0.8f, 1f, 1f, 1f ) : new Color( 0.96f, 0.97f, 0.95f, 1f );
		var border = HighContrast ? new Color( 1f, 0.95f, 0.35f, 1f ) : new Color( 0.98f, 0.93f, 0.62f, 0.95f );
		var lineWidth = HighContrast ? 4.2f : 2.6f;
		var outline = new Color( 0.02f, 0.05f, 0.09f, HighContrast ? 0.5f : 0.42f );
		var outlineWidth = lineWidth + 1.8f;

		switch ( mark )
		{
			case CellMark.None when Hazed:
				c = Over( c, new Color( 0.85f, 0.9f, 0.95f, 0.06f ), 1 );
				break;
			case CellMark.Land:
				break; // like open water: the island itself shows the land (a sand fill rode the waves around it)
			case CellMark.Sunk:
				c = Over( c, PaletteColors.Of( Palette, PaletteRole.SunkFill ), 1 );
				break;
		}

		void Edge( float d, EdgeKind kind )
		{
			c = kind switch
			{
				EdgeKind.Border => Over( c, border, Coverage( d, 4.2f ) ),
				EdgeKind.Shore or EdgeKind.Line => Over( Over( c, outline, Coverage( d, outlineWidth ) ), line, Coverage( d, lineWidth ) ),
				_ => c,
			};
		}

		Edge( across * ppc, left );
		Edge( (1 - across) * ppc, right );
		Edge( down * ppc, top );
		Edge( (1 - down) * ppc, bottom );

		float cx = (across - 0.5f) * ppc, cy = (down - 0.5f) * ppc;
		switch ( mark )
		{
			case CellMark.Miss:
			{
				var d = MathF.Abs( MathF.Sqrt( (cx * cx) + (cy * cy) ) - (ppc * 0.26f) );
				c = Over( c, PaletteColors.Of( Palette, PaletteRole.Miss ), Coverage( d, ppc * 0.045f ) );
				break;
			}
			case CellMark.Hit:
			case CellMark.Sunk:
			{
				var lim = ppc * 0.27f;
				var inside = MathF.Abs( cx ) < lim && MathF.Abs( cy ) < lim;
				var d = inside ? MathF.Min( MathF.Abs( cx - cy ), MathF.Abs( cx + cy ) ) * 0.7071f : 999f;
				c = Over( c, PaletteColors.Of( Palette, PaletteRole.Hit ), Coverage( d, ppc * 0.06f ) );
				break;
			}
		}

		return c;
	}
}
