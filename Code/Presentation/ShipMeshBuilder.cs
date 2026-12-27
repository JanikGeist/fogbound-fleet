namespace Schiffe.Presentation;

/// <summary>
/// Collects triangles per <see cref="ShipPart"/> and turns each group into a runtime <see cref="Model"/> (ADR-0012 style: procedural
/// geometry in code, no authored assets). Shapes are emitted with proper (smooth or flat) normals; both windings are emitted so a
/// shape never depends on the engine's culling convention. A transform stack lets a design build a turret or a mast once in its own
/// space and place it anywhere on the ship.
/// </summary>
internal sealed class ShipMeshBuilder
{
	private static Material _material;

	private readonly Dictionary<ShipPart, List<Vertex>> _groups = new();
	private readonly List<(Vector3 Origin, Rotation Rot)> _stack = new();
	private Vector3 _origin = Vector3.Zero;
	private Rotation _rot = Rotation.Identity;

	private static Material DefaultMaterial => _material ??= Material.Load( "materials/default.vmat" );

	/// <summary>Triangles collected so far.</summary>
	public int TriangleCount => _groups.Values.Sum( v => v.Count ) / 6;

	/// <summary>Makes the following shapes relative to <paramref name="origin"/> / <paramref name="rot"/> (in the current space).</summary>
	public void Push( Vector3 origin, Rotation rot )
	{
		_stack.Add( (_origin, _rot) );
		_origin += _rot * origin;
		_rot = _rot * rot;
	}

	/// <summary>Undoes the last <see cref="Push"/>.</summary>
	public void Pop()
	{
		(_origin, _rot) = _stack[^1];
		_stack.RemoveAt( _stack.Count - 1 );
	}

	/// <summary>The current space's point in ship space.</summary>
	public Vector3 ToShip( Vector3 p ) => _origin + (_rot * p);

	private void Add( ShipPart part, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc )
	{
		var pa = ToShip( a );
		var pb = ToShip( b );
		var pc = ToShip( c );
		if ( Vector3.Cross( pb - pa, pc - pa ).LengthSquared < 0.01f )
		{
			return;
		}

		if ( !_groups.TryGetValue( part, out var list ) )
		{
			_groups[part] = list = new List<Vertex>();
		}

		na = _rot * na;
		nb = _rot * nb;
		nc = _rot * nc;
		list.Add( V( pa, na ) );
		list.Add( V( pb, nb ) );
		list.Add( V( pc, nc ) );
		list.Add( V( pa, na ) );
		list.Add( V( pc, nc ) );
		list.Add( V( pb, nb ) );
	}

	private static Vertex V( Vector3 p, Vector3 n )
	{
		var t = MathF.Abs( n.z ) < 0.9f ? Vector3.Cross( n, Vector3.Up ).Normal : Vector3.Cross( n, Vector3.Forward ).Normal;
		return new Vertex( p, n, t, new Vector4( p.x / 512f, p.y / 512f, 0, 0 ) );
	}

	/// <summary>One flat triangle whose normal faces away from <paramref name="inside"/> (current space).</summary>
	public void Tri( ShipPart part, Vector3 a, Vector3 b, Vector3 c, Vector3 inside )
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

