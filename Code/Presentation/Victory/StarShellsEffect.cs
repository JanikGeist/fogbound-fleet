namespace Schiffe.Presentation;

/// <summary>
/// Star shells: five parachute flares open one after the other high over the winner's water and sink slowly, each with a pool of warm light on
/// the sea. A thick trail of smoke and the canopy make them read at midday, when their light alone would not.
/// </summary>
public sealed class StarShellsEffect : VictoryEffect
{
	private const int Shells = 5;
	private const float Interval = 0.5f;

	private static readonly Color[] _colors = { Glowing( "#fff0c4" ), Glowing( "#ffd9a0" ) };

	private readonly List<Shell> _shells = new();

	private sealed class Shell
	{
		public Vector3 At;
		public float Born;
		public float Seed;
		public SkyLight Light;
		public GameObject Canopy;
		public GameObject Smoke;
	}

	/// <inheritdoc/>
	public override float Seconds => 7f;

	/// <inheritdoc/>
	protected override void Begin()
	{
		for ( var i = 0; i < Shells; i++ )
		{
			var n = i;
			At( (i + (i == 0 ? 0f : Sandbox.Game.Random.Float( -0.4f, 0.4f ))) * Interval, () => Open( n ) );
		}

		At( Seconds - 0.8f, () => _shells.ForEach( s => LetFade( s.Smoke, 3f ) ) );
	}

	private void Open( int n )
	{
		var at = Scattered();
		var color = _colors[n % 2];
		var k = Scale;
		var canopy = new GameObject( true, "Parachute" ) { Parent = GameObject };
		canopy.AddComponent<ModelRenderer>().Model = Model.Load( "models/orders/parachute.vmdl" ); // canopy, lines and canister, the flare at its origin
		_shells.Add( new Shell
		{
			At = at,
			Born = Age,
			Seed = n * 1.7f,
			Canopy = canopy,
			Light = SkyLight.Create( Stage, GameObject, at, color, 3400f * k, 5200f * k ),
			Smoke = Vfx.Spawn( GameObject, "Star shell smoke", at, new Vfx.Spec
			{
				LifeMin = 2f,
				LifeMax = 3f,
				Size = 620f * k,
				SizeCurve = new[] { (0f, 0.5f), (1f, 2.6f) },
				AlphaCurve = new[] { (0f, 0f), (0.1f, 0.35f + (0.3f * Daylight)), (1f, 0f) },
				Colors = new[] { LitSmoke( color, 0.4f ), LitSmoke( color, 0.15f ) },
				Speed = 60f * k,
				Push = new Vector3( 200f, 110f, 420f ) * k,
				Damping = 0.4f,
				Rate = 26f,
				Loop = true,
				Radius = 50f * k,
				Max = 80,
			} ),
		} );
		Vfx.Spawn( GameObject, "Star shell pop", at, new Vfx.Spec
		{
			LifeMin = 0.5f,
			LifeMax = 1.1f,
			Size = 1000f * k,
			SizeCurve = new[] { (0f, 0.4f), (1f, 1.8f) },
			AlphaCurve = new[] { (0f, 0.8f), (1f, 0f) },
			Colors = new[] { color * 6f, LitSmoke( color, 0.2f ) },
			Speed = 2200f * k,
			Drag = 12.0f,
			Burst = 10,
			Radius = 80f * k,
			Max = 16,
		} );
		Cue( "star_shell", at );
	}

	/// <summary>A random spot in the sky, the one of a few that is farthest from the other shells as the camera sees them.</summary>
	private Vector3 Scattered()
	{
		var best = Vector3.Zero;
		var room = -1f;
		for ( var i = 0; i < 7; i++ )
		{
			var random = Sandbox.Game.Random;
			var at = Sky( random.Float( -0.6f, 0.55f ), random.Float( -0.9f, 0.9f ), random.Float( 0.42f, 0.95f ) );
			var free = _shells.Count == 0 ? 0f : _shells.Min( s => Seen( at - s.At ) );
			if ( free > room )
			{
				(best, room) = (at, free);
			}
		}

		return best;
	}

	/// <summary>Distance in the picture: the tactical camera looks down at about 48°, so far away and high up are the same direction.</summary>
	private static float Seen( Vector3 d ) => MathF.Sqrt( (d.y * d.y) + MathF.Pow( (d.x * 0.74f) + (d.z * 0.67f), 2f ) );

	/// <inheritdoc/>
	protected override void Tick()
	{
		foreach ( var s in _shells )
		{
			var t = Age - s.Born;
			var swing = Calm ? 0f : MathF.Sin( (t * 1.5f) + s.Seed );
			var at = s.At + (new Vector3( 45f * t, (30f * t) + (110f * swing), -(270f + (40f * (s.Seed % 3f))) * t ) * Scale);
			var flicker = Calm ? 1f : 0.93f + (0.07f * MathF.Sin( (t * 17f) + s.Seed ) * MathF.Sin( (t * 7.3f) + s.Seed ));
			s.Light.Level = Math.Clamp( t * 3f, 0f, 1f ) * FadeOut( 1.2f ) * flicker;
			s.Light.WorldPosition = at;
			s.Smoke.WorldPosition = at + (new Vector3( 350f, 0f, 420f ) * Scale); // behind the flame as the camera sees it
			// It unfolds: long and narrow first, then the canopy fills.
			var open = Math.Clamp( t / 0.7f, 0f, 1f );
			var full = 0.18f + (0.82f * (1f - MathF.Pow( 1f - open, 3f ))) + (Calm ? 0f : 0.1f * MathF.Sin( open * MathF.PI ));
			var size = Scale * Math.Clamp( (Seconds + 0.8f - Age) / 0.8f, 0.01f, 1f );
			s.Canopy.WorldPosition = at;
			s.Canopy.WorldRotation = Rotation.FromRoll( swing * 7f ) * Rotation.FromYaw( (s.Seed * 40f) + (Calm ? 0f : t * 9f) );
			s.Canopy.WorldScale = new Vector3( full, full, 1.15f - (0.15f * open) ) * size;
		}
	}
}
