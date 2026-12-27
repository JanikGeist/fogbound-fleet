namespace Schiffe.Presentation;

/// <summary>
/// Fireboats: small red boats beside the winner's ships throw up fans of water that arc over and come down as mist. They come and go with the
/// jets; the sound is one take of 6.4 s.
/// </summary>
public sealed class FireboatsEffect : VictoryEffect
{
	private const float Stops = 5.2f;
	private const float Falls = 2.1f; // seconds a drop is in the air
	private const float Gravity = 4400f; // the arcs are as high as a mast twice over, yet fall in Falls seconds
	private const float Nozzle = 175f;

	private static readonly Color Water = Glowing( "#eaf6fb" );
	private static readonly Color Mist = Glowing( "#a9dcf0" );
	private static readonly float[] Fan = { -34f, 0f, 34f };

	private readonly List<Boat> _boats = new();

	private sealed class Boat
	{
		public GameObject Hull;
		public Vector3 At;
		public float Yaw;
		public float Starts;
		public GameObject Jet;
		public GameObject Spray;
		public float Left;
		public int Drops;
	}

	/// <inheritdoc/>
	public override float Seconds => 6f;

	/// <inheritdoc/>
	protected override void Begin()
	{
		var battle = Stage.Radius > 5000f;
		var count = battle ? 5 : 3;
		for ( var i = 0; i < count; i++ )
		{
			if ( Berth( i ) is { } at )
			{
				Launch( at, i * 0.12f );
			}
		}

		Cue( "fireboats", Stage.Centre );
	}

	// Open water beside a ship, well away from the other boats; null if there is none.
	private Vector3? Berth( int n )
	{
		var random = Sandbox.Game.Random;
		var k = ShipScale;
		for ( var i = 0; i < 80; i++ )
		{
			Vector3 at;
			if ( Ship( n ) is { } ship && i < 50 )
			{
				// The one ship of the preview hides what is behind it, so most boats lie on the camera's side.
				var side = (n + i) % 2 == 0 ? 1f : -1f;
				if ( Stage.Radius <= 5000f && Scene.Camera.IsValid() )
				{
					side = MathF.Sign( Vector3.Dot( Scene.Camera.WorldPosition - ship.Float.Anchor, ship.WorldRotation.Right ) ) * (n == 1 ? -1f : 1f);
				}

				at = ship.Float.Anchor + (ship.WorldRotation.Forward * random.Float( -0.6f, 0.6f ) * ship.Float.Length)
					+ (ship.WorldRotation.Right * side * ((ship.Float.Beam * 0.5f) + (random.Float( 700f, 1700f ) * k)));
			}
			else
			{
				at = Stage.Centre + (new Vector3( random.Float( -0.75f, 0.75f ), random.Float( -0.8f, 0.8f ), 0f ) * Stage.Radius);
			}

			at = at.WithZ( 0f );
			var off = at - Stage.Centre;
			var edge = MathF.Max( Stage.Radius * 0.92f, 2600f );
			if ( MathF.Abs( off.x ) < edge && MathF.Abs( off.y ) < edge && IsOpenWater( at, 380f * k )
				&& _boats.All( b => (b.At - at).Length > (i < 30 ? 3200f : 1500f) * k ) )
			{
				return at;
			}
		}

		return null;
	}

