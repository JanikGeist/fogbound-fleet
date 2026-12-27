namespace Schiffe.Presentation;

/// <summary>
/// Every gull in harbour: a flock streams in over the water from one side, circles over the winner's ships and leaves. Wing beats are a few
/// poses that all birds share, so the engine draws the flock in a handful of batches. A bird is shaped like those of <see cref="IslandGulls"/>.
/// </summary>
public sealed class GullsEffect : VictoryEffect
{
	private const int Count = 60;
	private const float Leaves = 4.1f;
	private const int PoseCount = 7;
	private const float Joins = 2.5f; // seconds from coming into view to the circle
	private const float Stroke = 0.8f; // radians a wing goes up and down

	private static readonly Color White = Color.Parse( "#f7f9fa" ) ?? Color.White;
	private static readonly Color Grey = Color.Parse( "#c9d6dc" ) ?? Color.White;
	private static readonly Color Tip = new( 0.3f, 0.32f, 0.35f );

	// Nose, tail, left, right, back, belly; then of each wing: root front and rear, elbow front and rear, tip.
	private static readonly int[] Faces =
	{
		0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5,
		6, 7, 9, 6, 9, 8, 8, 9, 10, 9, 7, 6, 8, 9, 6, 10, 9, 8,
		11, 12, 14, 11, 14, 13, 13, 14, 15, 14, 12, 11, 13, 14, 11, 15, 14, 13,
	};

	private static Material _material;
	private static readonly Model[] Poses = new Model[PoseCount];

	private struct Gull
	{
		public Vector3 From, Centre;
		public float Starts, Radius, Angle, Turn, Height, Flap, Size;
		public ModelRenderer Bird;
	}

	private readonly Gull[] _gulls = new Gull[Count];
	private Vector3 _away;

	/// <inheritdoc/>
	public override float Seconds => 6f;

	/// <inheritdoc/>
	protected override float Tail => 1.6f;

	private float Reach => MathF.Max( Stage.Radius, 3400f );

	/// <inheritdoc/>
	protected override void Begin()
	{
		// Out to the side of the picture: seen from the tactical camera they cross the water instead of shrinking.
		_away = new Vector3( 0.35f, Sandbox.Game.Random.Int( 0, 1 ) == 0 ? -1f : 1f, 0f ).Normal;
		var turn = Sandbox.Game.Random.Int( 0, 1 ) == 0 ? -1f : 1f;
		for ( var i = 0; i < Count; i++ )
		{
			_gulls[i] = Hatch( i, turn );
			var bird = new GameObject( true, "Gull" ) { Parent = GameObject }.AddComponent<ModelRenderer>();
			bird.RenderType = ModelRenderer.ShadowRenderType.Off;
			bird.Tint = (i % 4 == 0 ? Grey : White) * (1.35f + (0.6f * Daylight)); // white against a sunlit sea, not grey
			_gulls[i].Bird = bird;
		}

		Tick();
		Cue( "gulls", Stage.Centre );
	}

	private Gull Hatch( int i, float turn )
	{
		// They come in where the picture ends and cross it: a stream, longer than wide, on the wing from the first moment.
		var random = Sandbox.Game.Random;
		var across = new Vector3( -_away.y, _away.x, 0f );
		var from = Stage.Centre - (_away * (Reach * random.Float( 0.95f, 1.35f ))) + (across * (Reach * random.Float( -0.3f, 0.3f )));
		var radius = Reach * random.Float( 0.14f, 0.42f );
		var spin = turn * random.Float( 0.26f, 0.36f ) * Reach / radius;
		return new Gull
		{
			From = from.WithZ( Reach * random.Float( 0.08f, 0.26f ) ),
			Centre = Stage.Centre + (new Vector3( random.Float( -0.16f, 0.16f ), random.Float( -0.16f, 0.16f ), 0f ) * Reach),
			Starts = i * 1.1f / Count,
			Radius = radius,
			// Where the circle runs along with the stream when the bird has nearly joined it.
			Angle = MathF.Atan2( _away.y, _away.x ) - (turn * MathF.PI * 0.5f) - (spin * (Calm ? 0.55f : 1f) * Joins * 0.7f),
			Turn = spin,
			Height = Reach * random.Float( 0.16f, 0.42f ),
			Flap = random.Float( 0f, 10f ),
			Size = random.Float( 0.85f, 1.15f ) * MathX.Remap( ShipScale, 0.6f, 1f, 1.6f, 4.4f ),
		};
	}

	private static float Ease( float t )
	{
		t = Math.Clamp( t, 0f, 1f );
		return t * t * (3f - (2f * t));
	}

