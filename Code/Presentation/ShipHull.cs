namespace Schiffe.Presentation;

/// <summary>
/// The hull form of a surface ship (local space: +X bow, +Y port, +Z up, waterline at z = 0): a transom stern, a parallel body and a
/// raked, flared, sheered bow. Pure shape functions plus the mesh that follows them, so the damage geometry can sit on the same surface.
/// </summary>
internal sealed class ShipHull
{
	private const int Stations = 44;
	private const float BootTop = 48f;

	/// <summary>Hull length (the 0.86 share of its cells).</summary>
	public float L { get; init; }

	/// <summary>Beam at the deck.</summary>
	public float B { get; init; }

	/// <summary>Deck height above the waterline amidships.</summary>
	public float Freeboard { get; init; }

	/// <summary>Depth below the waterline.</summary>
	public float Draft { get; init; }

	/// <summary>Extra deck height at the bow (sheer), as a fraction of the freeboard.</summary>
	public float BowRise { get; init; } = 0.35f;

	/// <summary>Extra deck height at the stern, as a fraction of the freeboard.</summary>
	public float SternRise { get; init; } = 0.08f;

	/// <summary>How much wider the deck is than the waterline at the bow (0 straight, 0.25 strongly flared).</summary>
	public float BowFlare { get; init; } = 0.2f;

	/// <summary>Stern width relative to the beam.</summary>
	public float Transom { get; init; } = 0.72f;

	/// <summary>Where the bow taper starts (fraction of length from the stern).</summary>
	public float BowStart { get; init; } = 0.52f;

	/// <summary>Sharpness of the bow (higher = fuller shoulders, finer tip).</summary>
	public float BowPow { get; init; } = 1.7f;

	/// <summary>Share of the length the modelled stem leans over from the waterline to the deck (<see cref="ModelledSideY"/>).</summary>
	public float StemRake { get; init; } = 0.045f;

	/// <summary>Shape of the modelled stem: 1 straight, above 1 hollow (a clipper bow).</summary>
	public float StemCurve { get; init; } = 1f;

	/// <summary>Height of a raised forecastle (0: none): the deck steps up by it forward of <see cref="StepAt"/>.</summary>
	public float Step { get; init; }

	/// <summary>Where the forecastle ends (fraction of length from the stern).</summary>
	public float StepAt { get; init; }

	private const float StepRun = 0.002f; // as STEP_RUN in tools/blender/shipkit.py

	/// <summary>Fraction of the length.</summary>
	public float S( float x ) => Math.Clamp( (x + (L * 0.5f)) / L, 0f, 1f );

