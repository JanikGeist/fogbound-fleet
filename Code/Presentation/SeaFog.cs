using System.Threading.Tasks;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>
/// Sea fog over the enemy side of the battlefield (GDD §6.2, art direction §4.3): banks up to <see cref="Top"/> high that drift with the
/// wind, reaching far beyond the enemy zone over the whole enemy half of the screen. Toward the own zone the fog thins out across the
/// gap and creeps <see cref="Creep"/> cells into the own grid. A pass on the camera draws it (<see cref="SeaFogScreen"/>, ADR-0033),
/// following each view ray down to the sea or to what stands in the fog. Where fog lies comes from one cover map: over the grid it follows a <see cref="FogField"/>, in
/// which a shot cell thins over <see cref="DissolveSeconds"/> to a light veil. The field is fed only by the attacker's public
/// <see cref="TargetBoard"/> and by presented shots, never by a fleet; the banks and their drift know nothing about either. The map is fine
/// (16 px per cell) over the grid plus <see cref="Pad"/> cells and coarser (8 px) beyond; only the fine part is recomputed and uploaded,
/// and only while something thins. The ocean shader reads the same map and calms the sea under the fog (ADR-0032).
/// </summary>
public sealed class SeaFog : Component
{
	/// <summary>How long a shot cell takes to thin.</summary>
	public const float DissolveSeconds = 0.9f;

	private const int PxPerCell = 16; // fine mask over the grid
	private const int Pad = 4; // cells of fine mask around the grid: covers the gap toward the own zone
	private const int OuterPxPerCell = 8; // coarser mask beyond: still carries the ragged edge toward the own zone
	private const int Reach = 44; // cells the bank reaches beyond the fine mask, past the horizon of every framing
	private const float FadeStart = -0.5f; // cells beyond the enemy border toward the own zone where the bank starts to thin
	private const float Creep = 4f; // cells the faint tail of the bank may creep into the own zone before it is gone
	private const float FadeWobble = 5.5f; // cells the fade line wanders (tongues and bays), so it is no straight wall
	private const float LabelLane = 0.6f; // how much the bank thins in the lane of the coordinate labels just outside the grid (F22)
	private const float BoardVeil = 0.75f; // the banks are thinner over the whole grid, so its lines, letters and markers read
	private const float SeaTint = 0.22f; // how far the calmed water takes the fog's colour
	private const int BlurRadius = 2; // 2/16 = 12% of a cell: the thinned area stays within ~10% of its cell (F18)

	private const float Top = 1300f; // the highest banks: about the height of a mast
	private const int NoiseSize = 256; // texels of the tiling noise the shader drifts
	private const float DriftSpeed = 110f; // units per second: a bank crosses a cell in about 15 s
	private static readonly Color FogColor = new( 0.86f, 0.91f, 0.95f );

	private const int GlowPad = 3, GlowPxPerCell = 6; // the light map: cells around the grid, and its resolution (glows are soft)

	private SeaFogScreen _screen;
	private readonly List<Glow> _glows = new();
	private float[] _glowLight;
	private byte[] _glowPixels;
	private bool _glowLit;
	private Texture _glowTexture;
	private ZoneFrame _frame;
	private FogField _field;
	private Texture _cover; // r: fog for the sea, g: fog drawn (thinner in the label lane)
	private Texture _noiseTexture;
	private float[] _a; // per texel column: row coordinate in cells (0 at the far edge of the grid, + toward world −X)
	private float[] _b; // per texel row: column coordinate in cells (0 at the +Y edge, + toward world −Y)
	private byte[] _noisePixels;
	private byte[] _finePixels; // the fine region packed for sub-rect uploads
	private float _seedX, _seedY; // per-match offset of every noise lookup
	private float[] _bank; // static opacity of the bank outside the grid, with the fade toward the own zone
	private float[] _raw;
	private float[] _blur;
	private byte[] _pixels;
	private int _w;
	private int _h;
	private int _fx0, _fx1, _fy0, _fy1; // fine region in texels, end exclusive
	private bool _dirty = true;
	private bool _ready; // the static bake is done; the fog stays hidden until then
	private FogDensity _density = FogDensity.Full;
	private int _detail = 3;
	private Vector2 _drift;
	private ConditionsDirector _conditions;
	private Color _tint = FogColor;

	/// <summary>The per-cell state behind the mask.</summary>
	public FogField Field => _field;

