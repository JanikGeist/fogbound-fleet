namespace Schiffe.Presentation;

/// <summary>
/// A small picture that polygons are filled into with smooth edges: exact coverage along a line, four lines per pixel. Pattern coordinates
/// run from 0 to 1 across and down the picture, <c>y</c> down.
/// </summary>
internal sealed class FlagRaster
{
	private const int Lines = 4;

	private readonly int _w;
	private readonly int _h;
	private readonly Vector3[] _pixels;
	private readonly float[] _cover;
	private readonly List<(float X, int Turn)>[] _crossings;

	/// <summary>A picture in one colour.</summary>
	public FlagRaster( int width, int height, Vector3 colour )
	{
		(_w, _h) = (width, height);
		_pixels = new Vector3[width * height];
		System.Array.Fill( _pixels, colour );
		_cover = new float[width + 1];
		_crossings = new List<(float, int)>[height * Lines];
	}

	/// <summary>Fills a rectangle between two corners.</summary>
	public void Rect( Vector3 colour, float x0, float y0, float x1, float y1 ) => Poly( colour, (x0, y0), (x1, y0), (x1, y1), (x0, y1) );

	/// <summary>Fills a polygon.</summary>
	public void Poly( Vector3 colour, params (float X, float Y)[] points ) =>
		Fill( new[] { points.Select( p => new Vector2( p.X, p.Y ) ).ToArray() }, false, colour, 0, 0, _w, _h );

	/// <summary>Draws a straight line, its width in picture heights.</summary>
	public void Line( Vector3 colour, float width, float x0, float y0, float x1, float y1 )
	{
		var (a, b) = (new Vector2( x0 * _w, y0 * _h ), new Vector2( x1 * _w, y1 * _h ));
		var along = (b - a).Normal * (width * _h * 0.5f);
		var side = new Vector2( -along.y, along.x );
		Fill( new[] { new[] { a + side, b + side, b - side, a - side } }, false, colour, 0, 0, 1, 1 );
	}

	/// <summary>Draws an emblem of <see cref="FlagEmblems"/> (100 units across) around a point, both in pixels.</summary>
	public void Emblem( string id, float x, float y, float scale, Vector3 colour )
	{
		foreach ( var shape in FlagEmblems.Shapes( id ) )
		{
			Fill( shape.Contours, shape.EvenOdd, colour, x, y, scale, scale );
		}
	}

	private void Fill( IReadOnlyList<Vector2[]> contours, bool evenOdd, Vector3 colour, float offsetX, float offsetY, float scaleX, float scaleY )
	{
		var (first, last) = (_crossings.Length, -1);
		foreach ( var c in contours )
		{
			for ( var i = 0; i < c.Length; i++ )
			{
				var a = new Vector2( offsetX + (c[i].x * scaleX), offsetY + (c[i].y * scaleY) );
				var next = c[(i + 1) % c.Length];
				var b = new Vector2( offsetX + (next.x * scaleX), offsetY + (next.y * scaleY) );
				var turn = 1;
				if ( a.y > b.y )
				{
					(a, b, turn) = (b, a, -1);
				}

				// The sample lines lie at (n + 0.5) / Lines.
				var from = System.Math.Max( 0, (int)MathF.Ceiling( (a.y * Lines) - 0.5f ) );
				var to = System.Math.Min( _crossings.Length - 1, (int)MathF.Ceiling( (b.y * Lines) - 0.5f ) - 1 );
				if ( from > to )
				{
					continue;
				}

				var slope = (b.x - a.x) / (b.y - a.y);
				for ( var n = from; n <= to; n++ )
				{
					(_crossings[n] ??= new()).Add( (a.x + ((((n + 0.5f) / Lines) - a.y) * slope), turn) );
				}

				(first, last) = (System.Math.Min( first, from ), System.Math.Max( last, to ));
			}
		}

		for ( var y = first / Lines; y <= last / Lines && last >= 0; y++ )
		{
			var (left, right) = (_w, -1);
			for ( var n = y * Lines; n < (y + 1) * Lines; n++ )
			{
				if ( _crossings[n] is not { Count: > 0 } line )
				{
					continue;
				}

				line.Sort( static ( p, q ) => p.X.CompareTo( q.X ) );
				var winding = 0;
				for ( var i = 0; i < line.Count - 1; i++ )
				{
					winding += line[i].Turn;
					if ( evenOdd ? (i & 1) == 0 : winding != 0 )
					{
						Span( line[i].X, line[i + 1].X, ref left, ref right );
					}
				}

				line.Clear();
			}

			for ( var x = left; x <= right; x++ )
			{
				var k = MathF.Min( 1f, _cover[x] );
				_cover[x] = 0f;
				var p = (y * _w) + x;
				_pixels[p] += (colour - _pixels[p]) * k;
			}
		}
	}

	private void Span( float x0, float x1, ref int left, ref int right )
	{
		(x0, x1) = (System.Math.Clamp( x0, 0f, _w ), System.Math.Clamp( x1, 0f, _w ));
		if ( x1 <= x0 )
		{
			return;
		}

		var (a, b) = ((int)x0, System.Math.Min( _w - 1, (int)x1 ));
		(left, right) = (System.Math.Min( left, a ), System.Math.Max( right, b ));
		for ( var x = a; x <= b; x++ )
		{
			_cover[x] += (MathF.Min( x1, x + 1 ) - MathF.Max( x0, x )) / Lines;
		}
	}

	/// <summary>The picture as a texture with mips; the red of <paramref name="mask"/> is how solid it is, null means everywhere.</summary>
	public Texture ToTexture( FlagRaster mask, string name )
	{
		var data = new byte[_w * _h * 4];
		for ( var i = 0; i < _pixels.Length; i++ )
		{
			var p = _pixels[i];
			data[i * 4] = Byte( p.x );
			data[(i * 4) + 1] = Byte( p.y );
			data[(i * 4) + 2] = Byte( p.z );
			data[(i * 4) + 3] = mask is null ? (byte)255 : Byte( mask._pixels[i].x );
		}

		return Texture.Create( _w, _h, ImageFormat.RGBA8888 ).WithMips().WithData( data ).WithName( name ).Finish();
	}

	private static byte Byte( float v ) => (byte)System.Math.Clamp( (v * 255f) + 0.5f, 0f, 255f );
}
