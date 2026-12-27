namespace Schiffe.Presentation;

/// <summary>
/// Foam where the sea meets a visible ship's hull (art direction §4.1, ADR-0025), drawn by the ocean shader per pixel, every frame,
/// from data this component hands to <see cref="HullFoamBuffers"/>:
/// <list type="bullet">
/// <item>The ship's pose (centre, heading, heave, pitch, roll) and its real waterline: the model's hull side at several heights
/// (<see cref="SideY"/>). The shader compares the water's height at each pixel with the hull's, so the foam line follows the
/// model exactly, also when the bow digs into a crest or the ship rolls.</item>
/// <item>At stations along both sides the water's height (<see cref="OceanWaves.Height"/>, the drawn sea) is compared with the
/// hull's waterline. Where the water climbs the hull or drains off it, foam is made in proportion to that relative speed; the swell's
/// orbital motion (u = ωη) throws water against the side it comes from; a dead-slow way (<see cref="Way"/>) parts the water at the
/// bow and leaves wash at the stern; a sinking hull churns. That rate goes into a few seconds of history.</item>
/// <item>The shader reads the history back at the time the foam at a pixel left the hull (distance over spread speed), moved aft by
/// the water streaming past, and lets it decay: a slap bursts at the hull and rolls outward as a fading band.</item>
/// </list>
/// A <see cref="ShipView"/> exists only for ships the player may see and creates this component, so a hidden ship has no foam that
/// could leak its position (pillar 4). The shader keeps the foam inside the ship's own cells (<see cref="MaxLength"/>,
/// <see cref="MaxBeam"/>, PoC F17).
/// </summary>
public sealed class HullFoam : Component
{
	private const int Stations = HullFoamBuffers.Stations;

	/// <summary>Hull length in world units.</summary>
	public float Length { get; set; } = 3000f;

	/// <summary>Hull beam in world units.</summary>
	public float Beam { get; set; } = 400f;

	/// <summary>The longest the foam may reach (the ship's cells along its length).</summary>
	public float MaxLength { get; set; } = float.MaxValue;

	/// <summary>The widest the foam may reach (one cell).</summary>
	public float MaxBeam { get; set; } = float.MaxValue;

	/// <summary>
	/// Speed through the water in units per second (art direction §3.1: the ships hold their cells but read as under way at dead slow).
	/// The water streams past the hull from bow to stern, piles up at the bow and carries the foam aft into a short wake.
	/// </summary>
	public float Way { get; set; } = 26f;

	/// <summary>Half-beam of the hull side at ship-local x and height z, world units (waterline at z = 0): the model's waterline.</summary>
	public Func<float, float, float> SideY { get; set; }

	/// <summary>The float whose anchor, heading and motion the foam follows.</summary>
	public ShipFloat Floater { get; set; }

	/// <summary>True while the ship is in the shader's buffers (verification).</summary>
	public bool Registered => _buffers.IsValid();

	/// <summary>The latest foam rate at each station, port then starboard, stern to bow (verification).</summary>
	public IReadOnlyList<float> Rates => _smooth;

	private HullFoamBuffers _buffers;
	private (float X, float Y, float NX, float NY)[] _stations;
	private float[] _lastImmersion;
	private readonly float[] _smooth = new float[2 * Stations];
	private bool _haveLast;
	private float _climbMean;
	private float _flowAlong;
	private float _sunkFor;

	/// <summary>The sea and weather a sample needs, gathered once per step for every ship.</summary>
	internal readonly record struct SeaNow( WaterBody Water, bool Waves, float FoamAmount, float Wind, float WindDir, float WaveDir,
		float WaveLength, float WaveSpeed )
	{
		public static SeaNow From( WaterBody water, ConditionsDirector conditions )
		{
			var waves = water.IsValid() && water.Waves;
			return new SeaNow( water, waves, conditions?.FoamAmount ?? 0.9f, conditions?.WindSpeed ?? 6f,
				(conditions?.WindDirection ?? 30f).DegreeToRadian(), (waves ? water.WaveDirection : 0f).DegreeToRadian(),
				waves ? water.WaveLength : 3000f, waves ? water.WaveSpeed : 1f );
		}
	}

