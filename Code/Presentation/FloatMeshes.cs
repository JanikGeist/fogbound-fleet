namespace Schiffe.Presentation;

/// <summary>
/// Small runtime models for the float grid (bead, coordinate buoy, corner spar): flat-shaded primitives built into one
/// <see cref="Model"/> each, so a zone can draw all of a kind with one <see cref="SceneModelInstances"/>.
/// Both windings are emitted so culling doesn't matter for such small shapes. Replaced by authored models in M6.
/// </summary>
public static class FloatMeshes
{
	private static Material _material;

	private static Material DefaultMaterial => _material ??= Material.Load( "materials/default.vmat" );

	/// <summary>A flattened dome of radius 1 (instances scale it): the bead on the grid lines.</summary>
	public static Model Bead()
	{
		var v = new List<Vertex>();
		const int segments = 10, rings = 3;
		Vector3 P( int ring, int seg )
		{
			var t = ring / (float)rings;
			var r = MathF.Cos( t * MathF.PI * 0.5f );
			var z = (MathF.Sin( t * MathF.PI * 0.5f ) * 0.75f) - 0.15f;
			var a = MathF.Tau * seg / segments;
			return new Vector3( MathF.Cos( a ) * r, MathF.Sin( a ) * r, z );
		}

		for ( var ring = 0; ring < rings; ring++ )
		{
			for ( var s = 0; s < segments; s++ )
			{
				Quad( v, P( ring, s ), P( ring, s + 1 ), P( ring + 1, s + 1 ), P( ring + 1, s ), new Vector3( 0, 0, -1 ) );
			}
		}

		return Build( v );
	}

	/// <summary>A buoy of radius 1 (instances scale it): a short tapered drum with a stub mast, 170 units tall at scale 1 ≈ 2 radii.</summary>
	public static Model Buoy()
	{
		var v = new List<Vertex>();
		Cylinder( v, new Vector3( 0, 0, -0.6f ), 1f, 2.2f, 0.7f, 12 );
		Cylinder( v, new Vector3( 0, 0, 1.6f ), 0.22f, 1.4f, 0.22f, 8 );
		return Build( v );
	}

	/// <summary>A corner spar buoy with an X topmark, about 8 units tall per unit of scale.</summary>
	public static Model Spar()
	{
		var v = new List<Vertex>();
		Cylinder( v, new Vector3( 0, 0, -1f ), 1f, 3.2f, 0.65f, 10 );
		Cylinder( v, new Vector3( 0, 0, 2.2f ), 0.3f, 3.6f, 0.3f, 8 );
		Box( v, new Vector3( 0, 0, 6.2f ), new Vector3( 2.6f, 0.35f, 0.35f ), 45 );
		Box( v, new Vector3( 0, 0, 6.2f ), new Vector3( 2.6f, 0.35f, 0.35f ), -45 );
		return Build( v );
	}

	private static Model Build( List<Vertex> verts )
	{
		var mesh = new Mesh( DefaultMaterial );
		mesh.CreateVertexBuffer( verts.Count, verts );
		mesh.CreateIndexBuffer( verts.Count, Enumerable.Range( 0, verts.Count ).ToList() );
		mesh.Bounds = BBox.FromPoints( verts.Select( x => x.Position ) );
		return Model.Builder.AddMesh( mesh ).Create();
	}

	private static void Tri( List<Vertex> list, Vector3 a, Vector3 b, Vector3 c, Vector3 inside )
	{
		var n = Vector3.Cross( b - a, c - a );
		if ( n.LengthSquared < 1e-9f )
		{
			return;
		}

		n = n.Normal;
		if ( Vector3.Dot( n, ((a + b + c) / 3f) - inside ) < 0 )
		{
			n = -n;
		}

		var t = MathF.Abs( n.z ) < 0.9f ? Vector3.Cross( n, Vector3.Up ).Normal : Vector3.Cross( n, Vector3.Forward ).Normal;
		void Add( Vector3 p ) => list.Add( new Vertex( p, n, t, new Vector4( p.x, p.y, 0, 0 ) ) );
		Add( a ); Add( b ); Add( c );
		Add( a ); Add( c ); Add( b );
	}

	private static void Quad( List<Vertex> list, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside )
	{
		Tri( list, a, b, c, inside );
		Tri( list, a, c, d, inside );
	}

	private static void Cylinder( List<Vertex> list, Vector3 bottom, float radius, float height, float topRadius, int segments )
	{
		var inside = bottom + (Vector3.Up * height * 0.5f);
		var top = bottom + (Vector3.Up * height);
		for ( var i = 0; i < segments; i++ )
		{
			float a0 = MathF.Tau * i / segments, a1 = MathF.Tau * (i + 1) / segments;
			var d0 = new Vector3( MathF.Cos( a0 ), MathF.Sin( a0 ), 0 );
			var d1 = new Vector3( MathF.Cos( a1 ), MathF.Sin( a1 ), 0 );
			Quad( list, bottom + (d0 * radius), bottom + (d1 * radius), top + (d1 * topRadius), top + (d0 * topRadius), inside );
			Tri( list, top, top + (d0 * topRadius), top + (d1 * topRadius), inside );
			Tri( list, bottom, bottom + (d1 * radius), bottom + (d0 * radius), inside );
		}
	}

	private static void Box( List<Vertex> list, Vector3 centre, Vector3 size, float yaw )
	{
		var h = size * 0.5f;
		var rot = Rotation.FromYaw( yaw );
		Vector3 P( float x, float y, float z ) => centre + (rot * new Vector3( x * h.x, y * h.y, z * h.z ));
		Quad( list, P( -1, -1, 1 ), P( 1, -1, 1 ), P( 1, 1, 1 ), P( -1, 1, 1 ), centre );
		Quad( list, P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, 1, -1 ), P( -1, 1, -1 ), centre );
		Quad( list, P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, -1, 1 ), P( -1, -1, 1 ), centre );
		Quad( list, P( 1, -1, -1 ), P( 1, 1, -1 ), P( 1, 1, 1 ), P( 1, -1, 1 ), centre );
		Quad( list, P( 1, 1, -1 ), P( -1, 1, -1 ), P( -1, 1, 1 ), P( 1, 1, 1 ), centre );
		Quad( list, P( -1, 1, -1 ), P( -1, -1, -1 ), P( -1, -1, 1 ), P( -1, 1, 1 ), centre );
	}
}
