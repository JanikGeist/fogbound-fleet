using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>
/// A one-cell <see cref="WaterOverlay"/> (outline plus a light fill) that moves between cells: hover, salvo picks and
/// placement feedback. Moving it is free, so the zone grid texture is never redrawn for these (architecture §5.3).
/// </summary>
public sealed class CellHighlight : Component
{
	private static Texture _texture;
	private WaterOverlay _overlay;

	/// <summary>The zone the highlight lives in.</summary>
	[Property] public ZoneFrame Frame { get; set; }

	/// <summary>Colour and opacity.</summary>
	[Property] public Color Color { get; set; } = Color.White;

	/// <summary>The cell shown, or null when hidden.</summary>
	public Coord? Cell { get; private set; }

	/// <summary>Shows the highlight on a cell (null hides it).</summary>
	public void Show( Coord? cell )
	{
		Cell = cell is { } c && Frame is not null && c.X >= 0 && c.Y >= 0 && c.X < Frame.Columns && c.Y < Frame.Rows ? cell : null;
		if ( _overlay is null )
		{
			return;
		}

		_overlay.Enabled = Cell is not null;
		if ( Cell is { } shown )
		{
			WorldPosition = Frame.CellCentre( shown );
		}
	}

	protected override void OnStart()
	{
		_texture ??= MakeTexture( 64 );
		_overlay = GameObject.AddComponent<WaterOverlay>();
		_overlay.Texture = _texture;
		_overlay.Size = new Vector2( Frame.CellSize, Frame.CellSize );
		_overlay.Tint = Color;
		_overlay.Roughness = 0.3f;
		_overlay.Transmission = 0.1f;
		_overlay.NormalDistortion = GridOverlay.SteadyMark; // stays on its cell of the steady grid
		_overlay.SortLayer = 12;
		Show( Cell );
	}

	protected override void OnUpdate()
	{
		if ( _overlay is not null && _overlay.Tint != Color )
		{
			_overlay.Tint = Color;
		}
	}

	private static Texture MakeTexture( int size )
	{
		var data = new byte[size * size * 4];
		for ( var y = 0; y < size; y++ )
		{
			for ( var x = 0; x < size; x++ )
			{
				var edge = MathF.Min( MathF.Min( x + 0.5f, size - x - 0.5f ), MathF.Min( y + 0.5f, size - y - 0.5f ) );
				var a = edge < 4.5f ? 1f : 0.28f;
				var i = ((y * size) + x) * 4;
				data[i] = data[i + 1] = data[i + 2] = 255;
				data[i + 3] = (byte)(a * 255);
			}
		}

		return Texture.Create( size, size, ImageFormat.RGBA8888 ).WithData( data ).WithName( "cell_highlight" ).Finish();
	}
}
