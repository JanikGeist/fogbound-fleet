#nullable enable

using System;

namespace Schiffe.Presentation;

/// <summary>
/// The wind sea the ocean shader draws on top of the engine's swell (ADR-0023), engine-free so it is unit tested
/// (<c>OceanMathTests</c>). Inputs are the weather's wind speed (m/s) and foam amount; outputs are the shader parameters of
/// <see cref="OceanSurface"/>.
/// </summary>
public static class OceanMath
{
	/// <summary>Inches per metre: world units are inches.</summary>
	public const float InchesPerMetre = 39.37f;

	/// <summary>Gravity in inches per second squared (the engine's wave dispersion uses the same value).</summary>
	public const float Gravity = 386.09f;

	/// <summary>
	/// Mean-square slope of a wind-roughened sea (Cox and Munk, 1954, clean surface): 0.003 + 0.00512 U. About 0.008 in a calm,
	/// 0.05 in a fresh breeze and 0.13 in a gale. The shader spreads it over its wind-sea bands.
	/// </summary>
	public static float MeanSquareSlope( float windSpeed ) => 0.003f + (0.00512f * Math.Clamp( windSpeed, 0f, 40f ));

	/// <summary>
	/// How much the swell breaks into whitecaps, 0 (none) to 2.5 (a gale). Whitecaps start at about 4 m/s (Beaufort 3) and
	/// grow with the wind; the weather's foam amount (1 = typical) scales them.
	/// </summary>
	public static float Whitecaps( float windSpeed, float foamAmount )
	{
		var w = Math.Clamp( (windSpeed - 3.5f) / 7.5f, 0f, 2.5f );
		return Math.Clamp( w * (0.6f + (0.4f * Math.Max( foamAmount, 0f ))), 0f, 2.5f );
	}

	/// <summary>
	/// How patchy the wind sea is, 0..1. Light airs leave calm streaks and ruffled patches (cat's paws); a gale roughens it
	/// all over.
	/// </summary>
	public static float Gustiness( float windSpeed ) => Math.Clamp( 0.85f - (0.02f * Math.Max( windSpeed, 0f )), 0.35f, 0.85f );

	/// <summary>Surface drift from the wind, in inches per second: about 3 % of the wind speed.</summary>
	public static float WindDrift( float windSpeed ) => 0.03f * Math.Max( windSpeed, 0f ) * InchesPerMetre;

	/// <summary>Deep-water angular frequency of a wave <paramref name="wavelength"/> inches long (ω = √(g k)).</summary>
	public static float AngularFrequency( float wavelength ) =>
		MathF.Sqrt( Gravity * 2f * MathF.PI / MathF.Max( wavelength, 1f ) );

	/// <summary>
	/// Horizontal orbital speed of the surface water at elevation <paramref name="elevation"/> (linear waves: u = ω η, forward under a
	/// crest, backward in a trough), in inches per second.
	/// </summary>
	public static float OrbitalSpeed( float elevation, float wavelength, float speedScale ) =>
		AngularFrequency( wavelength ) * Math.Max( speedScale, 0f ) * elevation;

	/// <summary>The engine's limit on <see cref="WaterBody.WaveHeight"/> (engine 26.12.18), inches.</summary>
	public const float EngineMaxWaveHeight = 256f;

	/// <summary>
	/// How much the ocean shader scales the water's (clamped) wave height to reach the weather's <paramref name="wanted"/> height;
	/// 1 when the engine holds it already or there are no waves.
	/// </summary>
	public static float HeightScale( float wanted, float engine ) => engine > 0f && wanted > engine ? wanted / engine : 1f;

	/// <summary>The heading (degrees, 0..360) a match turns its sea by, the same on every peer for one seed.</summary>
	public static float SeaHeading( ulong seed ) => (float)((seed * 0x9E3779B97F4A7C15UL) >> 40) % 360f;

