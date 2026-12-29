namespace Schiffe.Presentation;

/// <summary>
/// Dressed overall: strings of signal flags break out on every ship still afloat, from the bow over the mastheads to the stern, and are struck
/// at the end. A ship costs one draw; <c>signal_flags.shader</c> lays the cloths out in the wind. With fewer than three ships, strings between
/// spar buoys join in.
/// </summary>
public sealed class BuntingEffect : VictoryEffect
{
	private const float Hoisted = 1.7f;
	private const float Struck = 5.1f;
	private const int Columns = 5;
	private const int Least = 3; // strings on a battlefield
	private const float Large = 2.3f; // flags on a battlefield, which is seen from far above

	/// <summary>How a class is dressed: the points its line runs over in ship space, bow to stern, and the height of a flag along the line.</summary>
	private readonly record struct Rig( Vector3[] Line, float Flag );

	private sealed class Dressed
	{
		public ShipView Ship;
		public ModelRenderer Flags;
		public float Flag;
		public int Count;
	}

	private static readonly Dictionary<(string, float), (Model Model, int Count)> Models = new();
	private static Material _material;

	private readonly List<Dressed> _strings = new();
	private readonly List<Vector3> _moored = new();
	private float _phase;

	/// <inheritdoc/>
	public override float Seconds => 6f;

	/// <inheritdoc/>
	protected override float Tail => 0.3f;

	// Jackstaff, mastheads, stern. The after end stays below the cloth of the ship's own flag (FlagCloth.SpotOf).
	private static Rig RigOf( string classId ) => classId switch
	{
		"battleship" => new( new Vector3[] { new( 2720, 0, 450 ), new( 110, 0, 1100 ), new( -722, 0, 835 ), new( -2640, 0, 425 ) }, 215 ),
		"battlecruiser" => new( new Vector3[] { new( 2710, 0, 462 ), new( 360, 0, 1132 ), new( -984, 0, 797 ), new( -2640, 0, 415 ) }, 210 ),
		"carrier" => new( new Vector3[] { new( 3520, -40, 420 ), new( 175, -492, 1150 ), new( -590, -440, 690 ), new( -3400, -330, 440 ) }, 225 ),
		"cruiser" => new( new Vector3[] { new( 2020, 0, 375 ), new( 168, 0, 835 ), new( -998, 0, 650 ), new( -1960, 0, 320 ) }, 185 ),
		"frigate" => new( new Vector3[] { new( 2030, 0, 366 ), new( 250, 0, 1112 ), new( -1975, 0, 268 ) }, 180 ),
		"destroyer" => new( new Vector3[] { new( 1335, 0, 290 ), new( 156, 0, 820 ), new( -1310, 0, 250 ) }, 160 ),
		"submarine" => new( new Vector3[] { new( 1980, 0, 125 ), new( 136, 5, 565 ), new( -190, 40, 385 ), new( -1840, 0, 90 ) }, 140 ),
		_ => new( new Vector3[] { new( 2600, 0, 620 ), new( 0, 0, 1150 ), new( -2600, 0, 620 ) }, 240 ), // the buoys
	};

	/// <inheritdoc/>
	protected override void Begin()
	{
		foreach ( var ship in Stage.Ships )
		{
			if ( ship.IsValid() )
			{
				Dress( ship, ShipModels.ClassOf( ship.Placement.ClassId.Value, ship.Placement.Length ), global::Transform.Zero );
			}
		}

		// A ship or two are lost in a whole zone, and a winner may have none to show: strings between spar buoys fill the water.
		if ( Stage.Radius > 5000f )
		{
			for ( var i = _strings.Count; i < Least; i++ )
			{
				if ( Moor() is { } at )
				{
					_moored.Add( at.Position );
					Dress( null, "buoys", at );
				}
			}
		}

		Tick();
		Cue( "bunting", Stage.Centre );
	}

	// Three spars in open water, the string across the tactical camera's view; null if there is no room.
	private Transform? Moor()
	{
		var random = Sandbox.Game.Random;
		for ( var i = 0; i < 150; i++ )
		{
			var at = Stage.Centre + (new Vector3( random.Float( -0.75f, 0.75f ), random.Float( -0.6f, 0.6f ), 0f ) * Stage.Radius);
			var turn = Rotation.FromYaw( random.Float( 72f, 108f ) );
			if ( _moored.All( m => MathF.Abs( m.x - at.x ) > 2200f ) && RigOf( "buoys" ).Line.All( p => IsOpenWater( at + (turn * p.WithZ( 0f )), 300f ) ) )
			{
				return new Transform( at, turn );
			}
		}

		return null;
	}

	private void Dress( ShipView ship, string classId, Transform at )
	{
		var size = Stage.Radius > 5000f && ship is not null ? Large : 1f;
		var (model, count) = ModelOf( classId, size );
		var go = new GameObject( true, "Bunting" ) { Parent = GameObject };
		go.WorldTransform = at;
		var r = go.AddComponent<ModelRenderer>();
		r.Model = model;
		r.RenderType = ModelRenderer.ShadowRenderType.Off;
		_strings.Add( new Dressed { Ship = ship, Flags = r, Flag = RigOf( classId ).Flag * size, Count = count } );
	}