	/// <summary>True once the static bake is done and the fog is shown.</summary>
	public bool IsReady => _ready;

	/// <summary>Number of mask uploads so far (diagnostics: proves the mask is only rebuilt while something animates).</summary>
	public int Rebuilds { get; private set; }

	/// <summary>Optical thickness of the fog by density setting, through a bank of average density.</summary>
	public static float Thickness( FogDensity density ) => density == FogDensity.Light ? 0.35f : 0.9f;

	/// <summary>How far the sea calms under the fog: none of its foam and glints is left at 1 (Full); Light keeps some of the sea.</summary>
	public static float SeaCalm( FogDensity density ) => density == FogDensity.Light ? 0.6f : 1f;

	/// <summary>Fog strength.</summary>
	public FogDensity Density
	{
		get => _density;
		set => _density = value;
	}

	/// <summary>Detail of the volume (1 to 3, graphics quality): how many steps the shader takes through the fog.</summary>
	public int Detail
	{
		get => _detail;
		set => _detail = Math.Clamp( value, 1, 3 );
	}

	/// <summary>
	/// Builds the fog over the enemy zone <paramref name="frame"/> and the sea around it, fully fogged. <paramref name="towardOwn"/>
	/// points from the enemy zone to the own zone, <paramref name="gapCells"/> is the water between them: the bank fades out across it.
	/// <paramref name="seed"/> shifts the banks, so they and the ragged edge differ per match (same seed, same fog).
	/// </summary>
	public void Setup( ZoneFrame frame, FogDensity density, Vector3 towardOwn, float gapCells, ulong seed = 0 )
	{
		var mixed = unchecked(seed * 0x9E3779B97F4A7C15UL);
		(_seedX, _seedY) = ((mixed >> 40) % 4096, (mixed >> 12) % 4096);
		_field = new FogField( frame.Columns, frame.Rows );
		_frame = frame;
		_density = density;
		int rows = frame.Rows, cols = frame.Columns, outer = Reach * OuterPxPerCell;
		_w = (2 * outer) + ((rows + (2 * Pad)) * PxPerCell);
		_h = (2 * outer) + ((cols + (2 * Pad)) * PxPerCell);
		(_fx0, _fx1, _fy0, _fy1) = (outer, _w - outer, outer, _h - outer);
		_a = AxisCells( _w, outer );
		_b = AxisCells( _h, outer );
		_raw = new float[_w * _h];
		_blur = new float[_w * _h];
		_pixels = new byte[_w * _h * 4];
		_finePixels = new byte[(_fx1 - _fx0) * (_fy1 - _fy0) * 4];
		_drift = new Vector2( _seedX, _seedY ) * 137f; // the seed also moves the banks

		// How far (cells) a point lies beyond the enemy border on the own zone's side; the zones sit on one world axis.
		var fadeEnd = gapCells + Creep;
		Func<float, float, float> own = MathF.Abs( towardOwn.x ) >= MathF.Abs( towardOwn.y )
			? (towardOwn.x < 0 ? ( a, b ) => a - rows : ( a, b ) => -a)
			: (towardOwn.y > 0 ? ( a, b ) => -b : ( a, b ) => b - cols);
		_bank = new float[_w * _h];
		_glowTexture?.Dispose();
		int gw = (rows + (2 * GlowPad)) * GlowPxPerCell, gh = (cols + (2 * GlowPad)) * GlowPxPerCell;
		_glowLight = new float[gw * gh * 3];
		_glowPixels = new byte[gw * gh * 4];
		_glowTexture = Texture.Create( gw, gh, ImageFormat.RGBA8888 ).WithData( _glowPixels ).WithName( "sea_fog_glow" ).Finish();
		_cover = Texture.Create( _w, _h, ImageFormat.RGBA8888 ).WithData( _pixels ).WithName( "sea_fog_cover" ).Finish();
		_ = BakeAsync( own, fadeEnd );
	}

	/// <summary>Takes the fog from the attacker's board (new match, rebuild).</summary>
	public void Sync( TargetBoard board, bool snap )
	{
		_field?.SyncFrom( board, snap );
		_dirty = true;
	}

	/// <summary>A shot at <paramref name="c"/> was presented: its cell dissolves.</summary>
	public void ClearCell( Coord c ) => _field?.ClearCell( c );

	/// <summary>A shot at <paramref name="c"/> hit a ship: the cell clears and the fog around it thins so its fire and smoke read.</summary>
	public void MarkHit( Coord c ) => _field?.MarkHit( c );