	protected override void OnUpdate()
	{
		if ( !_buffers.IsValid() && Floater.IsValid() )
		{
			var buffers = HullFoamBuffers.For( Scene );
			if ( buffers is not null && buffers.Register( this ) )
			{
				_buffers = buffers;
			}
		}
	}

	protected override void OnDisabled()
	{
		_buffers?.Unregister( this );
		_buffers = null;
	}

	/// <summary>The hull's half-beam stern to bow at <see cref="HullFoamBuffers.Levels"/> (RGBA per column), for the shader.</summary>
	internal void BuildProfile( Span<float> dst )
	{
		var levels = HullFoamBuffers.Levels;
		for ( var c = 0; c < HullFoamBuffers.ProfileColumns; c++ )
		{
			var x = ((c / (float)(HullFoamBuffers.ProfileColumns - 1)) - 0.5f) * Length;
			for ( var l = 0; l < 4; l++ )
			{
				dst[(c * 4) + l] = MathF.Max( HalfBeam( x, levels[l] ), 0f );
			}
		}
	}

	private float HalfBeam( float x, float z ) => SideY?.Invoke( x, z ) ?? (Beam * 0.5f * MathF.Sqrt( MathF.Max( 0f, 1f - MathF.Pow( 2f * x / Length, 6f ) ) ));

	/// <summary>Pose and flow for the shader (<see cref="HullFoamBuffers.PoseTexels"/> RGBA texels). False once a wreck's foam is gone.</summary>
	internal bool WritePose( SeaNow sea, Span<float> dst )
	{
		if ( !Floater.IsValid() )
		{
			return false;
		}

		var lifetime = Lifetime( sea.Wind );
		if ( _sunkFor > lifetime * 3f )
		{
			return false;
		}

		var position = Floater.WorldPosition;
		var rotation = Floater.WorldRotation;
		var anchor = Floater.Anchor;
		var clipX = MathF.Min( MaxLength, Length * 2f ) * 0.5f;
		var clipY = MathF.Min( MaxBeam, Beam * 4f ) * 0.5f;
		var alive = Floater.Sink >= 0.97f ? 0f : 1f;

		// Texel 0: centre, heading, reach (anything farther is skipped by a single test).
		dst[0] = position.x;
		dst[1] = position.y;
		dst[2] = Floater.Yaw.DegreeToRadian();
		dst[3] = MathF.Sqrt( (clipX * clipX) + (clipY * clipY) ) + Vector3.DistanceBetween( position.WithZ( 0 ), anchor.WithZ( 0 ) );
		// Texel 1: half length, the hull's waterline height and its slope along and across (heave, pitch, roll).
		dst[4] = Length * 0.5f;
		dst[5] = position.z;
		dst[6] = (rotation * Vector3.Forward).z;
		dst[7] = (rotation * Vector3.Left).z;
		// Texel 2: the ship's cells (the foam stays inside them).
		dst[8] = anchor.x;
		dst[9] = anchor.y;
		dst[10] = clipX;
		dst[11] = clipY;
		// Texel 3: the water streaming past (ship frame, + towards the bow), how fast foam spreads off the hull, how long it lives,
		// and the steady froth at the waterline.
		dst[12] = _flowAlong;
		dst[13] = 35f + (2.5f * sea.Wind) + (0.3f * _climbMean) + (Way * 0.4f);
		dst[14] = lifetime;
		dst[15] = (0.25f + (0.35f * sea.FoamAmount)) * alive;
		return true;
	}

	private static float Lifetime( float wind ) => 2.2f + (2f * Math.Clamp( wind / 20f, 0f, 1f ));

