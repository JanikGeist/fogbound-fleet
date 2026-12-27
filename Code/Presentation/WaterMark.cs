namespace Schiffe.Presentation;

/// <summary>What a <see cref="WaterMark"/> draws. Meaning is carried by the shape; the colour only supports it.</summary>
public enum MarkShape
{
	/// <summary>A filled cell with an outline: this cell gets hit.</summary>
	Cell,

	/// <summary>A dashed outline without a fill: nothing (more) happens on this cell.</summary>
	Dashed,

	/// <summary>Two chevrons pointing along <see cref="WaterMark.Direction"/>: something runs through this cell.</summary>
	Chevrons,

	/// <summary>One solid arrow along the direction: this is where it comes from.</summary>
	Arrow,

	/// <summary>A bar across the direction: here it stopped.</summary>
	Bar,

	/// <summary>One frame around the whole area.</summary>
	Frame,

	/// <summary>
	/// One cell of an area of any shape: filled, with a thick outline on the sides given as direction bits (1 north, 2 west, 4 south, 8 east).
	/// The outline has a dark edge, so it reads on dark water and on white foam.
	/// </summary>
	Area,
}

/// <summary>
/// A mark drawn on the steady grid (aiming a fleet order, scan frames): one <see cref="WaterOverlay"/> like <see cref="CellHighlight"/>,
/// with shapes that need a direction or cover several cells.
/// </summary>
public sealed class WaterMark : Component
{
	private const int CellPx = 64;
	private static readonly Dictionary<(MarkShape Shape, int Direction, int W, int H), Texture> _textures = new();

	private WaterOverlay _overlay;
	private ZoneFrame _frame;
	private (MarkShape Shape, int Direction, int W, int H) _look;
	private bool _shown;

	/// <summary>Colour and opacity.</summary>
	public Color Color { get; set; } = Color.White;

	/// <summary>Creates a hidden mark in a zone.</summary>
	public static WaterMark Create( ZoneFrame zone, string name )
	{
		var go = new GameObject( true, name );
		go.Parent = zone.GameObject;
		var mark = go.AddComponent<WaterMark>();
		mark._frame = zone;
		return mark;
	}

	/// <summary>World position of a point in the zone in cell units (0,0 = centre of the first cell); also outside the grid.</summary>
	public static Vector3 At( ZoneFrame zone, float column, float row ) => zone.WorldPosition
		+ new Vector3( (((zone.Rows - 1) * 0.5f) - row) * zone.CellSize, (((zone.Columns - 1) * 0.5f) - column) * zone.CellSize, 0 );

	/// <summary>World direction in which an order with this rotation runs (0 = from the west edge, then north, east, south).</summary>
	public static Vector3 Along( int rotation ) => (rotation & 3) switch
	{
		0 => new Vector3( 0, -1, 0 ),
		1 => new Vector3( -1, 0, 0 ),
		2 => new Vector3( 0, 1, 0 ),
		_ => new Vector3( 1, 0, 0 ),
	};

	/// <summary>Shows a shape centred on a point (in cell units) over <paramref name="w"/> × <paramref name="h"/> cells.</summary>
	public void Show( MarkShape shape, float column, float row, Color color, int direction = 0, int w = 1, int h = 1 )
	{
		_look = (shape, shape == MarkShape.Area ? direction & 15 : shape is MarkShape.Chevrons or MarkShape.Arrow or MarkShape.Bar ? direction & 3 : 0, w, h);
		_shown = true;
		Color = color;
		WorldPosition = At( _frame, column, row );
		Apply();
	}

	/// <summary>Hides the mark.</summary>
	public void Hide()
	{
		_shown = false;
		Apply();
	}

	protected override void OnStart()
	{
		_overlay = GameObject.AddComponent<WaterOverlay>();
		_overlay.Roughness = 0.3f;
		_overlay.Transmission = 0.1f;
		_overlay.NormalDistortion = GridOverlay.SteadyMark; // stays on the steady grid
		_overlay.SortLayer = 13;
		Apply();
	}

	protected override void OnUpdate()
	{
		if ( _overlay is not null && _overlay.Tint != Color )
		{
			_overlay.Tint = Color;
		}
	}

