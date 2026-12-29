using Schiffe.Core.Flags;

namespace Schiffe.Presentation;

/// <summary>
/// The flag a ship flies on its own staff (docs/tech/features/flags.md). It is fixed to the hull and moves with it; the shader lays the
/// cloth out downwind and waves it, so a ship costs one small draw and a few attributes a frame.
/// </summary>
public sealed class FlagCloth : Component
{
	private const int Columns = 28;
	private const int Rows = 10;
	private const float MinTurn = 45f;

	/// <summary>Where a class flies its flag, in ship space: foot of the staff, its height, how far its top leans aft, height of the cloth.</summary>
	private readonly record struct Spot( Vector3 Foot, float Staff, float Lean, float Cloth );

	private static readonly Dictionary<(string, FlagShape), Model> Models = new();
	private static Material _material;

	private string _classId;
	private ModelRenderer _renderer;
	private FlagDesign _design;
	private ConditionsDirector _conditions;
	private float _phase;
	private float _scale;
	private bool _burnt;

	/// <summary>The design on the cloth. Can change at any time.</summary>
	public FlagDesign Design
	{
		get => _design;
		set
		{
			_design = value;
			_renderer.Model = ModelOf( _classId, value.Shape );
			_renderer.Attributes.Set( "FlagArt", FlagArt.Cloth( value ) );
		}
	}

	/// <summary>Where the cloth is fastened, halfway up it, in the world.</summary>
	public Vector3 Middle => WorldPosition + (WorldRotation.Up * (SpotOf( _classId ).Staff - (SpotOf( _classId ).Cloth * 0.5f)) * WorldScale.x);

	/// <summary>
	/// How far the ship has sunk, 0 to 1. The cloth is singed from the first moment; staff and flag shrink away towards the end, so
	/// nothing is left on the settled wreck.
	/// </summary>
	public float Sinking
	{
		set
		{
			_burnt = true;
			LocalScale = MathX.Remap( value, 0.6f, 1f, 1f, 0.02f );
			GameObject.Enabled = value < 1f;
			Fly();
		}
	}

	/// <summary>Hoists a flag on a ship; <paramref name="models"/> is the object its meshes hang on.</summary>
	public static FlagCloth Create( GameObject models, string classId, FlagDesign design )
	{
		var go = new GameObject( true, "Flag" ) { Parent = models };
		var spot = SpotOf( classId );
		go.LocalPosition = spot.Foot;
		go.LocalRotation = Rotation.FromPitch( -MathF.Atan2( spot.Lean, spot.Staff ).RadianToDegree() );
		go.LocalScale = 1f;
		var flag = go.AddComponent<FlagCloth>();
		flag._classId = classId;
		flag._scale = models.LocalScale.x;
		flag._phase = MathF.Abs( (go.WorldPosition.x * 0.013f) + (go.WorldPosition.y * 0.029f) ) % 100f; // no two in step
		flag._renderer = go.AddComponent<ModelRenderer>();
		flag._renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		flag.Design = design;
		flag.Fly();
		return flag;
	}

	// To the ships' scale: a battle ensign of about 7 × 10 m on a battleship. Too small for the overview on purpose; players zoom in.
	private static Spot SpotOf( string classId ) => classId switch
	{
		"battleship" => new( new( -2700, 0, 190 ), 410, 52, 140 ),
		"battlecruiser" => new( new( -2700, 0, 180 ), 400, 52, 140 ),
		"carrier" => new( new( -745, -445, 400 ), 300, 26, 145 ),
		"cruiser" => new( new( -2015, 0, 165 ), 310, 40, 115 ),
		"frigate" => new( new( -2030, 0, 118 ), 270, 36, 105 ),
		"destroyer" => new( new( -1345, 0, 125 ), 200, 27, 90 ),
		_ => new( new( -380, 0, 79 ), 200, 17, 80 ),
	};

	protected override void OnUpdate()
	{
		if ( !_conditions.IsValid() )
		{
			_conditions = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		}

		_phase += Time.Delta * (2.2f + (0.42f * (_conditions?.WindSpeed ?? 6f))); // summed up, so a change of wind doesn't jump
		Fly();
	}