	/// <summary>One history sample: the foam rate at each station, port then starboard, stern to bow.</summary>
	internal void Sample( float dt, SeaNow sea, Span<float> dst )
	{
		if ( !Floater.IsValid() )
		{
			return;
		}

		if ( _stations is null || _stations.Length != 2 * Stations )
		{
			_stations = BuildStations();
		}

		var sink = Math.Clamp( Floater.Sink, 0f, 1f );
		_sunkFor = sink >= 0.97f ? _sunkFor + dt : 0f;

		// Ship frame: rotate world vectors by −yaw.
		var yaw = Floater.Yaw.DegreeToRadian();
		float cos = MathF.Cos( -yaw ), sin = MathF.Sin( -yaw );
		(float X, float Y) ToShip( float x, float y ) => ((x * cos) - (y * sin), (x * sin) + (y * cos));
		var waveShip = ToShip( MathF.Cos( sea.WaveDir ), MathF.Sin( sea.WaveDir ) );
		var drift = OceanMath.WindDrift( sea.Wind );
		var windShip = ToShip( MathF.Cos( sea.WindDir ) * drift, MathF.Sin( sea.WindDir ) * drift );

		var position = Floater.WorldPosition;
		var rotation = Floater.WorldRotation;
		var flat = Rotation.FromYaw( Floater.Yaw );
		var anchor = Floater.Anchor;
		var churn = sink is > 0.02f and < 0.97f ? 2.4f : 0f;
		var scale = Math.Clamp( 0.45f + (0.55f * sea.FoamAmount), 0f, 1.6f ) * (sink >= 0.97f ? 0f : 1f);
		var way = sink > 0.02f ? 0f : Way; // a sinking ship has lost way
		var follow = 1f - MathF.Exp( -dt * 3f ); // smooth: a jittery rate draws thin rings around the hull
		float climbSum = 0f, etaSum = 0f;

		for ( var s = 0; s < _stations.Length; s++ )
		{
			var st = _stations[s];
			var local = new Vector3( st.X, st.Y, 0f );
			var hullZ = position.z + (rotation * local).z;
			var eta = sea.Waves ? OceanWaves.Height( sea.Water, anchor + (flat * local) ) : 0f;
			var immersion = anchor.z + eta - hullZ;
			var rate = _haveLast ? (immersion - _lastImmersion[s]) / dt : 0f;
			_lastImmersion[s] = immersion;
			etaSum += eta;

			// The water's horizontal motion against this side (positive = towards the hull).
			var u = OceanMath.OrbitalSpeed( eta, sea.WaveLength, sea.WaveSpeed );
			var against = -(((waveShip.X * u) + windShip.X) * st.NX) - (((waveShip.Y * u) + windShip.Y) * st.NY);
			var climb = MathF.Max( rate, 0f );
			var drain = MathF.Max( -rate, 0f );
			// Under way: the stem parts the water (bow wave), and the stern quarters leave turbulent water behind.
			var wayFoam = st.X > Length * 0.3f ? way * 0.012f * (0.5f + MathF.Max( st.NX, 0f ) * 2f) : st.X < -Length * 0.35f ? way * 0.008f : 0f;
			var target = scale * ((climb * 0.007f) + (drain * 0.0025f) + (MathF.Max( against, 0f ) * 0.004f) + churn + wayFoam);
			_smooth[s] += (target - _smooth[s]) * follow;
			dst[s] = 2.5f * (1f - MathF.Exp( -_smooth[s] / 2.5f )); // soft cap: a gale's slamming must not paint the cell white
			climbSum += climb;
		}

		_haveLast = true;
		_climbMean += ((climbSum / _stations.Length) - _climbMean) * follow;
		var uMean = OceanMath.OrbitalSpeed( etaSum / _stations.Length, sea.WaveLength, sea.WaveSpeed );
		_flowAlong = (waveShip.X * uMean) + windShip.X - way;
	}

	/// <summary>Waterline stations, port (0..15) then starboard (16..31), stern to bow, each with its outward direction (ship frame).</summary>
	private (float, float, float, float)[] BuildStations()
	{
		var list = new (float, float, float, float)[2 * Stations];
		var dx = Length * 0.01f;
		for ( var i = 0; i < Stations; i++ )
		{
			var x = ((i + 0.5f) / Stations - 0.5f) * Length;
			var hw = HalfBeam( x, 0f );
			var slope = (HalfBeam( x + dx, 0f ) - HalfBeam( x - dx, 0f )) / (2f * dx);
			var n = MathF.Sqrt( 1f + (slope * slope) );
			list[i] = (x, hw, -slope / n, 1f / n);
			list[Stations + i] = (x, -hw, -slope / n, -1f / n);
		}

		_lastImmersion = new float[list.Length];
		return list;
	}
}