	/// <summary>
	/// The sea's sixteen Gerstner components (ADR-0023, "the sea"): system (0 main swell along the wave direction, 1 and 2 the cross
	/// swells: 1 long and fast, 2 short and slow, so swells overtake each other; 3 wind chop), wavelength ratio, heading offset in degrees, height weight and phase. <b>The ocean shader
	/// (water.shader_ocean.shader, OceanSystem/OceanRatio/... tables) holds the same numbers</b>; a unit test compares them.
	/// </summary>
	public static readonly (int System, float Ratio, float Offset, float Weight, float Phase)[] Components =
	{
		(0, 1.00f, 0f, 0.150f, 0.0f), (0, 0.81f, 29f, 0.095f, 1.7f), (0, 0.69f, -23f, 0.085f, 4.1f), (0, 0.55f, 49f, 0.055f, 2.6f),
		(0, 0.45f, -43f, 0.045f, 5.3f), (1, 1.47f, 0f, 0.120f, 3.3f), (1, 1.12f, 32f, 0.080f, 0.4f), (1, 0.85f, -37f, 0.055f, 5.9f),
		(1, 0.66f, 17f, 0.040f, 2.2f), (2, 0.59f, 0f, 0.095f, 1.2f), (2, 0.45f, -28f, 0.065f, 4.7f), (2, 0.35f, 42f, 0.045f, 3.8f),
		(3, 0.34f, 74f, 0.016f, 2.9f), (3, 0.28f, -58f, 0.014f, 6.0f), (3, 0.23f, 126f, 0.011f, 1.5f), (3, 0.19f, -154f, 0.009f, 3.4f),
	};

	/// <summary>Sum of the component weights per system (the shader's OceanSystemWeight).</summary>
	public static readonly float[] SystemWeights = { 0.430f, 0.295f, 0.205f, 0.050f };

	/// <summary>Largest slope of the sea's domain warp (the shader's OCEAN_WARP_SLOPE); the compression budget leaves room for it.</summary>
	public const float WarpSlope = 0.25f;

	/// <summary>What the sea is made from: the weather's waves, the cross swells, the wind and the shared wave clock.</summary>
	public readonly record struct SeaState( float Height, float Length, float Direction, float Steepness, float Cross, float AngleA,
		float AngleB, float WindAngle, float Time );

	/// <summary>
	/// The sea's surface on the CPU, the exact mirror of the ocean shader's OceanSea (see <see cref="Components"/>): ships, buoys,
	/// effects and foam float on what is drawn. <see cref="Set"/> caches the per-component terms for one state (one frame).
	/// </summary>
	public sealed class Sea
	{
		private const int Count = 16;
		private readonly float[] _dx = new float[Count];
		private readonly float[] _dy = new float[Count];
		private readonly float[] _k = new float[Count];
		private readonly float[] _phase = new float[Count];
		private readonly float[] _hx = new float[4];
		private readonly float[] _hy = new float[4];
		private readonly float[] _scale = new float[4];
		private readonly float[] _strength = new float[4];
		private SeaState _state;
		private bool _set;
		private float _length;
		private float _compression;

		/// <summary>The state the sea was last set to.</summary>
		public SeaState State => _state;

		/// <summary>Prepares the sea for a state; cheap when nothing changed.</summary>
		public void Set( in SeaState state )
		{
			if ( _set && state == _state )
			{
				return;
			}

			_state = state;
			_set = true;
			_length = MathF.Max( state.Length, 4f );
			_compression = Math.Clamp( state.Steepness, 0f, 1f ) * 0.95f / (1f + WarpSlope);
			var cross = MathF.Max( state.Cross, 0f );
			var total = MathF.Max( SystemWeights[0] + (cross * (SystemWeights[1] + SystemWeights[2])) + SystemWeights[3], 0.0001f );
			for ( var s = 0; s < 4; s++ )
			{
				var a = Heading( s );
				_hx[s] = MathF.Cos( a );
				_hy[s] = MathF.Sin( a );
				_scale[s] = (s == 1 || s == 2 ? cross : 1f) / total;
			}

			for ( var i = 0; i < Count; i++ )
			{
				var c = Components[i];
				var turn = c.Offset * (MathF.PI / 180f);
				float ct = MathF.Cos( turn ), st = MathF.Sin( turn );
				float hx = _hx[c.System], hy = _hy[c.System];
				_dx[i] = (hx * ct) - (hy * st);
				_dy[i] = (hx * st) + (hy * ct);
				_k[i] = 2f * MathF.PI / (_length * c.Ratio);
				_phase[i] = c.Phase - (MathF.Sqrt( Gravity * _k[i] ) * state.Time);
			}
		}