	private void Fly()
	{
		var wind = _conditions?.WindSpeed ?? 6f;
		var gust = 1f + (0.12f * MathF.Sin( _phase * 0.11f )) + (0.07f * MathF.Sin( _phase * 0.27f ));
		var heading = Readable( _conditions?.WindDirection ?? 30f ).DegreeToRadian() + (0.12f * MathF.Sin( _phase * 0.09f ));
		var height = SpotOf( _classId ).Cloth * _scale * LocalScale.x;
		_renderer.Attributes.Set( "FlagWind", new Vector4( MathF.Cos( heading ), MathF.Sin( heading ), 0f, Math.Clamp( wind * gust / 18f, 0.05f, 1f ) ) );
		_renderer.Attributes.Set( "FlagSize", new Vector4( height * 1.5f, height, _phase, _burnt ? 1f : 0f ) );
	}

	/// <summary>
	/// The heading a flag streams on. The tactical camera looks along the world's X axis, and a flag that streams along it is a thin line, so
	/// it keeps <see cref="MinTurn"/> degrees off that axis, on the wind's side.
	/// </summary>
	private static float Readable( float heading )
	{
		var a = MathX.DeltaDegrees( 0f, heading );
		return MathF.CopySign( Math.Clamp( MathF.Abs( a ), MinTurn, 180f - MinTurn ), a );
	}

	private static Model ModelOf( string classId, FlagShape shape )
	{
		if ( Models.TryGetValue( (classId, shape), out var model ) && model.IsValid() )
		{
			return model;
		}

		var spot = SpotOf( classId );
		var length = MathF.Sqrt( (spot.Staff * spot.Staff) + (spot.Lean * spot.Lean) );
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		void Quad( int a, int b, int c, int d, bool turn ) => indices.AddRange( turn ? new[] { a, c, b, a, d, c } : new[] { a, b, c, a, c, d } );
		Vertex Point( Vector3 at, Vector3 normal, Vector3 tangent, float u, float v ) => new( at, normal, tangent, new Vector4( u, v, 0, 0 ) ) { Color = Color32.White };

		// The staff: a tapering tube with a truck on top.
		const int sides = 8;
		var thick = spot.Cloth / 280f;
		foreach ( var (z0, z1, r0, r1) in new[] { (-30f, length, 7f * thick, 4f * thick), (length, length + (6f * thick), 4f * thick, 11f * thick), (length + (6f * thick), length + (14f * thick), 11f * thick, 1f * thick) } )
		{
			for ( var i = 0; i < sides; i++ )
			{
				var first = vertices.Count;
				foreach ( var (k, z, r) in new[] { (i, z0, r0), (i + 1, z0, r0), (i + 1, z1, r1), (i, z1, r1) } )
				{
					var a = k * MathF.PI * 2f / sides;
					var outward = new Vector3( MathF.Cos( a ), MathF.Sin( a ), 0 );
					vertices.Add( Point( (outward * r).WithZ( z ), outward, Vector3.Up, -1, 0 ) );
				}

				Quad( first, first + 1, first + 2, first + 3, false );
			}
		}

		// The cloth, once for each side.
		foreach ( var side in new[] { 1f, -1f } )
		{
			var first = vertices.Count;
			for ( var row = 0; row <= Rows; row++ )
			{
				for ( var column = 0; column <= Columns; column++ )
				{
					var (u, v) = ((float)column / Columns, (float)row / Rows);
					if ( shape == FlagShape.Swallowtail )
					{
						u *= FlagArt.SwallowNotch + ((1f - FlagArt.SwallowNotch) * MathF.Abs( (2f * v) - 1f ));
					}
					else if ( shape == FlagShape.Pennant )
					{
						v = MathX.Lerp( FlagArt.PennantTaper * u, 1f - (FlagArt.PennantTaper * u), v );
					}

					vertices.Add( Point( new Vector3( 0, 0, length - (8f * thick) - (v * spot.Cloth) ), new Vector3( 0, side, 0 ), Vector3.Forward, u, v ) );
				}
			}

			for ( var row = 0; row < Rows; row++ )
			{
				for ( var column = 0; column < Columns; column++ )
				{
					var a = first + (row * (Columns + 1)) + column;
					Quad( a, a + 1, a + Columns + 2, a + Columns + 1, side < 0 );
				}
			}
		}

		var reach = spot.Cloth * 1.6f;
		var mesh = new Mesh( _material ??= Material.Create( "flag_cloth", "shaders/flag_cloth.shader" ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( new Vector3( -reach, -reach, -reach ), new Vector3( reach, reach, length + 60f ) );
		return Models[(classId, shape)] = Model.Builder.AddMesh( mesh ).Create();
	}
}
