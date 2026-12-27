namespace Schiffe.Presentation;

/// <summary>
/// The tinted water around the land (M6): one <see cref="WaterOverlay"/> decal per zone, drawn under the grid and its markers
/// (sort layer 8, like the hull foam; the grid is 10), whose texture holds a shallow-water wash that fades with the distance from the
/// shore, a white surf line along it and, on the atoll, a turquoise lagoon inside the ring (a point with land in most directions). The
/// texture uses the grid overlay's mapping (rows along x, mirrored, see <see cref="ZoneGridMath"/>) with one cell of padding around the
/// zone, so it is one draw call that rides the waves. The tint follows the daylight, so it dims under a storm sky instead of glowing.
/// Being under the grid, it never hides a line or a marker. Presentation only.
/// </summary>
public sealed class ShallowsSheet : Component
{
	private const int PxPerCell = 20;
	private const int Pad = 1;
	private const int LagoonPerCell = 6; // samples of the lagoon mask per cell, before it is blurred
	private const int LagoonCells = 3; // water with land all around it that makes a lagoon, in cells
	private const float LagoonBlur = 0.5f; // standard deviation of that blur, in cells

	private WaterOverlay _overlay;
	private Texture _texture;
	private ConditionsDirector _conditions;
	private float _lastLight = -1f;

	/// <summary>Pixels of the texture (width × height), for verification.</summary>
	public (int W, int H) Size { get; private set; }

	/// <summary>Opacity of the most opaque texel (0..255), for verification.</summary>
	public int MaxAlpha { get; private set; }

	/// <summary>The texture's pixels (RGBA) for a zone of <paramref name="zoneRows"/> × <paramref name="zoneColumns"/> cells. Touches no engine object, so it may run on a worker thread.</summary>
	public static byte[] Pixels( int zoneRows, int zoneColumns, IslandShape shape, bool reef )
	{
		var rows = zoneRows + (2 * Pad);
		var cols = zoneColumns + (2 * Pad);
		var w = rows * PxPerCell;
		var h = cols * PxPerCell;
		var data = new byte[w * h * 4];
		var shallowWidth = reef ? 1.5f : 0.95f;
		var shallow = reef ? new Color( 0.16f, 0.84f, 0.78f ) : shape.Ice ? new Color( 0.36f, 0.80f, 0.88f ) : new Color( 0.26f, 0.60f, 0.64f ); // the ice shines up from below
		var lagoon = new Color( 0.10f, 0.78f, 0.74f );
		var lagoonMask = reef ? LagoonMask( shape, rows, cols ) : null;
		for ( var py = 0; py < h; py++ )
		{
			for ( var px = 0; px < w; px++ )
			{
				// The grid overlay's mapping: x runs along the rows, y along the columns, both mirrored.
				var row = (rows * (1f - ((px + 0.5f) / w))) - Pad;
				var col = (cols * (1f - ((py + 0.5f) / h))) - Pad;
				var d = shape.Signed( col, row );
				var i = ((py * w) + px) * 4;

				// The tint runs on under the land, whose meshes cover it: cut at the coast, it would leave a stepped, dark edge.
				var k = IslandShape.Smooth( 1f + (d / shallowWidth) );
				var alpha = k * (reef ? 0.78f : shape.Ice ? 0.62f : 0.46f);
				var colour = shallow;
				if ( lagoonMask is not null )
				{
					var inLagoon = SampleMask( lagoonMask, (col + Pad) * LagoonPerCell, (row + Pad) * LagoonPerCell );
					if ( inLagoon > 0f )
					{
						colour = Color.Lerp( colour, lagoon, inLagoon );
						alpha = MathF.Max( alpha, 0.72f * inLagoon );
					}
				}

				// The surf itself is the ocean shader's (ShoreFoam): it moves with the waves.
				data[i] = (byte)(Math.Clamp( colour.r, 0f, 1f ) * 255f);
				data[i + 1] = (byte)(Math.Clamp( colour.g, 0f, 1f ) * 255f);
				data[i + 2] = (byte)(Math.Clamp( colour.b, 0f, 1f ) * 255f);
				data[i + 3] = (byte)(Math.Clamp( alpha, 0f, 1f ) * 255f);
			}
		}

		return data;
	}