	/// <summary>The fleet is revealed: the whole fog dissolves.</summary>
	public void ClearAll() => _field?.ClearAll();

	protected override void OnUpdate()
	{
		if ( _field is null )
		{
			return;
		}

		// The time of day tints the veil (golden fog at golden hour), a little darker than the preset so it stays below the glare.
		_conditions ??= Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		_tint = _conditions?.TimeOfDay is not null ? _conditions.SeaFogTint : FogColor;

		UpdateGlows();

		if ( _field.Advance( Time.Delta, DissolveSeconds ) )
		{
			_dirty = true;
		}

		if ( _dirty && _ready )
		{
			_dirty = false;
			Redraw();
			UploadFine();
			Rebuilds++;
		}

		Send();
	}

	/// <summary>
	/// Sends the fog to its own shader and to the ocean shader, which calms foam, glints and ripples under it (ADR-0032). Scene
	/// attributes, because both read the same values.
	/// </summary>
	private void Send()
	{
		var attributes = Scene.RenderAttributes;
		attributes.Set( "OceanFogCalm", _ready ? SeaCalm( _density ) : 0f );
		if ( !_ready )
		{
			return;
		}

		// Moved step by step, so a change of wind bends the drift instead of making the banks jump.
		var wind = (_conditions?.WindDirection ?? 0f) * (MathF.PI / 180f);
		_drift += new Vector2( MathF.Cos( wind ), MathF.Sin( wind ) ) * (DriftSpeed * Time.Delta);
		var sea = _conditions?.SeaConditions ?? default;
		var sun = new Vector2( sea.TowardsSun.x, sea.TowardsSun.y ).Normal;

		var frame = new Vector4( _frame.WorldPosition.x, _frame.WorldPosition.y, 1f / _frame.CellSize, _frame.WorldPosition.z );
		var grid = new Vector4( _field.Rows, _field.Columns, Pad, Reach );
		var texels = new Vector4( PxPerCell, OuterPxPerCell, 0f, 0f );
		var drift = new Vector4( _drift.x, _drift.y, _drift.x * 1.7f, _drift.y * 1.7f ); // the mist runs ahead of the banks, so shapes change
		attributes.Set( "OceanFogCover", _cover );
		attributes.Set( "OceanFogFrame", frame );
		attributes.Set( "OceanFogGrid", grid );
		attributes.Set( "OceanFogTexels", texels );
		attributes.Set( "OceanFogTint", new Vector4( _tint.r, _tint.g, _tint.b, SeaTint ) );
		attributes.Set( "SeaFogNoise", _noiseTexture );
		attributes.Set( "SeaFogDrift", drift );

		if ( Scene.Camera is not { } camera )
		{
			return;
		}

		if ( !_screen.IsValid() || _screen.GameObject != camera.GameObject )
		{
			_screen?.Destroy();
			_screen = camera.GameObject.Components.GetOrCreate<SeaFogScreen>();
			_screen.Flags |= ComponentFlags.NotSaved;
		}

		var v = _screen.Values;
		v.Set( "Cover", _cover );
		v.Set( "Noise", _noiseTexture );
		v.Set( "Glow", _glowTexture );
		v.Set( "GlowPad", (float)GlowPad );
		v.Set( "Frame", frame );
		v.Set( "Grid", grid );
		v.Set( "Texels", texels );
		v.Set( "Tint", new Vector3( _tint.r, _tint.g, _tint.b ) );
		v.Set( "Drift", drift );
		v.Set( "Shape", new Vector4( Top, Thickness( _density ), _detail == 1 ? 5 : _detail == 2 ? 9 : 14, 1f - (0.5f * Math.Clamp( sea.Grey, 0f, 1f )) ) );
		v.Set( "Light", new Vector4( sun.x, sun.y, MathF.Cos( wind ), MathF.Sin( wind ) ) );
		_screen.Draw = true;
	}

	protected override void OnDisabled()
	{
		Scene?.RenderAttributes.Set( "OceanFogCalm", 0f );
		if ( _screen.IsValid() )
		{
			_screen.Destroy();
		}

		_screen = null;
	}

	protected override void OnDestroy()
	{
		_cover?.Dispose();
		_cover = null;
		_noiseTexture?.Dispose();
		_noiseTexture = null;
		_glowTexture?.Dispose();
		_glowTexture = null;
	}

	// ---------------------------------------------------------------- glows