		private float Heading( int s )
		{
			var t = _state;
			var b = s == 0 ? t.Direction : s == 1 ? t.AngleA : s == 2 ? t.AngleB : t.WindAngle;
			var wander = s == 0 ? 0.35f : s == 3 ? 0.26f : 0.49f;
			var rate = s == 0 ? 0.0105f : s == 1 ? 0.0151f : s == 2 ? 0.0127f : 0.0093f;
			return (b * (MathF.PI / 180f)) + (wander * MathF.Sin( (t.Time * rate) + (s * 1.9f) ));
		}

		/// <summary>Strength of a system at a rest point, 0..1 (the shader's OceanEnvelope).</summary>
		public float Envelope( int s, float rx, float ry )
		{
			if ( s == 3 )
			{
				return 1f;
			}

			var time = _state.Time;
			float dx = _hx[s], dy = _hy[s];
			var groupLength = _length * (s == 0 ? 1f : s == 1 ? 1.4f : 0.5f);
			var k = 2f * MathF.PI / groupLength;
			var groupSpeed = 0.5f * MathF.Sqrt( Gravity / k );
			var u = (((rx * dx) + (ry * dy)) - (groupSpeed * time)) / (groupLength * 3f);
			var v = ((-rx * dy) + (ry * dx)) / (groupLength * 2.2f);
			var n = MathF.Sin( (2f * MathF.PI * u) + (s * 2.4f) ) * MathF.Cos( (2f * MathF.PI * v) + (s * 1.1f) + (time * 0.01f) );
			var n2 = MathF.Sin( (2f * MathF.PI * ((0.61f * u) + (0.47f * v)) * 0.73f) + (s * 4.1f) - (time * 0.017f) );
			var e = Math.Clamp( 0.5f + (0.42f * n) + (0.3f * n2), 0f, 1f );
			e = Math.Clamp( (e - 0.2f) / 0.7f, 0f, 1f );
			e = e * e * (3f - (2f * e));
			if ( s == 0 )
			{
				return 0.55f + (0.45f * e);
			}

			var slow = Math.Clamp( 0.5f + (0.8f * MathF.Sin( (time * (s == 1 ? 0.041f : 0.029f)) + (s * 2f) )), 0f, 1f );
			return e * slow;
		}

		/// <summary>The shader's OceanWarp: a slow distortion of the sea's coordinates, and its derivative (columns d/dx, d/dy).</summary>
		public (float X, float Y) Warp( float rx, float ry, out float xx, out float xy, out float yx, out float yy )
		{
			var l = _length;
			var t = _state.Time;
			var amplitude = 0.08f * l;
			float k1 = 2f * MathF.PI / (3.3f * l), k2 = 2f * MathF.PI / (4.6f * l), k3 = 2f * MathF.PI / (3.9f * l), k4 = 2f * MathF.PI / (5.3f * l);
			float q1x = 0.80f * k1, q1y = 0.60f * k1, q2x = -0.50f * k2, q2y = 0.87f * k2;
			float q3x = 0.28f * k3, q3y = -0.96f * k3, q4x = 0.94f * k4, q4y = 0.34f * k4;
			var a1 = (q1x * rx) + (q1y * ry) + 0.7f + (t * 0.013f);
			var a2 = (q2x * rx) + (q2y * ry) + 2.9f - (t * 0.009f);
			var a3 = (q3x * rx) + (q3y * ry) + 4.4f + (t * 0.011f);
			var a4 = (q4x * rx) + (q4y * ry) + 1.3f - (t * 0.007f);
			float c1 = MathF.Cos( a1 ), c2 = 0.6f * MathF.Cos( a2 ), c3 = MathF.Cos( a3 ), c4 = 0.6f * MathF.Cos( a4 );
			xx = amplitude * ((c1 * q1x) + (c2 * q2x)); // d warp.x / dx
			xy = amplitude * ((c1 * q1y) + (c2 * q2y)); // d warp.x / dy
			yx = amplitude * ((c3 * q3x) + (c4 * q4x)); // d warp.y / dx
			yy = amplitude * ((c3 * q3y) + (c4 * q4y)); // d warp.y / dy
			return (amplitude * (MathF.Sin( a1 ) + (0.6f * MathF.Sin( a2 ))), amplitude * (MathF.Sin( a3 ) + (0.6f * MathF.Sin( a4 ))));
		}