		Add( part, a, b, c, n, n, n );
	}

	/// <summary>A flat quad facing away from <paramref name="inside"/>.</summary>
	public void Quad( ShipPart part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside )
	{
		Tri( part, a, b, c, inside );
		Tri( part, a, c, d, inside );
	}

	/// <summary>A flat polygon (convex or star-shaped around its centroid) with the given normal.</summary>
	public void Poly( ShipPart part, IReadOnlyList<Vector3> pts, Vector3 normal )
	{
		var c = Vector3.Zero;
		foreach ( var p in pts )
		{
			c += p;
		}

		c /= pts.Count;
		for ( var i = 0; i < pts.Count; i++ )
		{
			var a = pts[i];
			var b = pts[(i + 1) % pts.Count];
			Add( part, c, a, b, normal, normal, normal );
		}
	}

	/// <summary>A box of <paramref name="size"/> around <paramref name="centre"/> (optionally rotated about its centre).</summary>
	public void Box( ShipPart part, Vector3 centre, Vector3 size, Rotation? rot = null )
	{
		Push( centre, rot ?? Rotation.Identity );
		var h = size * 0.5f;
		Vector3 P( float x, float y, float z ) => new( x * h.x, y * h.y, z * h.z );
		var o = Vector3.Zero;
		Quad( part, P( -1, -1, 1 ), P( 1, -1, 1 ), P( 1, 1, 1 ), P( -1, 1, 1 ), o );
		Quad( part, P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, 1, -1 ), P( -1, 1, -1 ), o );
		Quad( part, P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, -1, 1 ), P( -1, -1, 1 ), o );
		Quad( part, P( 1, -1, -1 ), P( 1, 1, -1 ), P( 1, 1, 1 ), P( 1, -1, 1 ), o );
		Quad( part, P( 1, 1, -1 ), P( -1, 1, -1 ), P( -1, 1, 1 ), P( 1, 1, 1 ), o );
		Quad( part, P( -1, 1, -1 ), P( -1, -1, -1 ), P( -1, -1, 1 ), P( -1, 1, 1 ), o );
		Pop();
	}

	/// <summary>
	/// A cone frustum from <paramref name="p0"/> (radius <paramref name="r0"/>) to <paramref name="p1"/> (<paramref name="r1"/>), smooth
	/// around its axis, with flat caps. Used for funnels, barrels, masts, barbettes and the like.
	/// </summary>
	public void Frustum( ShipPart part, Vector3 p0, Vector3 p1, float r0, float r1, int segments = 10, bool caps = true )
	{
		var axis = p1 - p0;
		if ( axis.LengthSquared < 1e-4f )
		{
			return;
		}

		var up = axis.Normal;
		var side = MathF.Abs( up.z ) > 0.95f ? Vector3.Forward : Vector3.Up;
		var u = Vector3.Cross( up, side ).Normal;
		var v = Vector3.Cross( up, u ).Normal;
		var slope = (r0 - r1) / axis.Length;
		for ( var i = 0; i < segments; i++ )
		{
			float a0 = MathF.Tau * i / segments, a1 = MathF.Tau * (i + 1) / segments;
			var d0 = (u * MathF.Cos( a0 )) + (v * MathF.Sin( a0 ));
			var d1 = (u * MathF.Cos( a1 )) + (v * MathF.Sin( a1 ));
			var n0 = (d0 + (up * slope)).Normal;
			var n1 = (d1 + (up * slope)).Normal;
			Add( part, p0 + (d0 * r0), p0 + (d1 * r0), p1 + (d1 * r1), n0, n1, n1 );
			Add( part, p0 + (d0 * r0), p1 + (d1 * r1), p1 + (d0 * r1), n0, n1, n0 );
			if ( caps )
			{
				Add( part, p1, p1 + (d0 * r1), p1 + (d1 * r1), up, up, up );
				Add( part, p0, p0 + (d1 * r0), p0 + (d0 * r0), -up, -up, -up );
			}
		}
	}

	/// <summary>
	/// A side-profile prism: the polygon <paramref name="profile"/> (x, z; convex) extruded along Y from <paramref name="y0"/> to
	/// <paramref name="y1"/>. Flat shaded. Used for sloped turret housings, boat hulls and wedges.
	/// </summary>
	public void Prism( ShipPart part, IReadOnlyList<Vector2> profile, float y0, float y1 )
	{
		var c2 = Vector2.Zero;
		foreach ( var p in profile )
		{
			c2 += p;
		}

		c2 /= profile.Count;
		var centre = new Vector3( c2.x, (y0 + y1) * 0.5f, c2.y );
		for ( var i = 0; i < profile.Count; i++ )
		{
			var a = profile[i];
			var b = profile[(i + 1) % profile.Count];
			Quad( part, new Vector3( a.x, y0, a.y ), new Vector3( b.x, y0, b.y ), new Vector3( b.x, y1, b.y ), new Vector3( a.x, y1, a.y ), centre );
			Tri( part, centre with { y = y0 }, new Vector3( a.x, y0, a.y ), new Vector3( b.x, y0, b.y ), centre );
			Tri( part, centre with { y = y1 }, new Vector3( a.x, y1, a.y ), new Vector3( b.x, y1, b.y ), centre );
		}
	}

	/// <summary>
	/// A smooth skin over a grid of points (<c>grid[i, j]</c>, <paramref name="segmentPart"/> picks the part of ring segment j). Normals
	/// are the area-weighted average of the faces around each point, oriented away from <paramref name="inside"/>(i).
	/// </summary>
	public void Skin( Vector3[,] grid, Func<int, ShipPart> segmentPart, Func<int, Vector3> inside )
	{
		var ni = grid.GetLength( 0 );
		var nj = grid.GetLength( 1 );
		var normals = new Vector3[ni, nj];
		for ( var i = 0; i < ni - 1; i++ )
		{
			for ( var j = 0; j < nj - 1; j++ )
			{
				var a = grid[i, j];
				var b = grid[i + 1, j];
				var c = grid[i + 1, j + 1];
				var d = grid[i, j + 1];
				var n = Vector3.Cross( c - a, d - b );
				if ( Vector3.Dot( n, ((a + b + c + d) * 0.25f) - inside( i ) ) < 0 )
				{
					n = -n;
				}

				normals[i, j] += n;
				normals[i + 1, j] += n;
				normals[i + 1, j + 1] += n;
				normals[i, j + 1] += n;
			}
		}

		for ( var i = 0; i < ni; i++ )
		{
			for ( var j = 0; j < nj; j++ )
			{
				normals[i, j] = normals[i, j].LengthSquared < 1e-8f ? Vector3.Up : normals[i, j].Normal;
			}
		}

		for ( var i = 0; i < ni - 1; i++ )
		{
			for ( var j = 0; j < nj - 1; j++ )
			{
				var part = segmentPart( j );
				Add( part, grid[i, j], grid[i + 1, j], grid[i + 1, j + 1], normals[i, j], normals[i + 1, j], normals[i + 1, j + 1] );
				Add( part, grid[i, j], grid[i + 1, j + 1], grid[i, j + 1], normals[i, j], normals[i + 1, j + 1], normals[i, j + 1] );
			}
		}
	}

	/// <summary>Builds one model per part group.</summary>
	public Dictionary<ShipPart, Model> BuildModels()
	{
		var result = new Dictionary<ShipPart, Model>();
		foreach ( var (part, verts) in _groups )
		{
			if ( verts.Count == 0 )
			{
				continue;
			}

			var mesh = new Mesh( DefaultMaterial );
			mesh.CreateVertexBuffer( verts.Count, verts );
			mesh.CreateIndexBuffer( verts.Count, Enumerable.Range( 0, verts.Count ).ToList() );
			mesh.Bounds = BBox.FromPoints( verts.Select( v => v.Position ) );
			result[part] = Model.Builder.AddMesh( mesh ).Create();
		}

		return result;
	}
}
