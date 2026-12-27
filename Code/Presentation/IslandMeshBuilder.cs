namespace Schiffe.Presentation;

/// <summary>
/// Collects triangles per colour and turns each colour into a runtime <see cref="Model"/> on the stock lit material (procedural
/// geometry in code, like the ships; ADR-0012 style). One renderer per colour keeps an island zone to a dozen draw calls. Triangles are
/// emitted with both windings so the engine's culling convention never matters, and with the normals the caller gives (smooth for the
/// terrain, rounded for blobs and towers). Presentation only.
/// </summary>
internal sealed class IslandMeshBuilder
{
	private static Material _material;

	private static Material _terrainMaterial;

	private readonly Dictionary<Color, List<Vertex>> _groups = new();
	private readonly List<Vertex> _terrain = new();
	private readonly List<(int Start, Vector3 At)> _props = new();

	private static Material DefaultMaterial => _material ??= Material.Load( "materials/default.vmat" );

	// The ground: vertex colours blended across the triangles, matte, with a fine mottle (Assets/shaders/island_terrain.shader).
	private static Material TerrainMaterial => _terrainMaterial ??= Material.Create( "island_terrain", "shaders/island_terrain.shader" );

	/// <summary>Triangles collected so far (terrain and props).</summary>
	public int TriangleCount => (_groups.Values.Sum( v => v.Count ) / 6) + (_terrain.Count / 6);

	/// <summary>
	/// One ground triangle with per-corner normals and colours (alpha = ambient occlusion). Ground triangles share one renderer;
	/// like the rest they are emitted with both windings.
	/// </summary>
	public void TerrainTri( Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Color ca, Color cb, Color cc )
	{
		_terrain.Add( V( a, na, ca ) );
		_terrain.Add( V( b, nb, cb ) );
		_terrain.Add( V( c, nc, cc ) );
		_terrain.Add( V( a, na, ca ) );
		_terrain.Add( V( c, nc, cc ) );
		_terrain.Add( V( b, nb, cb ) );
	}

	/// <summary>Number of colours (= renderers <see cref="Build"/> creates).</summary>
	public int GroupCount => _groups.Count;

	/// <summary>
	/// When set, every primitive goes into the ground's vertex-coloured mesh (one renderer, the ground's matte mottled shader) instead
	/// of a tinted renderer per colour: the islands' props. Off for the lighthouse, whose paint keeps the stock material.
	/// </summary>
	public bool Paint { get; set; }

	/// <summary>The props of the ground mesh, which can be hidden one by one. Null before <see cref="Build"/> and without any.</summary>
	public IslandProps Props { get; private set; }

	/// <summary>Starts a prop at <paramref name="at"/>: all <see cref="Paint"/> triangles until the next one belong to it.</summary>
	public void Prop( Vector3 at )
	{
		if ( Paint )
		{
			_props.Add( (_terrain.Count, at) );
		}
	}

	/// <summary>One triangle with per-corner normals.</summary>
	public void Tri( Color color, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc )
	{
		if ( Vector3.Cross( b - a, c - a ).LengthSquared < 0.01f )
		{
			return;
		}

		if ( Paint )
		{
			var solid = color.WithAlpha( 1f );
			TerrainTri( a, b, c, na, nb, nc, solid, solid, solid );
			return;
		}

		if ( !_groups.TryGetValue( color, out var list ) )
		{
			_groups[color] = list = new List<Vertex>();
		}

		list.Add( V( a, na ) );
		list.Add( V( b, nb ) );
		list.Add( V( c, nc ) );
		list.Add( V( a, na ) );
		list.Add( V( c, nc ) );
		list.Add( V( b, nb ) );
	}

	/// <summary>A flat triangle whose normal faces away from <paramref name="inside"/>.</summary>
	public void Flat( Color color, Vector3 a, Vector3 b, Vector3 c, Vector3 inside )
	{
		var n = Vector3.Cross( b - a, c - a );
		if ( n.LengthSquared < 1e-6f )
		{
			return;
		}

		n = n.Normal;
		if ( Vector3.Dot( n, ((a + b + c) / 3f) - inside ) < 0 )
		{
			n = -n;
		}

		Tri( color, a, b, c, n, n, n );
	}

	/// <summary>A quad as two flat triangles.</summary>
	public void Quad( Color color, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside )
	{
		Flat( color, a, b, c, inside );
		Flat( color, a, c, d, inside );
	}