	private sealed class Glow
	{
		public GameObject Source;
		public Func<float> Level;
		public Color Color;
		public float Strength;
		public float Radius;
	}

	/// <summary>
	/// The fog glows around a light in the enemy zone: <paramref name="source"/> (a miss buoy's lamp or a hit's fire) is followed, and
	/// <paramref name="level"/> (its blink or flicker, about 0 to 1) scales the glow each frame. It lights the fog within
	/// <paramref name="radiusCells"/> from inside, so it shows only where fog is left, and it goes when the source goes. Lights sit on
	/// public cells only (misses and hits), so a glow shows nothing the board does not.
	/// </summary>
	public void AddGlow( GameObject source, Func<float> level, Color color, float radiusCells, float strength )
	{
		if ( _frame is null || source is null )
		{
			return;
		}

		_glows.Add( new Glow { Source = source, Level = level, Color = color, Strength = strength, Radius = radiusCells } );
	}

	/// <summary>Draws the lights into the small light map the fog shader reads.</summary>
	private void UpdateGlows()
	{
		_glows.RemoveAll( g => !g.Source.IsValid() );
		if ( _glows.Count == 0 && !_glowLit )
		{
			return; // the map is dark already
		}

		_glowLit = _glows.Count > 0;
		int w = (_field.Rows + (2 * GlowPad)) * GlowPxPerCell, h = (_field.Columns + (2 * GlowPad)) * GlowPxPerCell;
		Array.Clear( _glowLight );
		foreach ( var glow in _glows )
		{
			var local = (glow.Source.WorldPosition - _frame.WorldPosition) / _frame.CellSize;
			float cx = ((_field.Rows * 0.5f) - local.x + GlowPad) * GlowPxPerCell, cy = ((_field.Columns * 0.5f) - local.y + GlowPad) * GlowPxPerCell;
			float radius = glow.Radius * GlowPxPerCell, power = glow.Level() * glow.Strength;
			for ( var y = Math.Max( 0, (int)(cy - radius) ); y < Math.Min( h, cy + radius ); y++ )
			{
				for ( var x = Math.Max( 0, (int)(cx - radius) ); x < Math.Min( w, cx + radius ); x++ )
				{
					float dx = (x + 0.5f - cx) / radius, dy = (y + 0.5f - cy) / radius;
					var f = 1f - ((dx * dx) + (dy * dy));
					if ( f <= 0f )
					{
						continue;
					}

					var o = ((y * w) + x) * 3;
					f *= f * power; // bright core, soft tail
					_glowLight[o] += glow.Color.r * f;
					_glowLight[o + 1] += glow.Color.g * f;
					_glowLight[o + 2] += glow.Color.b * f;
				}
			}
		}

		for ( int i = 0, o = 0; i < _glowLight.Length; i += 3, o += 4 )
		{
			_glowPixels[o] = (byte)(Math.Clamp( _glowLight[i], 0f, 1f ) * 255);
			_glowPixels[o + 1] = (byte)(Math.Clamp( _glowLight[i + 1], 0f, 1f ) * 255);
			_glowPixels[o + 2] = (byte)(Math.Clamp( _glowLight[i + 2], 0f, 1f ) * 255);
		}

		_glowTexture.Update( new ReadOnlySpan<byte>( _glowPixels ), 0, 0, w, h );
	}

	// ---------------------------------------------------------------- mask

	/// <summary>Cell coordinate of each texel centre along one axis: coarse, fine over the grid plus padding, coarse.</summary>
	private static float[] AxisCells( int size, int outer )
	{
		var cells = new float[size];
		for ( var p = 0; p < size; p++ )
		{
			cells[p] = p < outer ? -Pad - Reach + ((p + 0.5f) / OuterPxPerCell)
				: p < size - outer ? -Pad + ((p - outer + 0.5f) / PxPerCell)
				: -Pad + ((size - (2 * outer)) / (float)PxPerCell) + ((p - (size - outer) + 0.5f) / OuterPxPerCell);
		}

		return cells;
	}