	/// <summary>Builds the overlay over <paramref name="zone"/> from its <see cref="Pixels"/>.</summary>
	public void Setup( ZoneFrame zone, byte[] data )
	{
		var rows = zone.Rows + (2 * Pad);
		var cols = zone.Columns + (2 * Pad);
		var w = rows * PxPerCell;
		var h = cols * PxPerCell;
		Size = (w, h);
		for ( var i = 3; i < data.Length; i += 4 )
		{
			MaxAlpha = Math.Max( MaxAlpha, data[i] );
		}

		_texture = Texture.Create( w, h, ImageFormat.RGBA8888 ).WithData( data ).WithName( "shallows_mask" ).Finish();
		var go = new GameObject( true, "Shallows" ) { Parent = zone.GameObject };
		go.LocalPosition = Vector3.Zero;
		go.LocalRotation = Rotation.Identity;
		_overlay = go.AddComponent<WaterOverlay>();
		_overlay.Size = new Vector2( rows * zone.CellSize, cols * zone.CellSize );
		_overlay.Texture = _texture;
		_overlay.Tint = Color.White;
		_overlay.Roughness = 0.5f;
		_overlay.Transmission = 0.1f;
		_overlay.NormalDistortion = 0f;
		_overlay.SortLayer = 8; // under the grid (10) and its markers
	}

	// How far each point lies in the lagoon (0..1), over the padded zone. IslandShape.Enclosure counts eight directions, so on its own it
	// jumps in blocks at the cell borders; the blur turns it into a soft edge. Null without a ring: a few loose
	// islands also have some water with land in every direction between them.
	private static float[,] LagoonMask( IslandShape shape, int rows, int cols )
	{
		var nx = (cols * LagoonPerCell) + 1;
		var ny = (rows * LagoonPerCell) + 1;
		var mask = new float[nx, ny];
		var inside = 0;
		for ( var j = 0; j < ny; j++ )
		{
			for ( var i = 0; i < nx; i++ )
			{
				var (col, row) = (((float)i / LagoonPerCell) - Pad, ((float)j / LagoonPerCell) - Pad);
				var enclosed = shape.Enclosure( col, row );
				inside += enclosed >= 1f && shape.Signed( col, row ) < 0f ? 1 : 0;
				mask[i, j] = IslandShape.Smooth( (enclosed - 0.5f) / 0.35f );
			}
		}

		return inside >= LagoonCells * LagoonPerCell * LagoonPerCell ? Blur( Blur( mask, 1, 0 ), 0, 1 ) : null;
	}

	// One pass of a separable Gaussian blur along (dx, dy).
	private static float[,] Blur( float[,] source, int dx, int dy )
	{
		var nx = source.GetLength( 0 );
		var ny = source.GetLength( 1 );
		var sigma = LagoonBlur * LagoonPerCell;
		var radius = (int)MathF.Ceiling( sigma * 3f );
		var result = new float[nx, ny];
		for ( var j = 0; j < ny; j++ )
		{
			for ( var i = 0; i < nx; i++ )
			{
				float sum = 0f, weights = 0f;
				for ( var k = -radius; k <= radius; k++ )
				{
					var weight = MathF.Exp( -(k * k) / (2f * sigma * sigma) );
					sum += weight * source[Math.Clamp( i + (k * dx), 0, nx - 1 ), Math.Clamp( j + (k * dy), 0, ny - 1 )];
					weights += weight;
				}

				result[i, j] = sum / weights;
			}
		}

		return result;
	}

	// Bilinear lookup at fractional sample coordinates.
	private static float SampleMask( float[,] mask, float x, float y )
	{
		var i = Math.Clamp( (int)x, 0, mask.GetLength( 0 ) - 2 );
		var j = Math.Clamp( (int)y, 0, mask.GetLength( 1 ) - 2 );
		var near = MathX.Lerp( mask[i, j], mask[i + 1, j], x - i );
		var far = MathX.Lerp( mask[i, j + 1], mask[i + 1, j + 1], x - i );
		return MathX.Lerp( near, far, y - j );
	}

	protected override void OnUpdate()
	{
		_conditions ??= Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		var light = Math.Clamp( 0.3f + (0.8f * (_conditions?.Daylight ?? 1f)), 0.3f, 1f );
		if ( _overlay.IsValid() && MathF.Abs( light - _lastLight ) > 0.005f )
		{
			_lastLight = light;
			_overlay.Tint = new Color( light, light, light, 1f );
		}
	}

	protected override void OnDestroy()
	{
		if ( _overlay.IsValid() )
		{
			_overlay.GameObject.Destroy();
		}

		_texture?.Dispose();
		_texture = null;
	}
}
