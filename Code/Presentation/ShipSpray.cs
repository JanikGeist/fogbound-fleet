namespace Schiffe.Presentation;

/// <summary>
/// Spray where the sea slams into a hull: at the bow shoulders and amidships on both sides it watches how fast the water climbs
/// the side (the drawn sea against the float's pose, <see cref="SampleRate"/> times a second) and throws a burst of spray when a
/// wave hits hard. The wind sets how often that happens and how big the spray is: a gale throws sheets of it over the bow every
/// few seconds, a fresh breeze an occasional puff. Only visible ships have one (it lives on <see cref="ShipView"/>, pillar 4).
/// </summary>
public sealed class ShipSpray : Component
{
	/// <summary>The float whose pose the spray compares with the sea.</summary>
	public ShipFloat Floater { get; set; }

	/// <summary>Height of the deck edge above the waterline, world units (the water must reach part of it to throw spray).</summary>
	public float Freeboard { get; set; } = 150f;

	/// <summary>Sea samples per second.</summary>
	public float SampleRate { get; set; } = 15f;

	/// <summary>Seconds before the same spot throws spray again.</summary>
	public float Cooldown { get; set; } = 0.8f;

	private const int Spots = 4;
	private readonly float[] _last = new float[Spots];
	private readonly float[] _ready = new float[Spots];
	private bool _haveLast;
	private float _clock;
	private float _phase;
	private WaterBody _water;
	private ConditionsDirector _conditions;

	protected override void OnStart() => _phase = Sandbox.Game.Random.Float( 0f, 1f ); // stagger the ships' samples

	protected override void OnUpdate()
	{
		if ( !Floater.IsValid() )
		{
			return;
		}

		if ( !_water.IsValid() )
		{
			_water = Scene.GetAllComponents<WaterBody>().FirstOrDefault();
			_conditions = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		}

		_clock += Time.Delta;
		_phase += Time.Delta * SampleRate;
		if ( _phase < 1f )
		{
			return;
		}

		var dt = _phase / SampleRate;
		_phase = 0f;
		if ( !_water.IsValid() || !_water.Waves || Floater.Sink > 0.02f )
		{
			_haveLast = false;
			return;
		}

		var wind = _conditions?.WindSpeed ?? 6f;
		var gale = Math.Clamp( (wind - 6f) / 16f, 0f, 1f ); // 0 in light airs, 1 in a gale
		var threshold = 320f - (180f * gale); // climb speed (units/s) that counts as a slam: rare in a breeze, often in a gale
		var length = Floater.Length;
		var beam = Floater.Beam;
		for ( var i = 0; i < Spots; i++ )
		{
			// Bow shoulders (port, starboard), then amidships (port, starboard).
			var side = i % 2 == 0 ? 1f : -1f;
			var local = i < 2 ? new Vector3( length * 0.4f, side * beam * 0.32f, 0f ) : new Vector3( 0f, side * beam * 0.5f, 0f );
			var hull = WorldTransform.PointToWorld( local );
			var eta = OceanWaves.Height( _water, hull );
			var immersion = Floater.Anchor.z + eta - hull.z;
			var climb = _haveLast ? (immersion - _last[i]) / dt : 0f;
			_last[i] = immersion;
			if ( !_haveLast || _clock < _ready[i] || climb < threshold || immersion < 0.15f * Freeboard )
			{
				continue;
			}

			_ready[i] = _clock + Cooldown;
			var hit = Math.Clamp( 0.4f + ((climb - threshold) / 200f), 0.4f, 1f );
			var strength = hit * (0.35f + (0.65f * gale)) * (i < 2 ? 1f : 0.7f);
			var outward = WorldRotation.Right * -side; // Right is starboard: port spray goes to port
			Spray( hull.WithZ( Floater.Anchor.z + eta ), outward, strength, wind );
		}

		_haveLast = true;
	}

	private void Spray( Vector3 at, Vector3 outward, float strength, float wind )
	{
		var heading = (_conditions?.WindDirection ?? 30f).DegreeToRadian();
		var drift = new Vector3( MathF.Cos( heading ), MathF.Sin( heading ), 0f ) * (25f * wind); // the wind carries it off
		var tone = 1f - (0.3f * Vfx.Gloom); // unlit sprites: keep them from glowing under a storm sky
		var spray = new Color( tone, tone, tone );
		var mist = new Color( 0.86f * tone, 0.92f * tone, 0.96f * tone );

		// A fan of droplets thrown up and out, drawn as streaks along their flight.
		Vfx.Spawn( GameObject.Parent, "Bow spray", at + (outward * 60f), new Vfx.Spec
		{
			LifeMin = 0.7f,
			LifeMax = 1.2f,
			Size = 70f + (50f * strength),
			SizeCurve = new[] { (0f, 0.6f), (1f, 1.4f) },
			AlphaCurve = new[] { (0f, 0f), (0.05f, 0.9f), (0.7f, 0.6f), (1f, 0f) },
			Colors = new[] { spray, mist },
			Speed = 1100f + (1500f * strength),
			Push = (outward * 700f) + drift + new Vector3( 0, 0, -2600f ),
			Damping = 0.3f,
			Burst = 24f + (56f * strength),
			Radius = 140f,
			Max = 96,
			Cone = 34f,
			Stretch = true,
			StretchSeconds = 0.0015f, // the streak scales with size and speed: about three droplets long
		} );

		// The mist it leaves, blown downwind.
		Vfx.Spawn( GameObject.Parent, "Bow spray mist", at + (outward * 120f) + (Vector3.Up * 120f), new Vfx.Spec
		{
			LifeMin = 1.4f,
			LifeMax = 2.2f,
			Size = 260f + (260f * strength),
			SizeCurve = new[] { (0f, 0.5f), (1f, 1.8f) },
			AlphaCurve = new[] { (0f, 0f), (0.15f, 0.3f), (1f, 0f) },
			Colors = new[] { mist },
			Speed = 350f + (500f * strength),
			Push = (drift * 2f) + new Vector3( 0, 0, -250f ),
			Damping = 1.2f,
			Burst = 3f + (6f * strength),
			Radius = 160f,
			Max = 12,
			Cone = 40f,
		} );
	}
}
