namespace Schiffe.Presentation;

/// <summary>
/// Kinematic float (architecture §5.3, PoC F5): fits a plane through the drawn sea at <see cref="ShipFloatMath.Stations"/> stations
/// along both sides and heaves, pitches and rolls the ship with it, smoothed, while it stays exactly on its cell anchor. A rough sea
/// would wash over a low deck, so the pose keeps the water below the deck edge (<see cref="Clearance"/>): the ship rides the crest
/// instead. The sea is sampled <see cref="Lead"/> seconds ahead, which cancels the smoothing's lag, and only
/// <see cref="SampleRate"/> times a second (staggered per ship, interpolated in between). Without waves (or without a
/// <see cref="WaterBody"/>) the ship simply sits on the anchor.
/// </summary>
public sealed class ShipFloat : Component
{
	/// <summary>Hull length in world units (the stations span 92 % of it).</summary>
	public float Length { get; set; } = 3000f;

	/// <summary>Hull beam in world units.</summary>
	public float Beam { get; set; } = 400f;

	/// <summary>Cell-anchored centre of the ship at the mean water level.</summary>
	public Vector3 Anchor { get; set; }

	/// <summary>Heading in degrees.</summary>
	public float Yaw { get; set; }

	/// <summary>Height of the deck edge above the waterline at a distance along the hull (bow positive), world units.</summary>
	public Func<float, float> Freeboard { get; set; }

	/// <summary>Share of the freeboard kept clear of the water at the stations (0 = water up to the deck edge).</summary>
	public float Clearance { get; set; } = 0.65f;

	/// <summary>Seconds the sea is sampled ahead; also the smoothing time, so the two cancel and the ship rides the waves in phase.</summary>
	public float Lead { get; set; } = 0.3f;

	/// <summary>Sea samples per second (each takes <see cref="ShipFloatMath.Stations"/> × 2 heights).</summary>
	public float SampleRate { get; set; } = 20f;

	/// <summary>0 = afloat, 1 = settled (sunk wreck).</summary>
	public float Sink { get; set; }

	/// <summary>How far a fully sunk ship settles, in world units.</summary>
	public float SinkDrop { get; set; } = 120f;

	/// <summary>Extra roll in degrees at full sink (the list of a wreck).</summary>
	public float SinkList { get; set; } = 12f;

	/// <summary>Degrees of bow-down trim at full sink (a ship nosing under).</summary>
	public float SinkPitch { get; set; } = 7f;

	/// <summary>Steady list in degrees from battle damage (a damaged ship sits slightly low on its wounded side).</summary>
	public float DamageList { get; set; }

	/// <summary>Rocks the ship (a hit, a gun going off): <paramref name="strength"/> 1 is a solid blow. The roll rings out in about a second.</summary>
	public void Kick( float strength ) => _kick = MathF.Max( _kick, strength );

	/// <summary>Current heave above the anchor (verification, and the foam's "digging in").</summary>
	public float Heave => _z;

	/// <summary>Current pitch in degrees.</summary>
	public float Pitch => _pitch;

	/// <summary>Current roll in degrees.</summary>
	public float Roll => _roll;

	private WaterBody _water;
	private float _z;
	private float _pitch;
	private float _roll;
	private bool _initialised;
	private bool _sampled;
	private float _phase;
	private ShipFloatMath.Pose _from;
	private ShipFloatMath.Pose _to;
	private readonly float[] _heights = new float[2 * ShipFloatMath.Stations];
	private readonly float[] _limit = new float[ShipFloatMath.Stations];
	private float _kick;
	private float _kickPhase;

	protected override void OnUpdate()
	{
		if ( !_water.IsValid() )
		{
			_water = Scene.GetAllComponents<WaterBody>().FirstOrDefault();
		}

		var waves = default( ShipFloatMath.Pose );
		if ( _water.IsValid() && _water.Waves )
		{
			// The pose of the sea Lead seconds ahead, interpolated between samples one period apart.
			var period = 1f / MathF.Max( SampleRate, 1f );
			if ( !_sampled )
			{
				_from = WavePose( Lead );
				_to = WavePose( Lead + period );
				_phase = (MathF.Abs( (Anchor.x * 0.37f) + (Anchor.y * 0.61f) ) / 997f) % 1f; // stagger the ships' samples
				_sampled = true;
			}

			_phase += Time.Delta / period;
			if ( _phase >= 1f )
			{
				_phase = MathF.Min( _phase - 1f, 1f );
				_from = _to;
				_to = WavePose( Lead + period );
			}

			waves = ShipFloatMath.Pose.Lerp( _from, _to, _phase );
		}
		else
		{
			waves = new ShipFloatMath.Pose( 0f, 0f, DamageList );
			_sampled = false;
		}

		var targetZ = waves.Heave - (Sink * SinkDrop);
		var targetPitch = waves.Pitch + (Sink * SinkPitch);
		var targetRoll = waves.Roll + (Sink * SinkList);

		if ( !_initialised )
		{
			_z = targetZ;
			_pitch = targetPitch;
			_roll = targetRoll;
			_initialised = true;
		}

		var k = 1f - MathF.Exp( -Time.Delta / MathF.Max( Lead, 0.05f ) );
		_z = _z.LerpTo( targetZ, k );
		_pitch = _pitch.LerpTo( targetPitch, k );
		_roll = _roll.LerpTo( targetRoll, k );

		WorldPosition = Anchor + (Vector3.Up * _z);
		var ring = 0f;
		if ( _kick > 0.01f )
		{
			_kickPhase += Time.Delta * 9f;
			ring = _kick * MathF.Sin( _kickPhase ) * 5f; // degrees of roll
			_kick *= MathF.Exp( -Time.Delta * 3.2f );
		}
		else
		{
			_kick = 0f;
			_kickPhase = 0f;
		}

		WorldRotation = Rotation.From( _pitch, Yaw, _roll + ring );
	}

	/// <summary>The wave pose <paramref name="ahead"/> seconds from now: the plane through the water at the stations, its list from
	/// damage, then lifted and tilted so the deck stays clear (less so as the ship sinks).</summary>
	private ShipFloatMath.Pose WavePose( float ahead )
	{
		var flat = Rotation.FromYaw( Yaw );
		for ( var i = 0; i < ShipFloatMath.Stations; i++ )
		{
			var x = ShipFloatMath.StationX( i, Length );
			for ( var s = 0; s < 2; s++ )
			{
				// Waves also push points sideways: the height is where the surface point above the hull point really is (PoC F13).
				var local = new Vector3( x, ShipFloatMath.StationY( s, Beam ), 0 );
				_heights[(2 * i) + s] = OceanWaves.Height( _water, Anchor + (flat * local), ahead );
			}

			_limit[i] = (Freeboard?.Invoke( x ) ?? 150f) * (1f - Clearance);
		}

		var fit = ShipFloatMath.Fit( _heights, Length, Beam );
		fit = fit with { Roll = fit.Roll + DamageList };
		var clear = ShipFloatMath.Clear( fit, _heights, _limit, Length, Beam );
		return ShipFloatMath.Pose.Lerp( clear, fit, Math.Clamp( Sink, 0f, 1f ) );
	}
}
