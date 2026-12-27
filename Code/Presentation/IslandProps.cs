namespace Schiffe.Presentation;

/// <summary>
/// The trees, huts and rocks of an island zone. They share one mesh with the ground, so hiding some of them (where an emplacement stands or a
/// shell fell) means folding their triangles to a point in the vertex buffer: no extra renderers, and it can be undone.
/// </summary>
internal sealed class IslandProps
{
	private readonly Mesh _mesh;
	private readonly List<Vertex> _vertices;
	private readonly List<(int Start, Vector3 At)> _props;
	private readonly bool[] _hidden;

	/// <summary>Takes over the built ground mesh, its vertices, and where each prop starts in them (in order).</summary>
	public IslandProps( Mesh mesh, List<Vertex> vertices, List<(int Start, Vector3 At)> props )
	{
		_mesh = mesh;
		_vertices = vertices;
		_props = props;
		_hidden = new bool[props.Count];
	}

	/// <summary>Props hidden now.</summary>
	public int Hidden => _hidden.Count( h => h );

	/// <summary>Hides the props that stand within one of <paramref name="clearings"/> (local centre and radius) and shows all others.</summary>
	public void Clear( IReadOnlyCollection<(Vector3 Centre, float Radius)> clearings )
	{
		for ( var i = 0; i < _props.Count; i++ )
		{
			var (start, at) = _props[i];
			var hide = clearings.Any( c => (at - c.Centre).WithZ( 0f ).LengthSquared < c.Radius * c.Radius );
			var end = i + 1 < _props.Count ? _props[i + 1].Start : _vertices.Count;
			if ( hide == _hidden[i] || end == start )
			{
				continue;
			}

			_hidden[i] = hide;
			var part = _vertices.GetRange( start, end - start );
			if ( hide )
			{
				for ( var k = 0; k < part.Count; k++ )
				{
					part[k] = part[0];
				}
			}

			_mesh.SetVertexBufferData( part, start );
		}
	}
}
