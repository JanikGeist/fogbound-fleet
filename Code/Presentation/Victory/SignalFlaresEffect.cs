namespace Schiffe.Presentation;

/// <summary>Signal flares: red and green, shot from the winner's ships in turn to both sides; they arc up on a smoke trail and burn as they sink.</summary>
public sealed class SignalFlaresEffect : VictoryEffect
{
	private const int Flares = 6;
	private const float Climb = 1f;
	private const float Burns = 3.4f;

	private static readonly Color Red = Glowing( "#ff5a48" );
	private static readonly Color Green = Glowing( "#6ee08a" );

	private readonly List<Flare> _flares = new();

	private sealed class Flare
	{
		public Vector3 From;
		public Vector3 Way;
		public float Born;
		public SkyLight Light;
		public GameObject Smoke;
	}

	/// <inheritdoc/>
	public override float Seconds => 5f;

	/// <inheritdoc/>
	protected override void Begin()
	{
		for ( var i = 0; i < Flares; i++ )
		{
			var n = i;
			At( i * Seconds * 0.55f / Flares, () => Fire( n ) );
		}
	}

	private void Fire( int n )
	{
		var from = DeckPoint( n );
		var color = n % 2 == 0 ? Red : Green;
		var side = n % 2 == 0 ? 1f : -1f;
		var k = Scale;
		// Never far out of the winner's water, whichever ship fires.
		var y = Math.Clamp( from.y + (side * Sandbox.Game.Random.Float( 1800f, 6000f ) * k), Stage.Centre.y - (0.9f * Stage.Radius), Stage.Centre.y + (0.9f * Stage.Radius) );
		var way = new Vector3( Sandbox.Game.Random.Float( -2500f, 2500f ) * k, y - from.y, Sandbox.Game.Random.Float( 4200f, 7400f ) * k );
		_flares.Add( new Flare
		{
			From = from,
			Way = way,
			Born = Age,
			Light = SkyLight.Create( Stage, GameObject, from, color, 2300f * k, 3600f * k ),
			Smoke = Vfx.Spawn( GameObject, "Flare smoke", from, new Vfx.Spec
			{
				LifeMin = 1.6f,
				LifeMax = 2.6f,
				Size = 420f * k,
				SizeCurve = new[] { (0f, 0.6f), (1f, 3f) },
				AlphaCurve = new[] { (0f, 0f), (0.06f, 0.45f + (0.25f * Daylight)), (1f, 0f) },
				Colors = new[] { LitSmoke( color, 0.45f ), LitSmoke( color, 0.15f ) },
				Speed = 50f * k,
				Push = new Vector3( 120f, 60f, 60f ) * k,
				Damping = 0.6f,
				Rate = 80f,
				Loop = true,
				Radius = 30f * k,
				Max = 160,
			} ),
		} );
		Cue( "flare", from );
	}

	/// <inheritdoc/>
	protected override void Tick()
	{
		for ( var i = _flares.Count - 1; i >= 0; i-- )
		{
			var f = _flares[i];
			var t = Age - f.Born;
			var up = MathF.Min( t / Climb, 1f );
			var sink = MathF.Max( 0f, t - Climb );
			var side = f.Way.WithZ( 0f ) * MathF.Min( t / Climb * 0.8f, 0.8f + (0.12f * sink) );
			var z = (f.Way.z * (1f - ((1f - up) * (1f - up)))) - (260f * Scale * sink * sink / (1f + (0.35f * sink)));
			var at = f.From + side + (Vector3.Up * z);
			f.Light.WorldPosition = at;
			f.Smoke.WorldPosition = at;
			f.Light.Level = Math.Clamp( t * 4f, 0f, 1f ) * Math.Clamp( Burns - t, 0f, 1f ) * FadeOut( 0.6f );
			if ( t >= Burns || Age >= Seconds )
			{
				f.Light.GameObject.Destroy();
				LetFade( f.Smoke, 2.6f );
				_flares.RemoveAt( i );
			}
		}
	}
}