	private void Launch( Vector3 at, float starts )
	{
		var k = ShipScale;
		var hull = new GameObject( true, "Fireboat" ) { Parent = GameObject };
		hull.AddComponent<ModelRenderer>().Model = Model.Load( "models/orders/fireboat.vmdl" );
		var yaw = Ship( _boats.Count ) is { } ship ? ship.WorldRotation.Yaw() + (_boats.Count % 2 * 180f) : _boats.Count * 72f;
		yaw += Sandbox.Game.Random.Float( -20f, 20f );
		var boat = new Boat
		{
			Hull = hull,
			At = at,
			Yaw = yaw,
			Starts = starts,
			Jet = Vfx.Spawn( GameObject, "Water jets", at, new Vfx.Spec
			{
				LifeMin = Falls * 0.94f,
				LifeMax = Falls * 1.04f,
				Size = 150f * k,
				SizeCurve = new[] { (0f, 0.5f), (0.4f, 1.2f), (1f, 4f) },
				AlphaCurve = new[] { (0f, 0f), (0.03f, 0.85f), (0.5f, 0.45f), (1f, 0f) },
				Colors = new[] { LitSmoke( Water, 0.4f ), LitSmoke( Water, 0.4f ), LitSmoke( Mist, 0.35f ) },
				Push = new Vector3( 0f, 0f, -Gravity * k ),
				Loop = true,
				Max = 640,
				Stretch = true,
				StretchSeconds = 0.09f / (150f * k),
				StretchMin = 1f,
			} ),
			// Where the jets come down, clear of the boat.
			Spray = Vfx.Spawn( GameObject, "Water mist", at + (((Rotation.FromYaw( yaw ).Forward * 2300f) + (Vector3.Up * 900f)) * k), new Vfx.Spec
			{
				LifeMin = 1.6f,
				LifeMax = 2.4f,
				Size = 1150f * k,
				SizeCurve = new[] { (0f, 0.6f), (1f, 1.9f) },
				AlphaCurve = new[] { (0f, 0f), (0.4f, 0.07f), (1f, 0f) },
				Colors = new[] { LitSmoke( Mist, 0.3f ) },
				Speed = 120f * k,
				Push = (Wind.Way * 420f * Wind.Strength) - (Vector3.Up * 420f * k),
				Loop = true,
				Radius = 1000f * k,
				Max = 60,
			} ),
		};
		_boats.Add( boat );
		At( starts + 0.9f, () => Rate( boat.Spray, 20f ) );
		At( Stops + 0.6f, () => LetFade( boat.Spray, 3f ) );
		At( Stops + 0.1f, () => LetFade( boat.Jet, 3f ) );
		Place( boat );
	}

	private static void Rate( GameObject emitter, float rate )
	{
		if ( emitter.IsValid() && emitter.Components.Get<ParticleEmitter>() is { } e )
		{
			e.Rate = rate * Vfx.ParticleScale;
		}
	}

	private void Place( Boat b )
	{
		var t = Age - b.Starts;
		var shown = Math.Clamp( t / 0.35f, 0.01f, 1f ) * Math.Clamp( (Seconds + 0.9f - Age) / 0.5f, 0f, 1f ); // gone in its own spray
		var swell = MathF.Sin( (Age * 1.6f) + b.Yaw );
		b.Hull.WorldPosition = b.At.WithZ( WaterSurface.Height( Scene, b.At ) - (60f * (1f - shown)) );
		b.Hull.WorldRotation = Rotation.From( Calm ? 0f : swell * 2.5f, b.Yaw, Calm ? 0f : MathF.Cos( (Age * 1.3f) + b.Yaw ) * 4f );
		b.Hull.WorldScale = MathF.Max( 0.01f, shown ) * MathX.Lerp( 1f, 1.7f, (ShipScale - 0.6f) / 0.4f );
	}

	/// <inheritdoc/>
	protected override void Tick()
	{
		var k = ShipScale;
		foreach ( var b in _boats )
		{
			Place( b );
			var t = Age - b.Starts;
			if ( t < 0.15f || Age > Stops )
			{
				continue;
			}

			var power = MathF.Min( 1f, 0.35f + (t / 0.9f) ) * Math.Clamp( (Stops - Age) / 0.5f, 0.35f, 1f );
			var from = b.Hull.WorldTransform.PointToWorld( new Vector3( 150f, 0f, Nozzle ) );
			var sweep = Calm ? 0f : 9f * MathF.Sin( (Age * 1.1f) + b.Yaw );
			// Evenly spaced along the frame and dealt to the three nozzles in turn: random drops clump into beads.
			var rate = 270f * Vfx.ParticleScale;
			for ( b.Left += Time.Delta * rate; b.Left >= 1f; b.Left -= 1f )
			{
				var way = Rotation.FromYaw( b.Yaw + sweep + Fan[b.Drops++ % Fan.Length] + Sandbox.Game.Random.Float( -1.6f, 1.6f ) ).Forward;
				var speed = power * k * Sandbox.Game.Random.Float( 0.985f, 1.015f );
				var velocity = ((way * 1250f) + (Vector3.Up * Gravity * Falls * 0.5f)) * speed;
				Vfx.Throw( b.Jet, from + (velocity * (b.Left / rate)), velocity );
			}
		}
	}
}
