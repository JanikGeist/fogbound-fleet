using System.Globalization;

namespace Schiffe.Presentation;

/// <summary>
/// The emblems of the flags as outlines: 100 units across, origin in the middle, <c>y</c> down. Each is written as SVG path data, filled or
/// drawn as a line with round ends, which is turned into polygons once.
/// </summary>
internal static class FlagEmblems
{
	/// <summary>Outlines filled together. <paramref name="EvenOdd"/> cuts holes where they overlap.</summary>
	public sealed record Shape( IReadOnlyList<Vector2[]> Contours, bool EvenOdd );

	private const float Pen = 9f;
	private static readonly Dictionary<string, Shape[]> Built = new();

	/// <summary>The shapes of an emblem by id; nothing for an unknown one or none.</summary>
	public static Shape[] Shapes( string id ) => Built.TryGetValue( id ?? "", out var s ) ? s : Built[id ?? ""] = Build( id ).ToArray();

	private static IEnumerable<Shape> Build( string id ) => id switch
	{
		"anchor" => new[]
		{
			Stroke( "M0-22V42M-20-14H20M-38 10Q-34 42 0 44Q34 42 38 10" ), Fill( "M-48 16L-38-4L-26 14ZM48 16L38-4L26 14Z" ), Ring( 0, -33, 10 ),
		},
		"lighthouse" => new[]
		{
			Fill( "M-13-18H13L20 46H-20ZM-17-24H17V-17H-17ZM-10-40H10V-26H-10ZM-13-41L0-50L13-41Z" ), Fill( "M16-36L50-46V-22L16-29ZM-16-36L-50-46V-22L-16-29Z" ),
		},
		"waves" => new[] { Stroke( string.Concat( new[] { -24, 2, 28 }.Select( y => $"M-46 {y}q12-20 23 0t23 0t23 0t23 0" ) ) ) },
		"star" => new[] { Star( 5, 48, 19 ) },
		"fish" => new[] { Fill( "M-46 0Q-10-34 24-4L46-24V24L24 4Q-10 34-46 0Z" ) },
		"gull" => new[] { Stroke( "M-48-8Q-24-32 0 6Q24-32 48-8" ) },
		"moon" => new[] { Fill( "M14-46A47 47 0 1 0 40 28A38 38 0 1 1 14-46Z" ) },
		"ships_bell" => new[] { Fill( "M-34 26Q-24 14-24-10Q-22-36 0-38Q22-36 24-10Q24 14 34 26Z" ), Disc( 0, 35, 9 ), Disc( 0, -42, 6 ) },
		"sun" => Spokes( 32, 44, Pen ).Prepend( Disc( 0, 0, 22 ) ),
		"sailing_boat" => new[] { Fill( "M-4-46V14H-38ZM4-34V14H34ZM-42 22H42L30 42H-30Z" ) },
		"ships_wheel" => Spokes( 0, 46, 7 ).Append( Ring( 0, 0, 27 ) ).Append( Disc( 0, 0, 9 ) ),
		"whale" => new[]
		{
			Fill( "M-48 6Q-46-22-14-22Q16-22 25 2Q30 10 34 0Q24-8 24-24Q34-22 39-13Q43-23 50-24Q52-8 43 0Q44 32 6 32H-24Q-46 30-48 6Z" + Circle( -30, 4, 4 ), true ),
			Stroke( "M-20-29Q-20-42-32-43M-20-29Q-20-42-8-43", 6 ),
		},
		"crab" => new[]
		{
			Fill( "M-28 10A28 19 0 1 0 28 10A28 19 0 1 0-28 10Z" ),
			Stroke( "M-22 0Q-38-6-34-22M22 0Q38-6 34-22M-26 16L-46 22M-22 24L-38 38M26 16L46 22M22 24L38 38M-9-8V-20M9-8V-20", 7 ),
			Fill( "M-34-18A14 14 0 1 1-24-42L-32-30L-20-32A14 14 0 0 1-34-18Z" ), Fill( "M34-18A14 14 0 1 0 24-42L32-30L20-32A14 14 0 0 0 34-18Z" ),
		},
		"divers_helmet" => new[]
		{
			Fill( Circle( 0, -12, 34 ) + Circle( 0, -12, 17 ), true ), Fill( "M-32 26H32L42 44H-42Z" ), Stroke( "M0-28V4M-16-12H16", 5 ), Disc( -40, -12, 7 ), Disc( 40, -12, 7 ),
		},
		"torpedo" => new[] { Fill( "M-28-11H26Q48-9 48 0Q48 9 26 11H-28ZM-36-22H-29V22H-36ZM-49-14H-42V14H-49Z" ) },
		"crossed_shells" => new[] { -0.7f, 0.7f }.Select( a => Map( Fill( "M-9 44V-16Q-9-36 0-48Q9-36 9-16V44Z" ),
			p => new Vector2( (p.x * MathF.Cos( a )) - (p.y * MathF.Sin( a )), (p.x * MathF.Sin( a )) + (p.y * MathF.Cos( a )) ) ) ),
		"compass_rose" => new[] { Star( 4, 30, 9, MathF.PI / 4f ), Star( 4, 50, 10 ) },
		"crossed_sabres" => new[] { 1f, -1f }.SelectMany( m => new[] { Stroke( "M-32 34Q22 8 36-44", 8 ), Stroke( "M-38 18Q-20 24-20 42M-32 34L-42 43", 6 ) }
			.Select( s => Map( s, p => new Vector2( p.x * m, p.y ) ) ) ),
		"kraken" => new[]
		{
			Fill( "M0-47C-27-47-31-20-21-2H21C31-20 27-47 0-47Z" + Circle( -9, -14, 5 ) + Circle( 9, -14, 5 ), true ),
			Stroke( "M-16 0Q-20 24-36 18Q-46 12-42 2M-7 0Q-8 36-24 42M16 0Q20 24 36 18Q46 12 42 2M7 0Q8 36 24 42", 8 ),
		},
		"trident" => new[] { Stroke( "M0 46V-36M-26-30V-12Q-26 6 0 6Q26 6 26-12V-30" ), Fill( "M-9-32L0-50L9-32ZM-35-26L-26-44L-17-26ZM35-26L26-44L17-26Z" ) },
		"admirals_crown" => new[] { Fill( "M-42 28L-46-22L-22 2L0-36L22 2L46-22L42 28ZM-42 34H42V44H-42Z" ), Disc( 0, -40, 6 ), Disc( -46, -26, 6 ), Disc( 46, -26, 6 ) },
		_ => System.Array.Empty<Shape>(),
	};

