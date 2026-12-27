namespace Schiffe.Presentation;

/// <summary>
/// Lets the sea meet the islands instead of cutting through them. One per <see cref="IslandField"/> (zone): the height field the
/// field sampled (16 per cell, the grid plus <see cref="IslandShape.ShelterReach"/> cells around it) as an R32F texture, and the mapping from world xy to its texels.
/// The first one in the scene sends both zones to the ocean shader as scene render attributes (<c>OceanShore*</c>, read by
/// <c>water.shader_ocean.shader</c>), which uses them twice:
/// <list type="bullet">
/// <item>the sea runs out towards the islands (<see cref="Calm"/>: its height is limited to a beach's at the waterline, and it never sinks
/// below the seabed), so no crest rolls over an island, in a storm either; <see cref="OceanWaves"/> applies the same, so floats and ships stay on the drawn
/// water;</item>
/// <item>surf: where the water runs thin over the ground it is swash foam that climbs the beach and drains with every wave, and over
/// the ramp in front of the beach lines of surf roll in to the shore.</item>
/// </list>
/// Presentation only.
/// </summary>
public sealed class ShoreFoam : Component
{
	private static readonly List<ShoreFoam> _active = new();

	private Texture _texture;
	private float[] _ground;
	private int _width;
	private int _height;
	private Vector3 _base;
	private Vector3 _alongI;
	private Vector3 _alongJ;

	// The world frame, refreshed every update: texel coordinates t = (dot( xy - origin, U ), dot( xy - origin, V )).
	private Vector2 _origin;
	private float _z;
	private Vector2 _u;
	private Vector2 _v;
	private bool _framed;

	/// <summary>The ground heights (world units above the sea, row-major, <paramref name="width"/> × <paramref name="height"/>).</summary>
	/// <param name="ground">Heights; texel (i, j) lies at <paramref name="at"/> + i <paramref name="alongI"/> + j <paramref name="alongJ"/>.</param>
	/// <param name="width">Texels along i.</param>
	/// <param name="height">Texels along j.</param>
	/// <param name="at">Local position of texel (0, 0) (relative to this object).</param>
	/// <param name="alongI">Local step from one texel to the next along i.</param>
	/// <param name="alongJ">Local step along j.</param>
	public void Setup( float[] ground, int width, int height, Vector3 at, Vector3 alongI, Vector3 alongJ )
	{
		_ground = ground;
		_width = width;
		_height = height;
		_base = at;
		_alongI = alongI;
		_alongJ = alongJ;
		var bytes = new byte[ground.Length * 4];
		for ( var k = 0; k < ground.Length; k++ )
		{
			var bits = BitConverter.SingleToInt32Bits( ground[k] );
			bytes[k * 4] = (byte)bits;
			bytes[(k * 4) + 1] = (byte)(bits >> 8);
			bytes[(k * 4) + 2] = (byte)(bits >> 16);
			bytes[(k * 4) + 3] = (byte)(bits >> 24);
		}

		_texture = Texture.Create( width, height, ImageFormat.R32F ).WithData( bytes ).WithName( "shore_ground" ).Finish();
		Frame();
	}

	/// <summary>
	/// The sea around the islands at a world point, given the open sea's height there (above the mean water level): the swell's
	/// height is softly limited towards the shore (28 units at the waterline, the open sea from 1.5 cells out) and never sinks below the seabed. <paramref name="tilt"/>
	/// is the share of the slope left. The ocean shader's <c>OceanShoreCalm</c> computes the same.
	/// </summary>
	public static float Calm( Vector3 world, float height, out float tilt )
	{
		tilt = 1f;
		if ( _active.Count == 0 )
		{
			return height;
		}

		var ground = -10000f;
		for ( var k = 0; k < _active.Count && k < 2; k++ )
		{
			ground = MathF.Max( ground, _active[k].GroundAt( world.x, world.y ) );
		}

		var away = MathF.Max( IslandShape.Floor - ground, 0f ) / IslandShape.ShelterFall; // cells past the foot of the slope
		if ( away >= 1.25f )
		{
			return height;
		}

		var limit = 28f + (250f * Math.Clamp( (8f - ground) / 308f, 0f, 1f )) + (1000f * away);
		var share = 1f / MathF.Sqrt( 1f + (height * height / (limit * limit)) );
		var open = SmoothStep( 0.25f, 1.25f, away );
		var z = height * Lerp( share, 1f, open );
		var bed = MathF.Min( ground + 15f, -15f );
		var h = MathF.Max( 30f - MathF.Abs( z - bed ), 0f ) / 30f;
		tilt = Lerp( share * share * share, 1f, open ) * Math.Clamp( ((z - bed) / 30f) + 0.5f, 0f, 1f );
		return MathF.Max( z, bed ) + (h * h * 7.5f);
	}