	/// <summary>A tapered cylinder standing on <paramref name="bottom"/> with smooth sides and closed ends.</summary>
	public void Cylinder( Color color, Vector3 bottom, float radius, float height, float topRadius, int segments, bool closeTop = true )
	{
		var top = bottom + (Vector3.Up * height);
		var slope = (radius - topRadius) / MathF.Max( 0.001f, height );
		for ( var i = 0; i < segments; i++ )
		{
			float a0 = MathF.Tau * i / segments, a1 = MathF.Tau * (i + 1) / segments;
			var d0 = new Vector3( MathF.Cos( a0 ), MathF.Sin( a0 ), 0 );
			var d1 = new Vector3( MathF.Cos( a1 ), MathF.Sin( a1 ), 0 );
			var n0 = (d0 + (Vector3.Up * slope)).Normal;
			var n1 = (d1 + (Vector3.Up * slope)).Normal;
			Tri( color, bottom + (d0 * radius), bottom + (d1 * radius), top + (d1 * topRadius), n0, n1, n1 );
			Tri( color, bottom + (d0 * radius), top + (d1 * topRadius), top + (d0 * topRadius), n0, n1, n0 );
			if ( closeTop )
			{
				Tri( color, top, top + (d0 * topRadius), top + (d1 * topRadius), Vector3.Up, Vector3.Up, Vector3.Up );
			}

			Tri( color, bottom, bottom + (d1 * radius), bottom + (d0 * radius), Vector3.Down, Vector3.Down, Vector3.Down );
		}
	}

	/// <summary>A cone (tapered cylinder to a point).</summary>
	public void Cone( Color color, Vector3 bottom, float radius, float height, int segments )
		=> Cylinder( color, bottom, radius, height, 0.001f, segments );

