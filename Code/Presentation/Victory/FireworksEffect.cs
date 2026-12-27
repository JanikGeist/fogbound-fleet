namespace Schiffe.Presentation;

/// <summary>Fireworks: rockets go up from the winner's ships and open into gold and pale blue shells of stars that hang, fall and leave smoke.</summary>
public sealed class FireworksEffect : VictoryEffect
{
	private const int Rockets = 8;
	private const float Rise = 0.9f;

	private static readonly Color Gold = Glowing( "#ffd27a" );
	private static readonly Color Blue = Glowing( "#7fd8ff" );

	private readonly List<Rocket> _flying = new();

	private sealed class Rocket
	{
		public Vector3 From, To;
		public Color Color;
		public float Age;
		public GameObject Sparks;
		public SkyLight Head;
	}

	/// <inheritdoc/>
	public override float Seconds => 7f;

	/// <inheritdoc/>
	protected override void Begin()
	{
		for ( var i = 0; i < Rockets; i++ )
		{
			var n = i;
			At( i * (Seconds - 2.6f) / (Rockets - 1), () => Launch( n ) );
		}
	}

	private void Launch( int n )
	{
		var from = DeckPoint( n );
		// Left and right in turn, so two bursts in a row never cover each other.
		var side = (n % 2 == 0 ? -1f : 1f) * Sandbox.Game.Random.Float( 0.15f, 0.75f );
		var to = Sky( Sandbox.Game.Random.Float( -0.6f, 0.3f ), side, Sandbox.Game.Random.Float( 0.5f, 0.85f ) );
		var color = n % 2 == 0 ? Gold : Blue;
		_flying.Add( new Rocket
		{
			From = from,
			To = to,
			Color = color,
			Head = SkyLight.Create( Stage, GameObject, from, Gold, 900f * Scale ),
			Sparks = Vfx.Spawn( GameObject, "Rocket sparks", from, new Vfx.Spec
			{
				LifeMin = 0.35f,
				LifeMax = 0.8f,
				Size = 300f * Scale,
				SizeCurve = new[] { (0f, 1f), (1f, 1.6f) },
				AlphaCurve = new[] { (0f, 1f), (0.3f, 0.7f), (1f, 0f) },
				Colors = new[] { Gold * 9f, Gold * 5f, Vfx.Smoke( 0.8f ) },
				Speed = 160f * Scale,
				Push = new Vector3( 0, 0, -500f ) * Scale,
				Rate = 260f,
				Loop = true,
				Radius = 30f * Scale,
				Max = 220,
			} ),
		} );
		Cue( "firework_launch", from, 0.7f );
	}

	/// <inheritdoc/>
	protected override void Tick()
	{
		for ( var i = _flying.Count - 1; i >= 0; i-- )
		{
			var r = _flying[i];
			r.Age += Time.Delta;
			var t = Math.Clamp( r.Age / Rise, 0f, 1f );
			var up = 1f - ((1f - t) * (1f - t)); // slows as it climbs
			var at = Vector3.Lerp( r.From, r.To, t ).WithZ( MathX.Lerp( r.From.z, r.To.z, up ) );
			r.Head.WorldPosition = at;
			r.Sparks.WorldPosition = at;
			if ( t >= 1f )
			{
				r.Head.GameObject.Destroy();
				LetFade( r.Sparks, 1f );
				_flying.RemoveAt( i );
				Burst( at, r.Color );
			}
		}
	}

	private void Burst( Vector3 at, Color color )
	{
		var k = Scale * Sandbox.Game.Random.Float( 0.85f, 1.15f );
		Vfx.Spawn( GameObject, "Firework stars", at, new Vfx.Spec
		{
			LifeMin = 1.4f,
			LifeMax = 2.6f,
			Size = 290f * k,
			SizeCurve = new[] { (0f, 1.2f), (0.5f, 0.9f), (1f, 0.35f) },
			AlphaCurve = new[] { (0f, 1f), (0.6f, 1f), (1f, 0f) },
			Colors = new[] { Color.Lerp( color, Color.White, 0.5f ) * 12f, color * 8f, color * 5f, color * 2.5f },
			Speed = 9500f * k,
			Push = new Vector3( 0, 0, -7000f ) * k, // the drag stops the burst within half a second, then they rain down at Push / Drag
			Drag = 3.5f,
			Burst = 280,
			Radius = 60f * k,
			Max = 280,
			Stretch = true,
			StretchSeconds = 0.3f / (290f * k), // its length is in widths of the sprite
			StretchMin = 1f,
		} );
		Vfx.Spawn( GameObject, "Firework flash", at, new Vfx.Spec
		{
			LifeMin = 0.25f,
			LifeMax = 0.35f,
			Size = 2600f * k,
			SizeCurve = new[] { (0f, 0.5f), (0.3f, 1f), (1f, 1.2f) },
			AlphaCurve = new[] { (0f, 0.2f), (0.2f, 0.7f), (1f, 0f) },
			Colors = new[] { Color.Lerp( color, Color.White, 0.4f ) * 3f },
			Additive = true,
			Burst = 2,
			Radius = 10f,
			Max = 4,
		} );
		// By day the smoke of the burst is half of the picture.
		Vfx.Spawn( GameObject, "Firework smoke", at, new Vfx.Spec
		{
			LifeMin = 1.8f,
			LifeMax = 3f,
			Size = 1300f * k,
			SizeCurve = new[] { (0f, 0.5f), (1f, 2f) },
			AlphaCurve = new[] { (0f, 0f), (0.15f, 0.12f + (0.12f * Daylight)), (1f, 0f) },
			Colors = new[] { LitSmoke( color, 0.3f ), LitSmoke( color, 0.1f ) },
			Speed = 3800f * k,
			Push = new Vector3( 140f, 60f, -40f ) * k,
			Drag = 6.6f,
			Burst = 10,
			Radius = 300f * k,
			Max = 16,
		} );
		BurstLight.Spawn( Stage, GameObject, at, color, 7000f * k, 1.7f, 1.5f );
		Cue( "firework_burst", at );
	}
}