	private static string Circle( float x, float y, float r ) => FormattableString.Invariant( $"M{x - r} {y}A{r} {r} 0 1 0 {x + r} {y}A{r} {r} 0 1 0 {x - r} {y}Z" );

	private static Shape Disc( float x, float y, float r ) => Fill( Circle( x, y, r ) );

	private static Shape Ring( float x, float y, float r ) => Fill( Circle( x, y, r + (Pen / 2f) ) + Circle( x, y, r - (Pen / 2f) ), true );

	private static Shape Star( int points, float outer, float inner, float turn = 0f ) => new( new[]
	{
		Enumerable.Range( 0, points * 2 ).Select( i => Polar( turn - (MathF.PI / 2f) + (i * MathF.PI / points), i % 2 == 0 ? outer : inner ) ).ToArray(),
	}, false );

	private static IEnumerable<Shape> Spokes( float from, float to, float width ) => Enumerable.Range( 0, 8 ).Select( i => i * MathF.PI / 4f )
		.Select( a => Outline( new[] { new[] { Polar( a, from ), Polar( a, to ) } }, width ) );

	private static Vector2 Polar( float angle, float r ) => new( MathF.Cos( angle ) * r, MathF.Sin( angle ) * r );

	private static Shape Map( Shape s, Func<Vector2, Vector2> f ) => new( s.Contours.Select( c => c.Select( f ).ToArray() ).ToArray(), s.EvenOdd );

	private static Shape Fill( string path, bool evenOdd = false ) => new( Parse( path ), evenOdd );

	private static Shape Stroke( string path, float width = Pen ) => Outline( Parse( path ), width );

	/// <summary>Lines with round ends and corners as one shape: a box per piece and a disc per point, all turning the same way.</summary>
	private static Shape Outline( IEnumerable<Vector2[]> lines, float width )
	{
		var result = new List<Vector2[]>();
		var half = width / 2f;
		foreach ( var line in lines )
		{
			for ( var i = 0; i < line.Length; i++ )
			{
				var p = line[i];
				result.Add( Enumerable.Range( 0, 20 ).Select( k => p + Polar( k * MathF.PI / 10f, half ) ).ToArray() );
				if ( i > 0 && (p - line[i - 1]).Length > 0.001f )
				{
					var along = (p - line[i - 1]).Normal * half;
					var side = new Vector2( -along.y, along.x );
					result.Add( new[] { line[i - 1] - side, p - side, p + side, line[i - 1] + side } );
				}
			}
		}

		return new Shape( result, false );
	}