	/// <summary>An axis-aligned box (optionally yawed) around <paramref name="centre"/>.</summary>
	public void Box( Color color, Vector3 centre, Vector3 size, float yaw = 0f )
	{
		var h = size * 0.5f;
		var rot = Rotation.FromYaw( yaw );
		Vector3 P( float x, float y, float z ) => centre + (rot * new Vector3( x * h.x, y * h.y, z * h.z ));
		Quad( color, P( -1, -1, 1 ), P( 1, -1, 1 ), P( 1, 1, 1 ), P( -1, 1, 1 ), centre );
		Quad( color, P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, 1, -1 ), P( -1, 1, -1 ), centre );
		Quad( color, P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, -1, 1 ), P( -1, -1, 1 ), centre );
		Quad( color, P( 1, -1, -1 ), P( 1, 1, -1 ), P( 1, 1, 1 ), P( 1, -1, 1 ), centre );
		Quad( color, P( 1, 1, -1 ), P( -1, 1, -1 ), P( -1, 1, 1 ), P( 1, 1, 1 ), centre );
		Quad( color, P( -1, 1, -1 ), P( -1, -1, -1 ), P( -1, -1, 1 ), P( -1, 1, 1 ), centre );
	}

	/// <summary>A hip roof over a box footprint (a pyramid with a ridge).</summary>
	public void Roof( Color color, Vector3 baseCentre, Vector2 size, float height )
	{
		var hx = size.x * 0.5f;
		var hy = size.y * 0.5f;
		var inside = baseCentre + (Vector3.Up * height * 0.3f);
		var apex = baseCentre + (Vector3.Up * height);
		Vector3 B( float x, float y ) => baseCentre + new Vector3( x * hx, y * hy, 0 );
		Flat( color, B( -1, -1 ), B( 1, -1 ), apex, inside );
		Flat( color, B( 1, -1 ), B( 1, 1 ), apex, inside );
		Flat( color, B( 1, 1 ), B( -1, 1 ), apex, inside );
		Flat( color, B( -1, 1 ), B( -1, -1 ), apex, inside );
	}

	/// <summary>
	/// A rock: a jittered ellipsoid with flat facets (each a little lighter or darker), yawed by <paramref name="yaw"/> and tilted by
	/// <paramref name="tilt"/> degrees. <paramref name="seed"/> picks the shape.
	/// </summary>
	public void Rock( Color color, Vector3 centre, Vector3 radii, float yaw, float tilt, int seed )
	{
		const int Segments = 7;
		const int Rings = 4;
		Prop( centre );
		var rot = Rotation.From( tilt, yaw, tilt * 0.6f );
		var points = new Vector3[Rings + 1, Segments];
		for ( var ring = 0; ring <= Rings; ring++ )
		{
			for ( var s = 0; s < Segments; s++ )
			{
				var t = ring / (float)Rings;
				var phi = (t - 0.5f) * MathF.PI;
				var a = (MathF.Tau * (s + (ring % 2 == 0 ? 0f : 0.5f))) / Segments;
				var u = new Vector3( MathF.Cos( phi ) * MathF.Cos( a ), MathF.Cos( phi ) * MathF.Sin( a ), MathF.Sin( phi ) );
				// The poles share one jitter, so they stay single points.
				var key = ring == 0 || ring == Rings ? ring * 100 : (ring * 100) + s;
				var jitter = 0.72f + (0.45f * IslandShape.Hash01( seed, key, 41 ));
				if ( ring == Rings )
				{
					jitter *= 0.75f; // flatter tops, like weathered stone
				}

				points[ring, s] = centre + (rot * new Vector3( u.x * radii.x, u.y * radii.y, u.z * radii.z ) * jitter);
			}
		}

		var f = 0;
		void Face( Vector3 a, Vector3 b, Vector3 c )
		{
			var shade = 0.86f + (0.26f * IslandShape.Hash01( seed, f++, 43 ));
			Flat( new Color( color.r * shade, color.g * shade, color.b * shade, color.a ), a, b, c, centre );
		}

		for ( var ring = 0; ring < Rings; ring++ )
		{
			for ( var s = 0; s < Segments; s++ )
			{
				var s1 = (s + 1) % Segments;
				Face( points[ring, s], points[ring, s1], points[ring + 1, s1] );
				Face( points[ring, s], points[ring + 1, s1], points[ring + 1, s] );
			}
		}
	}

	/// <summary>A rounded blob (ellipsoid with smooth normals, turned by <paramref name="yaw"/>): tree crowns, bushes, animals.</summary>
	public void Blob( Color color, Vector3 centre, Vector3 radii, int segments = 8, int rings = 4, float yaw = 0f )
	{
		var rot = Rotation.FromYaw( yaw );
		Vector3 P( int ring, int seg, out Vector3 n )
		{
			var t = ring / (float)rings; // 0 = bottom pole, 1 = top pole
			var phi = (t - 0.5f) * MathF.PI;
			var a = MathF.Tau * seg / segments;
			var u = new Vector3( MathF.Cos( phi ) * MathF.Cos( a ), MathF.Cos( phi ) * MathF.Sin( a ), MathF.Sin( phi ) );
			n = rot * new Vector3( u.x / radii.x, u.y / radii.y, u.z / radii.z ).Normal;
			return centre + (rot * new Vector3( u.x * radii.x, u.y * radii.y, u.z * radii.z ));
		}

		for ( var ring = 0; ring < rings; ring++ )
		{
			for ( var s = 0; s < segments; s++ )
			{
				var p00 = P( ring, s, out var n00 );
				var p10 = P( ring, s + 1, out var n10 );
				var p11 = P( ring + 1, s + 1, out var n11 );
				var p01 = P( ring + 1, s, out var n01 );
				Tri( color, p00, p10, p11, n00, n10, n11 );
				Tri( color, p00, p11, p01, n00, n11, n01 );
			}
		}
	}

	/// <summary>Creates one renderer per colour under <paramref name="parent"/> and returns them.</summary>
	public List<ModelRenderer> Build( GameObject parent, string name, Material material = null, bool shadows = true )
	{
		var result = new List<ModelRenderer>();
		var i = 0;
		if ( _terrain.Count > 0 )
		{
			var ground = new Mesh( TerrainMaterial );
			ground.CreateVertexBuffer( _terrain.Count, _terrain );
			ground.CreateIndexBuffer( _terrain.Count, Enumerable.Range( 0, _terrain.Count ).ToList() );
			ground.Bounds = BBox.FromPoints( _terrain.Select( v => v.Position ) );
			var go = new GameObject( true, $"{name} ground" ) { Parent = parent };
			var r = go.AddComponent<ModelRenderer>();
			r.Model = Model.Builder.AddMesh( ground ).Create();
			r.RenderType = shadows ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
			result.Add( r );
			Props = _props.Count > 0 ? new IslandProps( ground, _terrain, _props ) : null;
		}

		foreach ( var (color, verts) in _groups )
		{
			if ( verts.Count == 0 )
			{
				continue;
			}

			var mesh = new Mesh( material ?? DefaultMaterial );
			mesh.CreateVertexBuffer( verts.Count, verts );
			mesh.CreateIndexBuffer( verts.Count, Enumerable.Range( 0, verts.Count ).ToList() );
			mesh.Bounds = BBox.FromPoints( verts.Select( v => v.Position ) );
			var go = new GameObject( true, $"{name} {i++}" ) { Parent = parent };
			var r = go.AddComponent<ModelRenderer>();
			r.Model = Model.Builder.AddMesh( mesh ).Create();
			r.Tint = color;
			r.RenderType = shadows ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
			result.Add( r );
		}

		return result;
	}

	private static Vertex V( Vector3 p, Vector3 n )
	{
		var t = MathF.Abs( n.z ) < 0.9f ? Vector3.Cross( n, Vector3.Up ).Normal : Vector3.Cross( n, Vector3.Forward ).Normal;
		return new Vertex( p, n, t, new Vector4( p.x / 512f, p.y / 512f, 0, 0 ) );
	}

	private static Vertex V( Vector3 p, Vector3 n, Color c )
	{
		var v = V( p, n );
		v.Color = c.ToColor32();
		return v;
	}
}