	private Vector3 PathOf( in Gull g, float age )
	{
		var t = MathF.Max( 0f, age - g.Starts );
		var pace = Calm ? 0.55f : 1f;
		var left = 1f - Math.Clamp( t / Joins, 0f, 1f );
		var join = 1f - (left * left); // at full speed from the start, slowing into the circle
		var angle = g.Angle + (g.Turn * pace * t);
		var on = g.Centre + (new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0f ) * g.Radius);
		var gone = MathF.Max( 0f, age - Leaves - (g.Starts * 0.4f) );
		var at = Vector3.Lerp( g.From, on, join ) + (_away * (Reach * 0.34f * gone * gone));
		return at.WithZ( MathX.Lerp( g.From.z, g.Height, Ease( t / Joins ) ) + (Reach * 0.05f * gone * gone) );
	}

	/// <inheritdoc/>
	protected override void Tick()
	{
		for ( var i = 0; i < Count; i++ )
		{
			ref var g = ref _gulls[i];
			var t = Age - g.Starts;
			g.Bird.Enabled = t > 0f;
			if ( t <= 0f )
			{
				continue;
			}

			var at = PathOf( g, Age );
			var ahead = PathOf( g, Age + 0.05f ) - at;
			var further = PathOf( g, Age + 0.25f ) - at;
			var forward = ahead.LengthSquared < 1f ? _away : ahead.Normal;
			var turn = Math.Clamp( ((forward.x * further.y) - (forward.y * further.x)) / MathF.Max( further.Length, 1f ) * 170f, -40f, 40f );
			// Strong strokes on the way in, then beats and glides.
			var beat = Calm ? 0.16f : MathF.Sin( ((Age + g.Flap) * 15f) + g.Flap ) * MathX.Lerp( 0.8f, 0.34f + (0.2f * MathF.Sin( (Age * 1.3f) + g.Flap )), Ease( t / 2f ) );
			g.Bird.Model = PoseOf( (int)MathF.Round( MathX.Remap( beat, -Stroke, Stroke, 0f, PoseCount - 1 ) ) );
			g.Bird.WorldPosition = at;
			g.Bird.WorldRotation = Rotation.LookAt( forward, Vector3.Up ) * Rotation.FromRoll( -turn ); // leans into the turn
			g.Bird.WorldScale = g.Size * Math.Clamp( t / 0.4f, 0.01f, 1f ) * Math.Clamp( (Seconds + Tail - Age) / 0.7f, 0.01f, 1f );
		}
	}

	private static Model PoseOf( int pose )
	{
		if ( Poses[pose].IsValid() )
		{
			return Poses[pose];
		}

		var beat = MathX.Lerp( -Stroke, Stroke, pose / (float)(PoseCount - 1) );
		var points = new List<Vertex>();
		void P( Vector3 p, Vector3 normal, Color c ) => points.Add( new Vertex( p, normal, Vector3.Forward, Vector4.Zero ) { Color = c.ToColor32() } );
		P( new Vector3( 36, 0, 0 ), Vector3.Forward, White );
		P( new Vector3( -36, 0, 0 ), Vector3.Backward, White );
		P( new Vector3( 0, 10, 0 ), Vector3.Left, White );
		P( new Vector3( 0, -10, 0 ), Vector3.Right, White );
		P( new Vector3( 0, 0, 9 ), Vector3.Up, White );
		P( new Vector3( 0, 0, -9 ), Vector3.Down, White );
		foreach ( var side in new[] { 1f, -1f } )
		{
			var arm = new Vector3( 0f, side * MathF.Cos( beat ), MathF.Sin( beat ) ) * 44f;
			var hand = arm + (new Vector3( 0f, side * MathF.Cos( beat * 0.3f ), MathF.Sin( beat * 0.3f ) ) * 42f);
			P( new Vector3( 15, 0, 0 ), Vector3.Up, White );
			P( new Vector3( -14, 0, 0 ), Vector3.Up, White );
			P( arm + new Vector3( 17, 0, 0 ), Vector3.Up, White );
			P( arm + new Vector3( -8, 0, 0 ), Vector3.Up, White );
			P( hand + new Vector3( -20, 0, 0 ), Vector3.Up, Tip );
		}

		var mesh = new Mesh( _material ??= Material.Create( "victory_gulls", "shaders/island_terrain.shader" ) );
		mesh.CreateVertexBuffer( points.Count, points );
		mesh.CreateIndexBuffer( Faces.Length, Faces );
		mesh.Bounds = BBox.FromPoints( points.Select( p => p.Position ) );
		return Poses[pose] = Model.Builder.AddMesh( mesh ).Create();
	}
}