	private static float Smooth( float t ) => t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3f - (2f * t));

	/// <summary>Deck half-width at fraction <paramref name="s"/>.</summary>
	public float Half( float s )
	{
		var w = 1f;
		if ( s < 0.16f )
		{
			w = Transom + ((1f - Transom) * Smooth( s / 0.16f ));
		}
		else if ( s > BowStart )
		{
			var t = (s - BowStart) / (1f - BowStart);
			w = MathF.Max( 0.02f, 1f - MathF.Pow( MathF.Min( 1f, t ), BowPow ) );
		}

		return B * 0.5f * w;
	}

	/// <summary>Waterline half-width: the bow is raked (the stem meets the water 4.5 % of the length behind the deck tip) and flared.</summary>
	public float WlHalf( float s )
	{
		var b = Half( MathF.Min( 1f, s / 0.955f ) );
		var flare = 0.04f + (BowFlare * Smooth( (s - 0.4f) / 0.6f ));
		return b * (1f - flare);
	}

	/// <summary>Deck height at fraction <paramref name="s"/> (sheer line).</summary>
	public float Top( float s )
	{
		var bow = BowRise * MathF.Pow( Smooth( (s - 0.5f) / 0.5f ), 2f );
		var stern = SternRise * MathF.Pow( MathF.Max( 0f, 1f - (s / 0.25f) ), 2f );
		return (Freeboard * (1f + bow + stern) * (1f - (0.05f * MathF.Sin( MathF.PI * s )))) + (Step * Math.Clamp( (s - StepAt) / StepRun, 0f, 1f ));
	}

	/// <summary>Deck height at local <paramref name="x"/>.</summary>
	public float DeckZ( float x ) => Top( S( x ) );

	/// <summary>Deck half-width at local <paramref name="x"/>.</summary>
	public float DeckHalf( float x ) => Half( S( x ) );

	/// <summary>Half-beam of the hull side at height <paramref name="z"/> (flare).</summary>
	public float SideY( float x, float z )
	{
		var s = S( x );
		var top = Top( s );
		var ww = WlHalf( s );
		var w = Half( s );
		return z >= 0 ? ww + ((w - ww) * Math.Clamp( z / top, 0f, 1f )) : ww * 0.9f;
	}

	/// <summary>
	/// Half-beam of a modelled hull (<c>Hull.point</c> in tools/blender/shipkit.py): a raked stem, a hollow bow flare and a rounded stern on
	/// the same deck line and waterline.
	/// </summary>
	public float ModelledSideY( float x, float z )
	{
		var s = S( x );
		var t = Math.Clamp( z / Top( s ), 0f, 1f );
		var u = MathF.Min( 1f, s / (1f - StemRake + (StemRake * MathF.Pow( t, StemCurve ))) );
		var w = Half( u );
		if ( u < 0.05f )
		{
			var k = 1f - (u / 0.05f);
			w *= MathF.Max( 0.03f, MathF.Sqrt( MathF.Max( 0f, 1f - (k * k) ) ) );
		}

		var ww = 1f - (0.04f + (BowFlare * Smooth( (s - 0.4f) / 0.6f )));
		var hollow = 1f + (0.8f * Smooth( (u - 0.55f) / 0.4f ));
		return w * (ww + ((1f - ww) * MathF.Pow( t, hollow )));
	}

	/// <summary>Builds the hull skin, deck, rails and transom.</summary>
	public void Build( ShipMeshBuilder b )
	{
		const int ring = 10;
		var grid = new Vector3[Stations + 1, ring];
		var deck = new Vector3[Stations + 1, 3];
		var railL = new Vector3[Stations + 1, 2];
		var railR = new Vector3[Stations + 1, 2];
		for ( var i = 0; i <= Stations; i++ )
		{
			var s = i / (float)Stations;
			var x = (-L * 0.5f) + (s * L);
			var top = Top( s );
			var w = Half( s );
			var ww = WlHalf( s );
			float YAt( float z ) => ww + ((w - ww) * (z / top));
			var yb = YAt( BootTop );
			grid[i, 0] = new Vector3( x, w, top );
			grid[i, 1] = new Vector3( x, yb, BootTop );
			grid[i, 2] = new Vector3( x, ww, 0 );
			grid[i, 3] = new Vector3( x, ww * 0.9f, -Draft * 0.55f );
			grid[i, 4] = new Vector3( x, ww * 0.38f, -Draft );
			grid[i, 5] = new Vector3( x, -ww * 0.38f, -Draft );
			grid[i, 6] = new Vector3( x, -ww * 0.9f, -Draft * 0.55f );
			grid[i, 7] = new Vector3( x, -ww, 0 );
			grid[i, 8] = new Vector3( x, -yb, BootTop );
			grid[i, 9] = new Vector3( x, -w, top );

			deck[i, 0] = new Vector3( x, w, top );
			deck[i, 1] = new Vector3( x, 0, top + (Freeboard * 0.025f) );
			deck[i, 2] = new Vector3( x, -w, top );

			railL[i, 0] = new Vector3( x, w * 0.995f, top );
			railL[i, 1] = new Vector3( x, w * 0.97f, top + 26f );
			railR[i, 0] = new Vector3( x, -w * 0.995f, top );
			railR[i, 1] = new Vector3( x, -w * 0.97f, top + 26f );
		}

		Vector3 Axis( int i ) => new( grid[i, 0].x, 0, -Draft * 0.4f );
		b.Skin( grid, j => j is 0 or 8 ? ShipPart.Hull : ShipPart.Boot, Axis );
		b.Skin( deck, _ => ShipPart.Deck, i => new Vector3( grid[i, 0].x, 0, -Draft ) );
		b.Skin( railL, _ => ShipPart.Hull, i => new Vector3( grid[i, 0].x, 0, grid[i, 0].z ) );
		b.Skin( railR, _ => ShipPart.Hull, i => new Vector3( grid[i, 0].x, 0, grid[i, 0].z ) );

		// Transom: a flat fan over the first ring.
		var centre = new Vector3( grid[0, 0].x, 0, -Draft * 0.3f );
		for ( var j = 0; j < ring - 1; j++ )
		{
			b.Tri( j is 0 or 8 ? ShipPart.Hull : ShipPart.Boot, grid[0, j], grid[0, j + 1], centre, new Vector3( 0, 0, 0 ) );
		}

		b.Tri( ShipPart.Hull, grid[0, ring - 1], grid[0, 0], centre, new Vector3( 0, 0, 0 ) );
	}
}