	/// <inheritdoc/>
	protected override void Tick()
	{
		var (way, strength) = Wind;
		_phase += Time.Delta * (3f + (6f * strength));
		foreach ( var s in _strings )
		{
			var scale = 1f;
			if ( s.Ship is not null )
			{
				if ( !s.Ship.IsValid() )
				{
					s.Flags.GameObject.Enabled = false;
					continue;
				}

				var at = s.Ship.PointToWorld( Vector3.Zero );
				scale = (s.Ship.PointToWorld( Vector3.Forward * 100f ) - at).Length / 100f;
				s.Flags.WorldTransform = new Transform( at, s.Ship.WorldRotation, scale );
			}

			// One flag after the other from the bow, and struck the same way.
			var hoist = Math.Clamp( Age / Hoisted, 0f, 1f ) * (s.Count + 2f);
			var strike = Math.Clamp( (Age - Struck) / (Seconds - Struck), 0f, 1f ) * (s.Count + 1f);
			s.Flags.Attributes.Set( "FlagWind", new Vector4( way.x, way.y, 0.35f + (0.55f * Daylight), strength ) );
			s.Flags.Attributes.Set( "FlagRun", new Vector4( s.Flag * 1.25f * scale, _phase, hoist, strike ) );
			s.Flags.GameObject.Enabled = Age < Seconds;
		}
	}

	private static (Model Model, int Count) ModelOf( string classId, float size )
	{
		if ( Models.TryGetValue( (classId, size), out var known ) && known.Model.IsValid() )
		{
			return known;
		}

		var rig = RigOf( classId );
		var flag = rig.Flag * size;
		var line = new List<Vector3>();
		for ( var i = 0; i + 1 < rig.Line.Length; i++ )
		{
			var (a, b) = (rig.Line[i], rig.Line[i + 1]);
			var sag = (b - a).Length * 0.035f;
			const int parts = 12;
			for ( var k = i == 0 ? 0 : 1; k <= parts; k++ )
			{
				var t = k / (float)parts;
				line.Add( Vector3.Lerp( a, b, t ) - (Vector3.Up * (sag * 4f * t * (1f - t))) );
			}
		}

		var vertices = new List<Vertex>();
		var indices = new List<int>();
		void Tube( Vector3 a, Vector3 b, float radius )
		{
			var run = (b - a).Normal;
			var side = Vector3.Cross( run, MathF.Abs( run.z ) > 0.9f ? Vector3.Forward : Vector3.Up ).Normal;
			var up = Vector3.Cross( side, run );
			var first = vertices.Count;
			for ( var k = 0; k < 4; k++ )
			{
				var angle = k * MathF.PI * 0.5f;
				var outward = (side * MathF.Cos( angle )) + (up * MathF.Sin( angle ));
				vertices.Add( new Vertex( a + (outward * radius), outward, run, new Vector4( -1f, 0f, 0f, 0f ) ) { Color = Color32.White } );
				vertices.Add( new Vertex( b + (outward * radius), outward, run, new Vector4( -1f, 0f, 0f, 0f ) ) { Color = Color32.White } );
				var (p, q) = (first + (k * 2), first + ((k + 1) % 4 * 2));
				indices.AddRange( new[] { p, q, q + 1, p, q + 1, p + 1, p, q + 1, q, p, p + 1, q + 1 } ); // both ways: thin, and never seen inside
			}
		}

		var length = 0f;
		for ( var i = 0; i + 1 < line.Count; i++ )
		{
			Tube( line[i], line[i + 1], 6f );
			length += (line[i + 1] - line[i]).Length;
		}

		if ( classId == "buoys" )
		{
			foreach ( var top in rig.Line )
			{
				Tube( top.WithZ( -120f ), top + (Vector3.Up * 40f), 22f );
				Tube( top.WithZ( -60f ), top.WithZ( 70f ), 130f );
			}
		}

		(Vector3 At, Vector3 Run) On( float distance )
		{
			for ( var i = 0; i + 1 < line.Count; i++ )
			{
				var part = line[i + 1] - line[i];
				if ( distance <= part.Length || i + 2 == line.Count )
				{
					return (line[i] + (part.Normal * distance), part.Normal);
				}

				distance -= part.Length;
			}

			return (line[0], Vector3.Forward);
		}

		var pitch = flag * 1.2f;
		var count = (int)((length - (rig.Flag * 0.8f)) / pitch);
		var start = (length - (count * pitch) + (pitch - flag)) * 0.5f;
		for ( var n = 0; n < count; n++ )
		{
			foreach ( var back in new[] { 0f, 2f } )
			{
				var first = vertices.Count;
				for ( var row = 0; row <= 1; row++ )
				{
					var (at, run) = On( start + (n * pitch) + (row * flag) );
					for ( var column = 0; column <= Columns; column++ )
					{
						vertices.Add( new Vertex( at, run, Vector3.Up, new Vector4( back + (column / (float)Columns), n + (row * 0.996f), 0f, 0f ) ) { Color = Color32.White } );
					}
				}

				for ( var column = 0; column < Columns; column++ )
				{
					var (p, q) = (first + column, first + column + Columns + 1);
					indices.AddRange( back > 0f ? new[] { p, q + 1, p + 1, p, q, q + 1 } : new[] { p, p + 1, q + 1, p, q + 1, q } );
				}
			}
		}

		var mesh = new Mesh( _material ??= Material.Create( "signal_flags", "shaders/signal_flags.shader" ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = BBox.FromPoints( line ).Grow( flag * 2f );
		return Models[(classId, size)] = (Model.Builder.AddMesh( mesh ).Create(), count);
	}
}
