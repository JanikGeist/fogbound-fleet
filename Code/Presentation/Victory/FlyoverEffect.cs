namespace Schiffe.Presentation;

/// <summary>
/// The flyover: five carrier planes in a vee cross low over the winner's water and trail smoke in two colours. They are the planes of the air
/// strike (<see cref="OrderFlyer"/>), propellers and all. Over the middle after <see cref="Over"/> seconds, like its sound.
/// </summary>
public sealed class FlyoverEffect : VictoryEffect
{
	private const int Planes = 5;
	private const float Over = 2.5f;

	private static readonly Color Red = Glowing( "#e2604f" );
	private static readonly Color Cream = Glowing( "#f2ede0" );

	private readonly List<Wing> _wings = new();

	private sealed class Wing
	{
		public OrderFlyer Plane;
		public GameObject Smoke;
		public Vector3 Last;
		public float Left;
	}

	/// <inheritdoc/>
	public override float Seconds => 6f;

	/// <inheritdoc/>
	protected override float Tail => 2.2f;

	/// <inheritdoc/>
	protected override void Begin()
	{
		var reach = MathF.Max( Stage.Radius, 5000f );
		var way = new Vector3( 0.24f, -1f, 0f ).Normal; // left to right for the tactical camera, a little away from it
		var side = new Vector3( way.y, -way.x, 0f );
		var k = ShipScale;
		var height = 1500f; // clear of the highest mast (1,140)
		for ( var i = 0; i < Planes; i++ )
		{
			var place = i - (Planes / 2);
			var slot = (side * place * 1250f * k) - (way * MathF.Abs( place ) * 1000f * k) + (Vector3.Up * MathF.Abs( place ) * 90f * k);
			var bob = i * 1.7f;
			Vector3 Path( float t )
			{
				var sway = Calm ? 0f : 45f * k;
				return Stage.Centre + slot + (way * (reach * 0.62f * (t - Over))) + (Vector3.Up * (height + (sway * MathF.Sin( (t * 1.9f) + bob ))))
					+ (side * (sway * MathF.Sin( (t * 1.4f) + bob )));
			}

			var plane = OrderFlyer.Plane( GameObject, Path, Seconds, false );
			plane.WorldScale = OrderFlyer.PlaneScale * MathX.Lerp( 1f, 2.5f, (k - 0.6f) / 0.4f );
			foreach ( var vapour in plane.Components.GetAll<TrailRenderer>( FindMode.EverythingInSelfAndDescendants ).ToArray() )
			{
				vapour.Enabled = false; // the coloured smoke takes its place
			}

			var color = place % 2 == 0 ? Red : Cream;
			_wings.Add( new Wing
			{
				Plane = plane,
				Last = Path( 0f ),
				Smoke = Vfx.Spawn( GameObject, "Flyover smoke", Path( 0f ), new Vfx.Spec
				{
					LifeMin = 2.3f,
					LifeMax = 3f,
					Size = 250f * k,
					SizeCurve = new[] { (0f, 0.6f), (0.2f, 1.3f), (1f, 2.7f) },
					AlphaCurve = new[] { (0f, 0f), (0.03f, 0.75f), (0.5f, 0.45f), (1f, 0f) },
					Colors = new[] { Dye( color ), Color.Lerp( Dye( color ), LitSmoke( color, 0.5f ), 0.25f ) },
					Push = (Wind.Way * 60f * Wind.Strength) - (Vector3.Up * 20f),
					Loop = true,
					Max = 260,
				} ),
			} );
		}

		Cue( "flyover", Stage.Centre );
	}

	// Dyed smoke keeps its colour in the sun: as bright as LitSmoke it would turn pink.
	private Color Dye( Color color ) => color * (0.85f + (0.85f * Daylight));

	/// <inheritdoc/>
	protected override void Tick()
	{
		var step = 66f * ShipScale / Math.Clamp( Vfx.ParticleScale, 0.6f, 1f );
		foreach ( var w in _wings )
		{
			if ( !w.Plane.IsValid() )
			{
				LetFade( w.Smoke, 3f );
				continue;
			}

			// Even spacing whatever the frame rate.
			var tail = w.Plane.WorldPosition - (w.Plane.WorldRotation.Forward * 190f * w.Plane.WorldScale.x);
			var gone = tail - w.Last;
			var length = gone.Length;
			for ( w.Left += length; w.Left >= step; w.Left -= step )
			{
				Vfx.Throw( w.Smoke, tail - (gone / MathF.Max( length, 1f ) * MathF.Min( w.Left, length )) + (Vector3.Random * 45f * ShipScale), Vector3.Random * 30f );
			}

			w.Last = tail;
		}
	}
}
