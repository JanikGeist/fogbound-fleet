namespace Schiffe.Presentation;

/// <summary>
/// The way of a torpedo in one piece: out of the tube, around the outside of the target grid if the chosen edge is on another side, then
/// down its row or column. Turns are rounded and the speed changes evenly, so it never jumps. Times are seconds in Full.
/// </summary>
public sealed class TorpedoTrack
{
	private const float TubeRun = 1.4f; // cells straight out of the tube
	private const float TurnCells = 1.3f; // where a turn begins and ends, from its corner
	private const float SwingCells = 2f; // room to turn around in front of the entry

	private readonly List<Vector3> _points = new();
	private readonly List<float> _lengths = new();
	private readonly float _transit;
	private readonly float _startSpeed;
	private readonly float _runSpeed;

	/// <summary>
	/// A track from <paramref name="tube"/> along <paramref name="ahead"/> to the entry <paramref name="outside"/> cells before the first
	/// cell of the line, then along <paramref name="run"/>.
	/// </summary>
	public TorpedoTrack( ZoneFrame zone, Vector3 tube, Vector3 ahead, Vector3 entry, Vector3 run, float outside )
	{
		var cell = zone.CellSize;
		tube = tube.WithZ( entry.z );
		var clear = tube + (ahead * TubeRun * cell);
		var way = new List<Vector3> { tube, clear };
		way.AddRange( Around( zone, clear, entry, outside ) );
		var side = entry - way[^1];
		if ( Vector3.Dot( side.Normal, run ) < -0.15f )
		{
			// It would have to turn back sharply into the line: it passes the edge first and swings round.
			side = (side - (run * Vector3.Dot( side, run ))).Normal * SwingCells * cell;
			way.Add( entry - side );
			way.Add( entry - side - (run * SwingCells * cell) );
			way.Add( entry - (run * SwingCells * cell) );
		}

		way.Add( entry );
		way.Add( entry + (run * cell * (System.Math.Max( zone.Columns, zone.Rows ) + 4f)) );
		Round( way, TurnCells * cell );

		// Up to the entry it covers a way of any length; it gets there at its running speed.
		var toEntry = LengthTo( entry );
		_runSpeed = OrderTiming.TorpedoSpeed * cell;
		_transit = System.Math.Min( OrderTiming.TorpedoTransit, 2f * toEntry / (_runSpeed * 1.4f) );
		_startSpeed = (2f * toEntry / _transit) - _runSpeed;
	}

	/// <summary>Seconds until it passes the entry.</summary>
	public float Transit => _transit;

	/// <summary>The position after some seconds.</summary>
	public Vector3 At( float seconds )
	{
		var t = MathF.Max( 0f, seconds );
		var turn = MathF.Min( t, _transit );
		var s = (_startSpeed * turn) + ((_runSpeed - _startSpeed) * turn * turn / (2f * _transit)) + (_runSpeed * MathF.Max( 0f, t - _transit ));
		var i = _lengths.BinarySearch( s );
		i = System.Math.Clamp( i < 0 ? ~i : i, 1, _points.Count - 1 );
		var part = _lengths[i] - _lengths[i - 1];
		return Vector3.Lerp( _points[i - 1], _points[i], part <= 0f ? 1f : (s - _lengths[i - 1]) / part );
	}

	// The corners to go round: the shortest way that doesn't cross the grid.
	private static IReadOnlyList<Vector3> Around( ZoneFrame zone, Vector3 from, Vector3 to, float outside )
	{
		var right = zone.Columns - 1 + outside;
		var bottom = zone.Rows - 1 + outside;
		var corners = new[] { (-outside, -outside), (right, -outside), (right, bottom), (-outside, bottom) }
			.Select( c => WaterMark.At( zone, c.Item1, c.Item2 ).WithZ( to.z ) ).ToArray();
		var ways = new List<Vector3[]> { Array.Empty<Vector3>() };
		for ( var i = 0; i < 4; i++ )
		{
			ways.Add( new[] { corners[i] } );
			ways.Add( new[] { corners[i], corners[(i + 1) % 4] } );
			ways.Add( new[] { corners[i], corners[(i + 3) % 4] } );
		}

		float Length( Vector3[] way ) => Legs( from, way, to ).Sum( l => (l.B - l.A).Length );
		return ways.OrderBy( Length ).FirstOrDefault( w => Legs( from, w, to ).All( l => !Crosses( zone, l.A, l.B ) ) ) ?? ways[0];
	}

	private static IEnumerable<(Vector3 A, Vector3 B)> Legs( Vector3 from, Vector3[] way, Vector3 to )
	{
		var a = from;
		foreach ( var b in way.Append( to ) )
		{
			yield return (a, b);
			a = b;
		}
	}

	private static bool Crosses( ZoneFrame zone, Vector3 a, Vector3 b )
	{
		for ( var i = 1; i < 64; i++ )
		{
			if ( zone.TryWorldToCell( Vector3.Lerp( a, b, i / 64f ), out _ ) )
			{
				return true;
			}
		}

		return false;
	}

	private void Round( List<Vector3> way, float turn )
	{
		Add( way[0] );
		for ( var i = 1; i < way.Count - 1; i++ )
		{
			var (back, on) = (way[i - 1] - way[i], way[i + 1] - way[i]);
			var a = way[i] + (back.Normal * MathF.Min( turn, back.Length * 0.5f ));
			var b = way[i] + (on.Normal * MathF.Min( turn, on.Length * 0.5f ));
			for ( var k = 0; k <= 12; k++ )
			{
				var t = k / 12f;
				Add( Vector3.Lerp( Vector3.Lerp( a, way[i], t ), Vector3.Lerp( way[i], b, t ), t ) );
			}
		}

		Add( way[^1] );
	}

	private void Add( Vector3 p )
	{
		_lengths.Add( _points.Count == 0 ? 0f : _lengths[^1] + (p - _points[^1]).Length );
		_points.Add( p );
	}

	// The length up to the entry, measured back from the end: the last leg is straight, only its corner is cut.
	private float LengthTo( Vector3 entry ) => _lengths[^1] - (_points[^1] - entry).Length;
}