		/// <summary>Displacement of the rest point (<paramref name="rx"/>, <paramref name="ry"/>) and the horizontal Jacobian (xx, xy, yy).</summary>
		public void Evaluate( float rx, float ry, out float ox, out float oy, out float oz, out float jxx, out float jxy, out float jyy ) =>
			Evaluate( rx, ry, 0f, out ox, out oy, out oz, out jxx, out jxy, out jyy );

		/// <summary>
		/// The same at a mesh vertex <paramref name="footprint"/> inches wide: components too short for it fade out as the shader's
		/// mesh fades them (WATER_MESH_FADE, see <see cref="WaterMesh"/>). 0 keeps every component.
		/// </summary>
		public void Evaluate( float rx, float ry, float footprint, out float ox, out float oy, out float oz, out float jxx, out float jxy, out float jyy )
		{
			ox = oy = oz = 0f;
			jxx = jyy = 1f;
			jxy = 0f;
			if ( !(_state.Height > 0f) )
			{
				return;
			}

			for ( var s = 0; s < 4; s++ )
			{
				_strength[s] = _scale[s] * Envelope( s, rx, ry );
			}

			var (wx, wy) = Warp( rx, ry, out var wxx, out var wxy, out var wyx, out var wyy );
			float px = rx + wx, py = ry + wy;
			float txx = 1f, txy = 0f, tyx = 0f, tyy = 1f;

			for ( var i = 0; i < Count; i++ )
			{
				var k = _k[i];
				var share = Components[i].Weight * _strength[Components[i].System] * (footprint > 0f ? WaterMesh.Resolved( footprint * k ) : 1f);
				var horizontal = _compression * share / k;
				float dx = _dx[i], dy = _dy[i];
				var (sn, cs) = MathF.SinCos( (k * ((dx * px) + (dy * py))) + _phase[i] );
				var gx = k * (dx + (wxx * dx) + (wyx * dy)); // gradient of the phase
				var gy = k * (dy + (wxy * dx) + (wyy * dy));
				ox += dx * horizontal * cs;
				oy += dy * horizontal * cs;
				oz += _state.Height * share * sn;
				var squeeze = horizontal * sn;
				txx -= dx * squeeze * gx;
				txy -= dy * squeeze * gx;
				tyx -= dx * squeeze * gy;
				tyy -= dy * squeeze * gy;
			}

			jxx = txx;
			jxy = 0.5f * (txy + tyx);
			jyy = tyy;
		}

		/// <summary>Height of the surface above the surface point (<paramref name="x"/>, <paramref name="y"/>): finds the rest point that
		/// the waves carry there (bounded Newton solve, as the shader's WaterRestPoint).</summary>
		public float Height( float x, float y )
		{
			if ( !(_state.Height > 0f) )
			{
				return 0f;
			}

			float rx = x, ry = y;
			Evaluate( rx, ry, out var ox, out var oy, out var oz, out var jxx, out var jxy, out var jyy );
			for ( var iteration = 0; iteration < 8; iteration++ )
			{
				float ex = rx + ox - x, ey = ry + oy - y;
				var err = (ex * ex) + (ey * ey);
				if ( err < 0.000001f )
				{
					break;
				}

				var det = MathF.Max( (jxx * jyy) - (jxy * jxy), 0.000001f );
				var ddx = ((jyy * ex) - (jxy * ey)) / det;
				var ddy = ((jxx * ey) - (jxy * ex)) / det;
				var advanced = false;
				for ( var attempt = 0; attempt < 4; attempt++ )
				{
					float cx = rx - ddx, cy = ry - ddy;
					Evaluate( cx, cy, out var cox, out var coy, out var coz, out var cxx, out var cxy, out var cyy );
					float fx = cx + cox - x, fy = cy + coy - y;
					if ( (fx * fx) + (fy * fy) < err )
					{
						(rx, ry, ox, oy, oz, jxx, jxy, jyy) = (cx, cy, cox, coy, coz, cxx, cxy, cyy);
						advanced = true;
						break;
					}

					ddx *= 0.5f;
					ddy *= 0.5f;
				}

				if ( !advanced )
				{
					break;
				}
			}

			return oz;
		}
	}
}