	protected override void OnEnabled() => _active.Add( this );

	protected override void OnDisabled()
	{
		_active.Remove( this );
		if ( _active.Count == 0 )
		{
			Scene?.RenderAttributes.Set( "OceanShoreCount", 0 ); // nobody is left to send it
		}
	}

	protected override void OnUpdate()
	{
		Frame();
		if ( _active.Count == 0 || _active[0] != this )
		{
			return; // the first one sends both zones
		}

		var attributes = Scene.RenderAttributes;
		var count = Math.Min( _active.Count, 2 );
		attributes.Set( "OceanShoreCount", count );
		for ( var k = 0; k < count; k++ )
		{
			_active[k].Send( attributes, k == 0 ? "A" : "B" );
		}
	}

	// Solve world = base + a alongI + b alongJ for the texel coordinates (a, b).
	private void Frame()
	{
		if ( _texture is null )
		{
			return;
		}

		var t = GameObject.WorldTransform;
		var b = t.PointToWorld( _base );
		var ei = t.PointToWorld( _base + _alongI ) - b;
		var ej = t.PointToWorld( _base + _alongJ ) - b;
		var det = (ei.x * ej.y) - (ei.y * ej.x);
		_framed = MathF.Abs( det ) > 1e-6f;
		if ( !_framed )
		{
			return;
		}

		_origin = new Vector2( b.x, b.y );
		_z = WorldPosition.z;
		_u = new Vector2( ej.y / det, -ej.x / det );
		_v = new Vector2( -ei.y / det, ei.x / det );
	}

	private void Send( RenderAttributes attributes, string slot )
	{
		if ( !_framed )
		{
			return;
		}

		// The shader's t = (dot( xy - origin, U.xy ), dot( xy - origin, V.xy )) × (U.w, V.w).
		attributes.Set( $"OceanShore{slot}", _texture );
		attributes.Set( $"OceanShoreOrigin{slot}", new Vector4( _origin.x, _origin.y, _z, 0f ) );
		attributes.Set( $"OceanShoreU{slot}", new Vector4( _u.x / _width, _u.y / _width, 0f, _width ) );
		attributes.Set( $"OceanShoreV{slot}", new Vector4( _v.x / _height, _v.y / _height, 0f, _height ) );
	}

	// The ground's world height at a world point, bilinear between texel centres like the shader, or far below where this zone has none.
	private float GroundAt( float x, float y )
	{
		if ( !_framed || _ground is null )
		{
			return -10000f;
		}

		var rx = x - _origin.x;
		var ry = y - _origin.y;
		var tx = (rx * _u.x) + (ry * _u.y);
		var ty = (rx * _v.x) + (ry * _v.y);
		if ( tx < -0.5f || ty < -0.5f || tx > _width - 0.5f || ty > _height - 0.5f )
		{
			return -10000f;
		}

		var cx = Math.Clamp( tx, 0f, _width - 1 );
		var cy = Math.Clamp( ty, 0f, _height - 1 );
		var i0 = (int)MathF.Floor( cx );
		var j0 = (int)MathF.Floor( cy );
		var i1 = Math.Min( i0 + 1, _width - 1 );
		var j1 = Math.Min( j0 + 1, _height - 1 );
		var fx = cx - i0;
		var fy = cy - j0;
		var a = _ground[(j0 * _width) + i0];
		var b = _ground[(j0 * _width) + i1];
		var c = _ground[(j1 * _width) + i0];
		var d = _ground[(j1 * _width) + i1];
		return _z + Lerp( Lerp( a, b, fx ), Lerp( c, d, fx ), fy );
	}

	private static float Lerp( float a, float b, float t ) => a + ((b - a) * t);

	private static float SmoothStep( float a, float b, float x )
	{
		var t = Math.Clamp( (x - a) / (b - a), 0f, 1f );
		return t * t * (3f - (2f * t));
	}

	protected override void OnDestroy()
	{
		_active.Remove( this );
		Scene?.RenderAttributes.Set( "OceanShoreCount", 0 );
		_texture?.Dispose();
		_texture = null;
	}
}