	/// <summary>
	/// Bakes the static part on worker threads (about 0.3 s of work on one core for a 10x10 grid), then draws the fine part, uploads the
	/// whole map and shows the fog: no hitch on the main thread when a match starts or the layout changes.
	/// </summary>
	private async Task BakeAsync( Func<float, float, float> own, float fadeEnd )
	{
		const int Chunks = 8;
		var tasks = new List<Task>();
		for ( var c = 0; c < Chunks; c++ )
		{
			int y0 = _h * c / Chunks, y1 = _h * (c + 1) / Chunks;
			tasks.Add( GameTask.RunInThreadAsync( () => BakeRows( y0, y1, own, fadeEnd ) ) );
		}

		tasks.Add( GameTask.RunInThreadAsync( BakeNoise ) );
		await GameTask.WhenAll( tasks.ToArray() );
		await GameTask.MainThread();
		if ( !this.IsValid() || _cover is null )
		{
			return;
		}

		Redraw();
		_cover.Update( new ReadOnlySpan<byte>( _pixels ), 0, 0, _w, _h );
		_noiseTexture = Texture.Create( NoiseSize, NoiseSize, ImageFormat.RGBA8888 ).WithData( _noisePixels ).WithName( "sea_fog_noise" ).Finish();
		_dirty = false;
		_ready = true;
		Send();
	}

	/// <summary>Tiling cloud noise (four octaves, stretched to the full range), which the shader drifts and layers at two sizes.</summary>
	private void BakeNoise()
	{
		var values = new float[NoiseSize * NoiseSize];
		for ( var y = 0; y < NoiseSize; y++ )
		{
			for ( var x = 0; x < NoiseSize; x++ )
			{
				float sum = 0f, amplitude = 0.5f;
				for ( var cells = 8; cells <= 64; cells *= 2 )
				{
					sum += TilingNoise( x * cells / (float)NoiseSize, y * cells / (float)NoiseSize, cells ) * amplitude;
					amplitude *= 0.5f;
				}

				values[(y * NoiseSize) + x] = sum;
			}
		}

		float low = values.Min(), high = values.Max();
		var pixels = new byte[values.Length * 4];
		for ( var i = 0; i < values.Length; i++ )
		{
			pixels[i * 4] = pixels[(i * 4) + 1] = pixels[(i * 4) + 2] = pixels[(i * 4) + 3] = (byte)((values[i] - low) / (high - low) * 255f);
		}

		_noisePixels = pixels;
	}

	/// <summary>The bank outside the grid with its ragged edge (static), and the coarse texels, which never change, for rows y0 to y1.</summary>
	private void BakeRows( int y0, int y1, Func<float, float, float> own, float fadeEnd )
	{
		int rows = _field.Rows, cols = _field.Columns;
		for ( var py = y0; py < y1; py++ )
		{
			for ( var px = 0; px < _w; px++ )
			{
				float a = _a[px], b = _b[py], na = a + _seedX, nb = b + _seedY;
				var i = (py * _w) + px;
				var toward = own( a, b );
				if ( toward >= fadeEnd )
				{
					Write( i, 0f, 0f ); // past the fade on the own side: nothing there
					continue;
				}

				var outside = MathF.Max( MathF.Max( -a, a - rows ), MathF.Max( MathF.Max( -b, b - cols ), 0 ) );
				var swell = toward + (FadeWobble * 0.5f) <= FadeStart ? 0.5f : (Noise( (na * 0.09f) + 7, (nb * 0.09f) + 23 ) * 0.5f) + (Noise( (na * 0.21f) + 41, (nb * 0.21f) + 3 ) * 0.35f)
					+ (Noise( (na * 0.47f) + 13, (nb * 0.47f) + 29 ) * 0.15f);
				var wobble = Math.Clamp( (swell - 0.5f) * 2f, -0.5f, 0.5f ) * FadeWobble;
				var lane = outside > 0 ? LabelLane * (1f - Smooth( 1f, 1.8f, outside )) : 0f;
				var open = 1f - Smooth( FadeStart, fadeEnd - (FadeWobble * 0.5f), toward + wobble );
				_bank[i] = open > 0f ? 0.15f + (0.7f * open) : 0f; // undoes Tighten: the fade stays as soft as drawn
				if ( outside > 0f )
				{
					Write( i, open, open * (1f - lane) ); // no lane for the sea: foam behind the labels would make them harder to read
				}
			}
		}
	}