	/// <summary>SVG path data as polylines: M L H V Q C A Z, and the relative q and t.</summary>
	private static List<Vector2[]> Parse( string path )
	{
		const int steps = 12;
		var result = new List<Vector2[]>();
		var line = new List<Vector2>();
		var at = Vector2.Zero;
		var control = Vector2.Zero;
		var i = 0;

		float Number()
		{
			while ( path[i] is ' ' or ',' )
			{
				i++;
			}

			var start = i++;
			while ( i < path.Length && (char.IsDigit( path[i] ) || path[i] == '.') )
			{
				i++;
			}

			return float.Parse( path[start..i], NumberStyles.Float, CultureInfo.InvariantCulture );
		}

		Vector2 Point()
		{
			var x = Number();
			return new Vector2( x, Number() );
		}

		void End()
		{
			if ( line.Count > 0 )
			{
				result.Add( line.ToArray() );
			}

			line.Clear();
		}

		void Curve( Func<float, Vector2> f, Vector2 to )
		{
			for ( var k = 1; k < steps; k++ )
			{
				line.Add( f( (float)k / steps ) );
			}

			line.Add( at = to );
		}

		void Quadratic( Vector2 c, Vector2 to )
		{
			var from = at;
			control = c;
			Curve( t => (from * ((1f - t) * (1f - t))) + (c * (2f * t * (1f - t))) + (to * (t * t)), to );
		}

		while ( i < path.Length )
		{
			switch ( path[i++] )
			{
				case 'M':
					End();
					line.Add( at = Point() );
					break;
				case 'L':
					line.Add( at = Point() );
					break;
				case 'H':
					line.Add( at = new Vector2( Number(), at.y ) );
					break;
				case 'V':
					line.Add( at = new Vector2( at.x, Number() ) );
					break;
				case 'Q':
				{
					var c = Point();
					Quadratic( c, Point() );
					break;
				}
				case 'q':
				{
					var from = at;
					var c = from + Point();
					Quadratic( c, from + Point() );
					break;
				}
				case 't':
				{
					var c = (at * 2f) - control;
					Quadratic( c, at + Point() );
					break;
				}
				case 'C':
				{
					var from = at;
					var (a, b, to) = (Point(), Point(), Point());
					Curve( t => (from * ((1f - t) * (1f - t) * (1f - t))) + (a * (3f * t * (1f - t) * (1f - t))) + (b * (3f * t * t * (1f - t))) + (to * (t * t * t)), to );
					break;
				}
				case 'A':
				{
					var radii = Point();
					Number();
					var (large, sweep) = (Number() > 0.5f, Number() > 0.5f);
					Arc( line, at, radii, large, sweep, at = Point() );
					break;
				}
				case 'Z':
					End();
					break;
			}
		}

		End();
		return result;
	}

	/// <summary>An SVG arc without rotation, as many short lines (SVG 1.1, F.6.5).</summary>
	private static void Arc( List<Vector2> line, Vector2 from, Vector2 radii, bool large, bool sweep, Vector2 to )
	{
		const int steps = 32;
		var d = new Vector2( (from.x - to.x) / (2f * radii.x), (from.y - to.y) / (2f * radii.y) ); // half the chord on the unit circle
		var half = MathF.Min( 1f, d.Length );
		var rise = MathF.Sqrt( MathF.Max( 0f, 1f - (half * half) ) ) / MathF.Max( half, 0.0001f ) * (large == sweep ? -1f : 1f);
		var centre = new Vector2( rise * d.y, -rise * d.x );
		var start = MathF.Atan2( d.y - centre.y, d.x - centre.x );
		var turn = MathF.Atan2( -d.y - centre.y, -d.x - centre.x ) - start;
		if ( sweep && turn < 0f )
		{
			turn += MathF.PI * 2f;
		}
		else if ( !sweep && turn > 0f )
		{
			turn -= MathF.PI * 2f;
		}

		var middle = (from + to) * 0.5f;
		for ( var k = 1; k < steps; k++ )
		{
			var a = start + (turn * k / steps);
			line.Add( middle + new Vector2( (centre.x + MathF.Cos( a )) * radii.x, (centre.y + MathF.Sin( a )) * radii.y ) );
		}

		line.Add( to );
	}
}