	private void Apply()
	{
		if ( _overlay is null )
		{
			return;
		}

		_overlay.Enabled = _shown;
		if ( _shown )
		{
			_overlay.Texture = TextureOf( _look );
			_overlay.Size = new Vector2( _look.H, _look.W ) * _frame.CellSize; // x runs along the rows (north), y along the columns (west)
			_overlay.Tint = Color;
		}
	}

	private static Texture TextureOf( (MarkShape Shape, int Direction, int W, int H) look )
	{
		if ( _textures.TryGetValue( look, out var known ) && known.IsValid() )
		{
			return known;
		}

		// Texture x runs north, y runs west (ZoneGridMath.PixelToLocal).
		int tw = look.H * CellPx, th = look.W * CellPx;
		var forward = WaterMark.Along( look.Direction );
		var data = new byte[tw * th * 4];
		for ( var y = 0; y < th; y++ )
		{
			for ( var x = 0; x < tw; x++ )
			{
				float px = x + 0.5f - (tw * 0.5f), py = y + 0.5f - (th * 0.5f);
				var along = ((px * forward.x) + (py * forward.y)) / CellPx;
				var across = MathF.Abs( (px * forward.y) - (py * forward.x) ) / CellPx;
				var edge = MathF.Min( MathF.Min( x + 0.5f, tw - x - 0.5f ), MathF.Min( y + 0.5f, th - y - 0.5f ) );
				var i = ((y * tw) + x) * 4;
				var (shade, alpha) = look.Shape == MarkShape.Area ? AreaPixel( look.Direction, x, y ) : (1f, Alpha( look.Shape, along, across, edge, x, y ));
				data[i] = data[i + 1] = data[i + 2] = (byte)(shade * 255);
				data[i + 3] = (byte)(System.Math.Clamp( alpha, 0f, 1f ) * 255);
			}
		}

		var texture = Texture.Create( tw, th, ImageFormat.RGBA8888 ).WithData( data ).WithName( $"water_mark_{look.Shape}" ).Finish();
		_textures[look] = texture;
		return texture;
	}

	// Brightness and opacity of an area cell: the outline, its dark edge towards the inside, then the fill.
	private static (float Shade, float Alpha) AreaPixel( int sides, int x, int y )
	{
		var d = float.MaxValue;
		d = (sides & 1) != 0 ? MathF.Min( d, CellPx - x - 0.5f ) : d;
		d = (sides & 2) != 0 ? MathF.Min( d, CellPx - y - 0.5f ) : d;
		d = (sides & 4) != 0 ? MathF.Min( d, x + 0.5f ) : d;
		d = (sides & 8) != 0 ? MathF.Min( d, y + 0.5f ) : d;
		return d < 9f ? (1f, 1f) : d < 13f ? (0.02f, 0.8f) : (1f, 0.32f);
	}

	// along and across in cells from the middle, edge in pixels from the border.
	private static float Alpha( MarkShape shape, float along, float across, float edge, int x, int y )
	{
		float Line( float distance, float half ) => System.Math.Clamp( (half - distance) * CellPx, 0f, 1f );
		switch ( shape )
		{
			case MarkShape.Cell:
				return edge < 4.5f ? 1f : 0.4f;
			case MarkShape.Dashed:
				return edge < 3.5f && (((x + 4) / 8) + ((y + 4) / 8)) % 2 == 0 ? 0.9f : 0f;
			case MarkShape.Chevrons:
				var chevron = across < 0.3f ? MathF.Max( Line( MathF.Abs( along - 0.26f + (across * 0.8f) ), 0.055f ), Line( MathF.Abs( along + 0.08f + (across * 0.8f) ), 0.055f ) ) : 0f;
				return MathF.Max( chevron, edge < 3f ? 0.8f : 0.22f );
			case MarkShape.Arrow:
				var head = along > 0f && along < 0.42f && across < (0.42f - along) * 0.85f;
				var shaft = along <= 0f && along > -0.4f && across < 0.12f;
				return head || shaft ? 1f : 0f;
			case MarkShape.Bar:
				return MathF.Abs( along ) < 0.09f && across < 0.46f ? 1f : 0f;
			default:
				return edge < 6f ? 1f : edge < 12f ? 0.45f : 0.08f;
		}
	}
}