	/// <summary>The fine region: the field's levels over the grid, the bank around it, box-blurred and tightened.</summary>
	private void Redraw()
	{
		for ( var py = _fy0; py < _fy1; py++ )
		{
			for ( var px = _fx0; px < _fx1; px++ )
			{
				float a = _a[px], b = _b[py];
				int row = (int)MathF.Floor( a ), col = (int)MathF.Floor( b ); // u ↔ row, v ↔ column
				var i = (py * _w) + px;
				if ( row < 0 || col < 0 || row >= _field.Rows || col >= _field.Columns )
				{
					_raw[i] = _bank[i];
					continue;
				}

				var level = _field.Level( col, row ) * (1f - _field.Relief( col, row ));
				_raw[i] = level * level * (3 - (2 * level));
			}
		}

		Blur( _raw, _blur, true );
		Blur( _blur, _raw, false );

		for ( var py = _fy0; py < _fy1; py++ )
		{
			for ( var px = _fx0; px < _fx1; px++ )
			{
				var i = (py * _w) + px;
				if ( _a[px] >= 0f && _b[py] >= 0f && _a[px] < _field.Rows && _b[py] < _field.Columns )
				{
					var level = Tighten( _raw[i] );
					Write( i, level, level * BoardVeil );
				}
			}
		}
	}

	/// <summary>Uploads only the fine region, the part <see cref="Redraw"/> changes.</summary>
	private void UploadFine()
	{
		var rowBytes = (_fx1 - _fx0) * 4;
		for ( var py = _fy0; py < _fy1; py++ )
		{
			Array.Copy( _pixels, ((py * _w) + _fx0) * 4, _finePixels, (py - _fy0) * rowBytes, rowBytes );
		}

		_cover.Update( new ReadOnlySpan<byte>( _finePixels ), _fx0, _fy0, _fx1 - _fx0, _fy1 - _fy0 );
	}

	/// <summary>Sharpens the blurred level so the veil ends close to the cell edge.</summary>
	private static float Tighten( float level ) => Math.Clamp( (level - 0.15f) / 0.7f, 0, 1 );

	private void Write( int i, float sea, float veil )
	{
		var o = i * 4;
		_pixels[o] = (byte)(Math.Clamp( sea, 0f, 1f ) * 255);
		_pixels[o + 1] = (byte)(Math.Clamp( veil, 0f, 1f ) * 255);
	}

	private static float Smooth( float from, float to, float x )
	{
		var t = Math.Clamp( (x - from) / (to - from), 0, 1 );
		return t * t * (3 - (2 * t));
	}

	private void Blur( float[] src, float[] dst, bool horizontal )
	{
		for ( var py = _fy0; py < _fy1; py++ )
		{
			for ( var px = _fx0; px < _fx1; px++ )
			{
				float sum = 0;
				var count = 0;
				for ( var k = -BlurRadius; k <= BlurRadius; k++ )
				{
					int qx = horizontal ? px + k : px, qy = horizontal ? py : py + k;
					if ( qx < _fx0 || qy < _fy0 || qx >= _fx1 || qy >= _fy1 )
					{
						continue;
					}

					sum += src[(qy * _w) + qx];
					count++;
				}

				dst[(py * _w) + px] = sum / count;
			}
		}
	}

	private static float Hash( int x, int y )
	{
		unchecked
		{
			var h = (x * 374761393) + (y * 668265263);
			h = (h ^ (h >> 13)) * 1274126177;
			return ((h ^ (h >> 16)) & 0xffff) / 65535f;
		}
	}

	/// <summary>Value noise that repeats every <paramref name="period"/> cells.</summary>
	private static float TilingNoise( float x, float y, int period )
	{
		int xi = (int)x, yi = (int)y, xn = (xi + 1) % period, yn = (yi + 1) % period, salt = period * 131;
		float fx = x - xi, fy = y - yi;
		fx = fx * fx * (3 - (2 * fx));
		fy = fy * fy * (3 - (2 * fy));
		var top = MathX.Lerp( Hash( xi + salt, yi ), Hash( xn + salt, yi ), fx );
		return MathX.Lerp( top, MathX.Lerp( Hash( xi + salt, yn ), Hash( xn + salt, yn ), fx ), fy );
	}

	private static float Noise( float x, float y )
	{
		int xi = (int)MathF.Floor( x ), yi = (int)MathF.Floor( y );
		float fx = x - xi, fy = y - yi;
		fx = fx * fx * (3 - (2 * fx));
		fy = fy * fy * (3 - (2 * fy));
		float a = Hash( xi, yi ), b = Hash( xi + 1, yi ), c = Hash( xi, yi + 1 ), d = Hash( xi + 1, yi + 1 );
		var top = a + ((b - a) * fx);
		var bot = c + ((d - c) * fx);
		return top + ((bot - top) * fy);
	}
}
