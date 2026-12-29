using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// The camouflage patterns of <c>shaders/ship_paint.shader</c> on the CPU, for the menu's swatches: the same maths, without the soft
/// edges. A change to a pattern goes into both.
/// </summary>
public static class CamoMath
{
	private static readonly Dictionary<(string, ShipPaint), Texture> Swatches = new();

	/// <summary>The seed that gives each ship class its own layout.</summary>
	public static float Seed( string classId ) => classId.Sum( ch => ch ) % 17;

	/// <summary>Half the beam per class (<see cref="ClassIndex"/>), in half ship lengths.</summary>
	private static readonly float[] Beam = { 0.194f, 0.195f, 0.125f, 0.052f, 0.113f, 0.124f, 0.114f };

	/// <summary>Height of the deck edge per class, in half ship lengths.</summary>
	private static readonly float[] DeckEdge = { 0.17f, 0.092f, 0.088f, 0.035f, 0.08f, 0.08f, 0.085f };

	/// <summary>How far some patterns are moved along the ship, per class.</summary>
	private static readonly float[] Shift = { 0f, 0.02f, -0.02f, 0.03f, -0.03f, -0.01f, 0.01f };

	/// <summary>Wildfire: how far each heat reaches from amidships.</summary>
	private static readonly float[] Heat = { 0.36f, 0.28f, 0.205f, 0.135f, 0.065f };

	/// <summary>Echo Sounder: the frigate's sonar dome along the ship, and the contacts (along the ship, across it in half beams).</summary>
	private const float Dome = 0.783f;
	private static readonly Vector2[] Blips = { new( 0.53f, 0.78f ), new( 0.63f, -0.76f ), new( 0.92f, 0.1f ), new( 0.13f, -0.4f ) };

	/// <summary>Panel layouts, eight per class: start, lean, paint, height of the split (-1: none), its slope, paint below it.</summary>
	private static readonly float[][] Panels =
	{
		new[] { -1f, 0f, 2f, -1f, 0f, 2f },
		new[] { 0.12f, 0.9f, 1f, 0.55f, 2f, 0f },
		new[] { 0.29f, -1f, 0f, -1f, 0f, 0f },
		new[] { 0.41f, 0.7f, 2f, 0.5f, -2f, 1f },
		new[] { 0.56f, -0.6f, 1f, -1f, 0f, 1f },
		new[] { 0.67f, 1f, 0f, 0.6f, 3f, 2f },
		new[] { 0.81f, -0.8f, 2f, -1f, 0f, 2f },
		new[] { 0.92f, 0.6f, 1f, -1f, 0f, 1f },
		new[] { -1f, 0f, 1f, -1f, 0f, 1f },
		new[] { 0.09f, -0.9f, 0f, -1f, 0f, 0f },
		new[] { 0.21f, 0.7f, 2f, 0.7f, -2f, 1f },
		new[] { 0.37f, -0.8f, 1f, -1f, 0f, 1f },
		new[] { 0.49f, 1f, 0f, 0.5f, 2f, 2f },
		new[] { 0.63f, -0.7f, 2f, -1f, 0f, 2f },
		new[] { 0.75f, 0.8f, 1f, 0.6f, -2f, 0f },
		new[] { 0.89f, -0.9f, 0f, -1f, 0f, 0f },
		new[] { -1f, 0f, 0f, -1f, 0f, 0f },
		new[] { 0.11f, 0.8f, 2f, -1f, 0f, 2f },
		new[] { 0.22f, -0.9f, 1f, 0.5f, 1f, 0f },
		new[] { 0.4f, 0.9f, 2f, -1f, 0f, 2f },
		new[] { 0.5f, -0.7f, 0f, 0.6f, -2f, 1f },
		new[] { 0.65f, 0.9f, 1f, -1f, 0f, 1f },
		new[] { 0.78f, -0.8f, 2f, 0.5f, 2f, 0f },
		new[] { 0.92f, 0.6f, 0f, -1f, 0f, 0f },
		new[] { -1f, 0f, 2f, -1f, 0f, 2f },
		new[] { 0.1f, -0.8f, 1f, -1f, 0f, 1f },
		new[] { 0.25f, 0.9f, 0f, 0.6f, 2f, 1f },
		new[] { 0.42f, -0.9f, 2f, -1f, 0f, 2f },
		new[] { 0.54f, 0.6f, 1f, 0.5f, -1f, 2f },
		new[] { 0.7f, -1f, 0f, -1f, 0f, 0f },
		new[] { 0.83f, 0.8f, 1f, -1f, 0f, 1f },
		new[] { 9f, 0f, 0f, -1f, 0f, 0f },
		new[] { -1f, 0f, 1f, -1f, 0f, 1f },
		new[] { 0.14f, 1f, 2f, 0.6f, -2f, 0f },
		new[] { 0.3f, -0.7f, 0f, -1f, 0f, 0f },
		new[] { 0.44f, 0.9f, 1f, -1f, 0f, 1f },
		new[] { 0.57f, -0.9f, 2f, 0.5f, 2f, 1f },
		new[] { 0.72f, 0.7f, 0f, -1f, 0f, 0f },
		new[] { 0.85f, -0.8f, 1f, -1f, 0f, 1f },
		new[] { 9f, 0f, 0f, -1f, 0f, 0f },
		new[] { -1f, 0f, 2f, -1f, 0f, 2f },
		new[] { 0.1f, 0.9f, 1f, -1f, 0f, 1f },
		new[] { 0.24f, -0.8f, 0f, 0.6f, -2f, 2f },
		new[] { 0.38f, 0.8f, 1f, -1f, 0f, 1f },
		new[] { 0.51f, -1f, 2f, 0.5f, 2f, 0f },
		new[] { 0.64f, 0.8f, 0f, -1f, 0f, 0f },
		new[] { 0.77f, -0.7f, 1f, 0.6f, -2f, 2f },
		new[] { 0.9f, 0.7f, 2f, -1f, 0f, 2f },
		new[] { -1f, 0f, 0f, -1f, 0f, 0f },
		new[] { 0.13f, -0.9f, 1f, -1f, 0f, 1f },
		new[] { 0.28f, 0.8f, 2f, 0.5f, 2f, 0f },
		new[] { 0.43f, -0.8f, 0f, -1f, 0f, 0f },
		new[] { 0.56f, 0.9f, 1f, 0.6f, -2f, 2f },
		new[] { 0.71f, -0.8f, 2f, -1f, 0f, 2f },
		new[] { 0.86f, 0.7f, 0f, -1f, 0f, 0f },
		new[] { 9f, 0f, 0f, -1f, 0f, 0f },
	};

	/// <summary>Sawtooth: start, end, height.</summary>
	private static readonly float[][] Teeth =
	{
		new[] { 0f, 0.15f, 0.75f },
		new[] { 0.11f, 0.35f, 1f },
		new[] { 0.31f, 0.45f, 0.6f },
		new[] { 0.42f, 0.68f, 1.05f },
		new[] { 0.64f, 0.77f, 0.62f },
		new[] { 0.73f, 0.93f, 0.95f },
	};

	/// <summary>Swell: start of a band, paint.</summary>
	private static readonly float[][] Bands =
	{
		new[] { 0.04f, 1f },
		new[] { 0.12f, 2f },
		new[] { 0.145f, 0f },
		new[] { 0.27f, 1f },
		new[] { 0.4f, 2f },
		new[] { 0.425f, 0f },
		new[] { 0.56f, 1f },
		new[] { 0.66f, 2f },
		new[] { 0.685f, 0f },
		new[] { 0.8f, 1f },
		new[] { 0.91f, 2f },
		new[] { 0.93f, 0f },
	};

	/// <summary>Night Convoy: start of a band, paint.</summary>
	private static readonly float[][] Arcs =
	{
		new[] { 0.06f, 1f },
		new[] { 0.2f, 2f },
		new[] { 0.222f, 1f },
		new[] { 0.31f, 0f },
		new[] { 0.47f, 2f },
		new[] { 0.51f, 0f },
		new[] { 0.53f, 2f },
		new[] { 0.542f, 1f },
		new[] { 0.7f, 0f },
		new[] { 0.81f, 2f },
		new[] { 0.832f, 0f },
		new[] { 0.9f, 1f },
	};

	/// <summary>Regatta: start, lean, stripe direction, stripes per ship length, share of dark, second paint.</summary>
	private static readonly float[][] Stripes =
	{
		new[] { -1f, 0f, 0.9f, 15f, 0.5f, 0f },
		new[] { 0.17f, -1f, -1.1f, 17f, 0.5f, 0f },
		new[] { 0.33f, 1f, 0.35f, 11f, 0.55f, 2f },
		new[] { 0.46f, -0.8f, -0.9f, 19f, 0.45f, 0f },
		new[] { 0.6f, 0.9f, 1.3f, 14f, 0.5f, 2f },
		new[] { 0.74f, -1f, -0.5f, 17f, 0.5f, 0f },
		new[] { 0.87f, 0.9f, 1f, 14f, 0.55f, 0f },
	};

	/// <summary>A class's place in <see cref="Camouflages.ShipClasses"/>, which picks its layout of the shop's patterns.</summary>
	public static int ClassIndex( string classId )
	{
		for ( var i = 0; i < Camouflages.ShipClasses.Count; i++ )
		{
			if ( Camouflages.ShipClasses[i] == classId )
			{
				return i;
			}
		}

		return 0;
	}

	/// <summary>The swatch of a paint if it has been drawn already.</summary>
	public static bool TryGetSwatch( string classId, ShipPaint paint, out Texture swatch ) =>
		Swatches.TryGetValue( (classId, paint), out swatch ) && swatch.IsValid();

	/// <summary>
	/// A sample of a paint as the class wears it (cached). A free one shows the pattern amidships; one from the shop shows the whole ship
	/// unfolded, the deck above the hull side, because many of those paint the two differently.
	/// </summary>
	public static Texture Swatch( string classId, ShipPaint paint )
	{
		if ( TryGetSwatch( classId, paint, out var cached ) )
		{
			return cached;
		}

		var pixels = Schiffe.Core.Progress.ShopCatalogue.Needed( paint.Camo, paint.Colour ).Any() ? Unfolded( classId, paint ) : Amidships( classId, paint );
		var fine = pixels.Length / (SwatchWidth * SwatchHeight * 4) > 1 ? 2 : 1;
		var texture = Texture.Create( SwatchWidth * fine, SwatchHeight * fine, ImageFormat.RGBA8888 ).WithData( pixels ).WithName( $"camo_{classId}_{paint.Camo}_{paint.Colour}" ).Finish();
		return Swatches[(classId, paint)] = texture;
	}

	private const int SwatchWidth = 160;
	private const int SwatchHeight = 88;
	private const float SwatchGain = 1.2f; // the ship is seen in sunlight, the swatch on a dark panel

	private static byte[] Amidships( string classId, ShipPaint paint )
	{
		const float span = 0.4f; // ship lengths across
		var livery = ShipLivery.ForPaint( paint );
		var paints = new[] { livery.Hull, livery.Camo.A, livery.Camo.B };
		var seed = Seed( classId );
		var data = new byte[SwatchWidth * SwatchHeight * 4];
		for ( var y = 0; y < SwatchHeight; y++ )
		{
			for ( var x = 0; x < SwatchWidth; x++ )
			{
				Put( data, x, y, paints[PaintAt( livery.Camo.Pattern, 0.3f + ((float)x / SwatchWidth * span), 0.2f + ((float)y / SwatchWidth * span), seed )] );
			}
		}

		return data;
	}

	private static byte[] Unfolded( string classId, ShipPaint paint )
	{
		var livery = ShipLivery.ForPaint( paint );
		var fine = livery.Camo.Pattern < CamoPattern.Tiger ? 1 : 2; // the newer patterns have thin lines
		var (width, height, deckRows, bootRows) = (SwatchWidth * fine, SwatchHeight * fine, 50 * fine, 6 * fine);
		var c = ClassIndex( classId );
		var seed = Seed( classId );
		var data = new byte[width * height * 4];
		for ( var y = 0; y < height; y++ )
		{
			var deck = y < deckRows;
			var part = deck ? ShipPart.Deck : ShipPart.Hull;
			var own = livery.Of( part );
			var (a, b) = livery.CamoOf( part );
			var rich = livery.Camo.Pattern < CamoPattern.Tiger ? null : new[] { Linear( own ), Linear( a ), Linear( b ), Linear( livery.Camo.C ), Linear( livery.Camo.D ) };
			for ( var x = 0; x < width; x++ )
			{
				if ( y >= height - bootRows )
				{
					Put( data, x, y, livery.Boot, width );
					continue;
				}

				var sum = new Vector3();
				for ( var s = 0; s < 4; s += rich is null ? 1 : 3 ) // the finer picture needs only two opposite corners
				{
					var along = (x + (s % 2 * 0.5f) + 0.25f) / width;
					var down = y + (s / 2 * 0.5f) + 0.25f;
					var skin = deck
						? 0.25f - (Beam[c] * (0.5f - (down / deckRows)))
						: 0.75f - (DeckEdge[c] * 0.5f * (1f - ((down - deckRows) / (height - bootRows - deckRows))));
					if ( rich is not null )
					{
						sum += Rich( livery.Camo.Pattern, along, skin, c, rich, 0.002f ) * 0.5f;
						continue;
					}

					var hit = livery.Camo.Pattern >= CamoPattern.Cliffs ? Cover( livery.Camo.Pattern, along, skin, c, ShipCamo.PartIndex( part ) ) : PaintAt( livery.Camo.Pattern, along, skin, seed );
					var colour = hit == 1 ? a : hit == 2 ? b : own;
					sum += new Vector3( colour.r, colour.g, colour.b ) * 0.25f;
				}

				if ( rich is not null )
				{
					sum = new Vector3( Gamma( sum.x ), Gamma( sum.y ), Gamma( sum.z ) );
				}

				var light = y >= deckRows && y < deckRows + fine ? 0.6f : 1f; // the deck edge
				Put( data, x, y, new Color( sum.x * light, sum.y * light, sum.z * light ), width );
			}
		}

		return data;
	}

	private static void Put( byte[] data, int x, int y, Color c, int width = SwatchWidth )
	{
		var i = ((y * width) + x) * 4;
		data[i] = (byte)MathF.Min( 255f, c.r * SwatchGain * 255f );
		data[i + 1] = (byte)MathF.Min( 255f, c.g * SwatchGain * 255f );
		data[i + 2] = (byte)MathF.Min( 255f, c.b * SwatchGain * 255f );
		data[i + 3] = 255;
	}

	/// <summary>Which paint covers a point of the skin (in ship lengths): 0 the part's own colour, 1 camouflage paint A, 2 paint B.</summary>
	private static int PaintAt( CamoPattern pattern, float x, float y, float seed )
	{
		switch ( pattern )
		{
			case CamoPattern.Splinter:
			{
				var qx = (x * 11f) + (y * 8f) + (seed * 7.3f);
				var qy = (y * 20f) - (x * 4f) + (seed * 7.3f);
				var best = 9f;
				var (idX, idY) = (0f, 0f);
				for ( var j = -1; j <= 1; j++ )
				{
					for ( var i = -1; i <= 1; i++ )
					{
						var (cx, cy) = (MathF.Floor( qx ) + i, MathF.Floor( qy ) + j);
						var r = Hash( cx, cy );
						var (dx, dy) = (cx + 0.15f + (0.7f * r.x) - qx, cy + 0.15f + (0.7f * r.y) - qy);
						var d = (dx * dx) + (dy * dy);
						if ( d < best )
						{
							best = d;
							(idX, idY) = (cx, cy);
						}
					}
				}

				var pick = Hash( idX + 17f, idY + 17f ).x;
				return pick < 0.4f ? 1 : pick > 0.72f ? 2 : 0;
			}

			case CamoPattern.Dazzle:
			{
				var fold = MathF.Abs( (Frac( ((x * 3.2f) + (seed * 3.1f)) * 0.5f ) * 2f) - 1f );
				var s = Frac( (fold * 2.6f) + (y * 9f) );
				return s < 0.42f ? 1 : s is > 0.66f and < 0.86f ? 2 : 0;
			}

			case CamoPattern.Patches:
			{
				var qx = (x * 13f) + (seed * 11.7f);
				var qy = (y * 20f) + (seed * 11.7f);
				if ( (Noise( qx, qy ) * 0.72f) + (Noise( (qx * 2.3f) + 5f, (qy * 2.3f) + 5f ) * 0.28f) > 0.51f )
				{
					return 1;
				}

				return (Noise( (qx * 0.9f) + 31f, (qy * 0.9f) + 31f ) * 0.72f) + (Noise( (qx * 2.1f) + 47f, (qy * 2.1f) + 47f ) * 0.28f) > 0.57f ? 2 : 0;
			}

			default:
				return 0;
		}
	}

	private static float Kink( float n, float at ) => MathF.Max( 0f, MathF.Min( (1f + n) / (1f + at), (1f - n) / (1f - at) ) );

	private static int Panel( int layout, float x, bool top, float n, float h, int c, float lean )
	{
		var hit = 0;
		for ( var i = 0; i < 8; i++ )
		{
			var a = Panels[(layout * 8) + i];
			var r = top ? DeckEdge[c] + (Beam[c] * Kink( n, i % 2 != 0 ? 0.4f : -0.35f )) : h;
			if ( x > a[0] + (a[1] * lean * r) )
			{
				hit = i;
			}
		}

		var q = Panels[(layout * 8) + hit];
		return (int)(q[3] >= 0f && !top && h / DeckEdge[c] < q[3] + (q[4] * (x - q[0])) ? q[5] : q[2]);
	}

	/// <summary>
	/// The shop's patterns; every step is explained at <c>Cover</c> in the shader. A swatch shows only hull and deck, so the newer patterns
	/// leave out what they paint on bridge, funnels and turrets.
	/// </summary>
	private static int Cover( CamoPattern pattern, float x, float y, int c, int part )
	{
		var (beam, edge, shift) = (Beam[c], DeckEdge[c], Shift[c]);
		var top = y < 0.42f;
		var v = (0.25f - y) * 2f;
		var h = (0.75f - y) * 2f;
		var m = MathF.Max( 0f, 1f - (MathF.Abs( v ) / beam) );
		var r = top ? edge + (beam * m) : h;
		var t = h / edge;
		var q = r / (edge + beam);
		var sway = top ? v * (1f - (MathF.Abs( v ) / beam)) * 0.9f : 0f;
		var n = top ? v / beam : 0f;
		switch ( pattern )
		{
			case CamoPattern.Cliffs:
				return Panel( c, x, top, n, h, c, 0.7f );

			case CamoPattern.PackIce:
				return Panel( (c + 2) % 5, x, top, n, h, c, 0.8f );

			case CamoPattern.Horizon:
			{
				if ( top )
				{
					return part != 3 ? 0 : m < 0.2f ? 1 : x > 0.9f - (0.1f * m) || x < 0.05f + (0.06f * m) ? 2 : 0;
				}

				var bow = x < 0.9f ? MathF.Pow( MathF.Max( 0f, (x - 0.74f) / 0.16f ), 1.7f ) : MathF.Max( 0f, 1f - ((x - 0.9f) / 0.045f) );
				var stern = x < 0.12f ? 0.5f * MathF.Max( 0f, 1f - (x / 0.12f) ) : 0f;
				return part == 1 ? (t < bow * 0.85f || t < stern ? 2 : t < 0.68f ? 1 : 0) : t > 1.55f ? 2 : 0;
			}

			case CamoPattern.Sawtooth:
			{
				var height = top ? (edge + (beam * Kink( n, 0.25f ))) / (edge + beam) : q;
				var paint = 0;
				foreach ( var tooth in Teeth )
				{
					var (a, e) = (tooth[0] + shift, tooth[1] + shift);
					if ( x <= a - 0.035f || x >= e )
					{
						continue;
					}

					var u = (x - a) / (e - a);
					var tip = (u < 0.86f ? u / 0.86f : (1f - u) / 0.14f) * tooth[2];
					if ( u > 0f && height < tip )
					{
						return 1;
					}

					if ( u < 0.86f && height < tip + 0.13f )
					{
						paint = 2;
					}
				}

				return paint;
			}

			case CamoPattern.Swell:
				return Curve( Bands, x + sway - shift + (0.55f * r), q, 0.022f );

			case CamoPattern.NightConvoy:
				return Curve( Arcs, x + (sway * 1.4f) - shift + 0.06f - (0.75f * r), q, 0.04f );

			case CamoPattern.Skerries:
			{
				var (sx, sy) = ((x * 8f) + (c * 5.3f), ((top ? edge + beam - (v * 0.999f) : h) * 13f) + (c * 2.1f));
				var wx = Noise( (sx * 1.7f) + 9f, sy * 1.7f ) * 0.9f;
				var wy = Noise( sx * 1.7f, (sy * 1.7f) + 17f ) * 0.9f;
				if ( (Noise( sx + wx, sy + wy ) * 0.8f) + (Noise( (sx * 2.7f) + wx, (sy * 2.7f) + wy ) * 0.2f) > 0.545f )
				{
					return 1;
				}

				return Noise( (sx * 1.1f) + 40f + wy, (sy * 1.1f) + 3f + wx ) > 0.63f ? 2 : 0;
			}

			case CamoPattern.Regatta:
			{
				var hit = 0;
				for ( var i = 0; i < Stripes.Length; i++ )
				{
					var at = top ? edge + (beam * Kink( n, i % 2 != 0 ? 0.4f : -0.35f )) : h;
					if ( x + shift > Stripes[i][0] + (Stripes[i][1] * 0.8f * at) )
					{
						hit = i;
					}
				}

				var s = Stripes[hit];
				var up = top ? edge + (beam * Kink( n, s[2] > 0f ? 0.3f : -0.3f )) : h;
				return Frac( (x + shift + (s[2] * up)) * s[3] ) < s[4] ? 1 : (int)s[5];
			}

			case CamoPattern.FleetReview:
			{
				if ( part == 1 && !top )
				{
					return t is > 0.54f and < 0.8f ? 1 : 0;
				}

				var s = (x + (MathF.Abs( v ) * 0.7f) - 0.86f) * 24f;
				return part == 3 && x > 0.8f && s is > 0f and < 3f && Frac( s ) < 0.55f ? 1 : 0;
			}

			case CamoPattern.PhantomDeck:
			{
				if ( !top )
				{
					return Panel( 4, x, top, n, h, c, 0.7f );
				}

				var dx = x - 0.47f;
				var z = MathF.Abs( (v / beam) - (dx * 1.05f) + 0.02f );
				var u = dx / 0.36f;
				var w = 0.36f * MathF.Pow( MathF.Max( 0f, 1f - MathF.Pow( MathF.Abs( u ), u > 0f ? 2f : 3.5f ) ), 0.75f );
				if ( w > 0f && z < w )
				{
					bool At( float along, float length, float across ) => MathF.Abs( dx - along ) < length && z < across;
					return z > w - 0.05f || At( 0.21f, 0.028f, 0.13f ) || At( 0.135f, 0.024f, 0.13f ) || At( -0.2f, 0.03f, 0.13f ) || At( 0.02f, 0.055f, 0.16f )
						|| At( -0.09f, 0.022f, 0.1f ) || At( 0.245f, 0.03f, 0.03f ) || At( -0.245f, 0.035f, 0.03f ) ? 2 : 1;
				}

				return m < 0.1f && Frac( x * 14f ) < 0.5f ? 1 : 0;
			}

			case CamoPattern.Barracuda:
			{
				var j = MathF.Abs( Frac( (x * 15f) + (0.35f * MathF.Sin( x * 31f )) ) - 0.5f ) * 2f;
				if ( !top && part == 1 && t < 0.45f + (0.18f * MathF.Sin( x * 40f )) )
				{
					return 2;
				}

				if ( top && part == 1 && m < 0.42f )
				{
					return j < 0.12f ? 1 : 2;
				}

				var bar = top ? 0.45f + (0.55f * m) : Math.Clamp( 0.55f + (t * 0.12f), 0f, 1f );
				return j < 0.44f * bar || (top && part == 3 && x > 0.93f) ? 1 : 0;
			}

			case CamoPattern.Spearhead:
			{
				if ( top )
				{
					return (x - (1.05f * (beam - MathF.Abs( v )))) switch
					{
						> 0.83f => 1,
						> 0.8f => 0,
						> 0.755f => 2,
						> 0.725f => 0,
						> 0.6f => 1,
						> 0.585f => 0,
						> 0.555f => 2,
						> 0.04f and < 0.1f => 1,
						> -0.01f and < 0.02f => 2,
						_ => 0,
					};
				}

				var line = (x - 0.1f) * 1.5f;
				return t < line - 0.34f ? 1 : t < line - 0.12f && t > line - 0.26f ? 2 : 0;
			}

			case CamoPattern.Jubilee:
				if ( part == 1 )
				{
					var s = (x - 0.8f) / 0.17f;
					var scroll = s is > 0f and < 1f && MathF.Abs( t - 0.6f - (0.1f * MathF.Sin( s * 9.4f )) ) < (0.085f * (1f - s)) + 0.012f;
					return top ? 0 : t is > 0.8f and < 0.9f || scroll ? 1 : t is > 0.3f and < 0.4f ? 2 : 0;
				}

				return part != 3 ? 0 : m < 0.07f ? 2 : m is > 0.07f and < 0.12f ? 1 : 0;

			case CamoPattern.Orca:
			{
				var up = top ? edge + beam - MathF.Abs( v ) : h;
				var off = up - edge - (beam * 0.42f);
				if ( new Vector2( (((x - 0.8f) * 2f) - (off * 1.2f)) / 0.115f, off / 0.0165f ).Length < 1f )
				{
					return 1;
				}

				if ( up > edge + (beam * 0.35f) && ((x - 0.37f) * 2f) + (MathF.Abs( v ) * 2.2f) is > -0.17f and < 0f )
				{
					return 2;
				}

				var lobe = (x - 0.27f - (up * 0.8f)) / 0.045f;
				var chin = Math.Clamp( (x - 0.84f) / 0.11f, 0f, 1f );
				return up < edge * (0.62f + (0.1f * MathF.Sin( x * 9f )) + (1.1f * MathF.Exp( -lobe * lobe )) + (0.5f * chin * chin * (3f - (2f * chin)))) ? 1 : 0;
			}

			case CamoPattern.Koi:
			{
				var (sx, sy) = ((x * 6.8f) + (c * 7.3f) + (c == 5 ? 60.6f : c == 6 ? 136.1f : 0.6f), ((top ? edge + beam - v : h) * 4.3f) + (c * 3.1f));
				var (wx, wy) = (Noise( (sx * 1.5f) + 9f, (sy * 1.5f) + 9f ) * 0.8f, Noise( (sx * 1.5f) + 3f, (sy * 1.5f) + 31f ) * 0.8f);
				if ( (Noise( (sx * 1.5f) + 50f + (wx * 1.3f), (sy * 1.5f) + 7f + (wy * 1.3f) ) * 0.88f) + (Noise( (sx * 5f) + 5f, (sy * 5f) + 70f ) * 0.12f) > 0.7f )
				{
					return 2;
				}

				return (Noise( (sx * 0.9f) + wx, (sy * 0.9f) + wy ) * 0.86f) + (Noise( (sx * 3.1f) + wx, (sy * 3.1f) + wy ) * 0.14f) > 0.55f ? 1 : 0;
			}

			case CamoPattern.Kintsugi:
			{
				var s = new Vector2( (x * 10.4f) + (c * 4.7f), ((top ? edge + beam - v : h) * 6.4f) + 1.3f );
				s += new Vector2( Noise( s.x * 1.3f, s.y * 1.3f ) - 0.5f, Noise( (s.x * 1.3f) + 40f, (s.y * 1.3f) + 40f ) - 0.5f ) * 0.55f;
				var (d1, d2) = (9f, 9f);
				Vector2 near = default, next = default, id = default;
				for ( var j = -1; j <= 1; j++ )
				{
					for ( var i = -1; i <= 1; i++ )
					{
						var g = new Vector2( MathF.Floor( s.x ) + i, MathF.Floor( s.y ) + j );
						var to = g + new Vector2( 0.1f, 0.1f ) + (Hash( g.x, g.y ) * 0.8f) - s;
						var d = to.LengthSquared;
						if ( d < d1 )
						{
							(d2, next, d1, near, id) = (d1, near, d, to, g);
						}
						else if ( d < d2 )
						{
							(d2, next) = (d, to);
						}
					}
				}

				if ( Vector2.Dot( (near + next) * 0.5f, (next - near).Normal ) < 0.022f + (0.036f * Noise( (s.x * 2.3f) + 11f, (s.y * 2.3f) + 11f )) )
				{
					return 1;
				}

				return Hash( id.x + 23f, id.y + 23f ).x > 0.74f ? 2 : 0;
			}

			case CamoPattern.Woodcut:
			{
				if ( part == 1 && top )
				{
					return 1;
				}

				var size = c is 3 or 4 ? 0.034f : 0.052f;
				var along = x * 2f;
				var up = top ? beam - MathF.Abs( v ) : h;
				var z = Frac( (x * (c is <= 1 or 5 ? 4f : 5f)) + 0.1f );
				var wave = z < 0.72f ? MathF.Pow( z / 0.72f, 1.6f ) : MathF.Pow( (1f - z) / 0.28f, 0.8f );
				var crest = top ? beam * (0.16f + (0.62f * wave)) : edge * ((c is 4 or 6 ? 0.72f : 0.56f) + (0.62f * wave));
				if ( up > crest )
				{
					return 0;
				}

				if ( up > crest - 0.01f - (0.016f * MathF.Abs( MathF.Sin( along * 46f ) ) * wave) )
				{
					return 2;
				}

				var row = MathF.Floor( up / (size * 0.5f) );
				for ( var i = -1; i <= 2; i++ )
				{
					var line = row - 1f + i;
					var off = (line - (2f * MathF.Floor( line * 0.5f ))) * size;
					var at = (MathF.Floor( ((along - off) / (2f * size)) + 0.5f ) * 2f * size) + off;
					var d = new Vector2( along - at, up - (line * size * 0.5f) ).Length / size;
					if ( d < 1f )
					{
						return d > 0.86f ? 2 : d > 0.58f ? 1 : d > 0.44f ? 2 : 1;
					}
				}

				return 1;
			}

			case CamoPattern.GrandSaloon:
			{
				if ( part == 3 )
				{
					var ray = new Vector2( MathF.Max( x - (c == 0 ? 0.74f : 0.6f), (c == 0 ? 0.2f : 0.36f) - x ) * 2f, v );
					return m < 0.05f ? 2 : ray.x > 0f && ray.Length > 0.16f && Frac( (MathF.Atan2( ray.y, ray.x ) * (c == 0 ? 6f : 9f) / 1.5708f) + 0.5f ) < 0.46f ? 1 : 0;
				}

				if ( top )
				{
					return c != 3 || m is (> 0.1f and < 0.16f) or (> 0.24f and < 0.3f) or (> 0.38f and < 0.44f) ? 1 : 0;
				}

				var lift = 0.55f * MathF.Pow( MathF.Max( 0f, (x - 0.7f) / 0.3f ), 2.2f );
				for ( var i = 0; i < 3; i++ )
				{
					if ( x > 0.16f - (0.05f * i) && MathF.Abs( t - 0.42f - (0.17f * i) - (lift * (1f - (0.28f * i))) ) < 0.038f )
					{
						return 1;
					}
				}

				return t is > 0.93f and < 1.1f ? 1 : 0;
			}

			case CamoPattern.CompassRose:
			{
				if ( !top )
				{
					return t is (> 0.36f and < 0.42f) or (> 0.46f and < 0.49f) ? 1 : 0;
				}

				var f = new Vector2( (x - 0.483f) * 2f, v );
				var size = beam * 0.8f;
				var ring = f.Length / size;
				if ( ring > 1.04f )
				{
					return m < 0.045f ? 1 : 0;
				}

				if ( ring is > 0.985f or (> 0.83f and < 0.855f) or (> 0.4f and < 0.425f) )
				{
					return 1;
				}

				if ( ring > 0.855f )
				{
					return Frac( (MathF.Atan2( f.y, f.x ) / 6.28319f * 36f) + 0.25f ) < 0.5f ? 1 : 0;
				}

				var hit = 0;
				for ( var i = 0; i < 16; i++ )
				{
					var turn = i < 8 ? (i + 0.5f) * 0.785398f : i < 12 ? (i - 7.5f) * 1.570796f : (i - 12) * 1.570796f;
					var length = size * (i < 8 ? 0.5f : i < 12 ? 0.66f : 0.83f);
					var wide = size * (i < 8 ? 0.07f : i < 12 ? 0.115f : 0.15f);
					var (sx, sy) = ((f.x * MathF.Cos( turn )) + (f.y * MathF.Sin( turn )), (f.y * MathF.Cos( turn )) - (f.x * MathF.Sin( turn )));
					if ( sx > 0f && sx < length && MathF.Abs( sy ) < (sx < wide ? sx : wide * (length - sx) / (length - wide)) )
					{
						hit = sy > 0f ? 1 : i < 12 ? 0 : 2;
					}
				}

				return hit;
			}

			case CamoPattern.Lightship:
				return part == 3 ? (m < 0.06f ? 1 : x is > 0.9f or < 0.06f ? 2 : 0)
					: top ? (c != 3 || m is > 0.22f and < 0.36f ? 2 : 0)
					: t is (> 0.86f and < 1.2f) or (> 0.4f and < 0.58f) ? 2 : 0;

			case CamoPattern.Manta:
			{
				if ( !top )
				{
					var gill = x is > 0.7f and < 0.84f && t is > 0.24f and < 0.52f && Frac( ((x - 0.7f) / 0.028f) + (t * 1.2f) ) < 0.36f;
					return gill || t > 0.6f + (0.1f * MathF.Sin( x * 11f )) ? 1 : 0;
				}

				var a = MathF.Abs( v ) / beam;
				var along = (x - 0.7f) * 2f;
				var front = 0.1f - (0.16f * a) - (0.1f * a * a);
				var back = front - 0.13f - (0.1f * MathF.Sin( a * 3f ));
				var patch = a is > 0.1f and < 0.9f && along < front && along > back;
				var hook = a is > 0.62f and < 0.84f && along <= back && along > back - (0.16f * (a - 0.62f) / 0.22f);
				if ( patch || hook || (m < 0.05f && x < 0.8f) )
				{
					return 1;
				}

				var tail = Math.Clamp( (((x - 0.1f) * 2f) + 0.1f) / 0.85f, 0f, 1f );
				if ( x < 0.44f && a < 0.1f * (1f - (0.65f * tail * tail * (3f - (2f * tail)))) )
				{
					return 2;
				}

				var (qx, qy) = (x * 40f, v * 20f);
				var spot = Hash( MathF.Floor( qx ) + 3f, MathF.Floor( qy ) + 3f );
				var off = new Vector2( Frac( qx ) - 0.5f - ((spot.x - 0.5f) * 0.4f), Frac( qy ) - 0.5f - ((spot.y - 0.5f) * 0.4f) );
				return x < 0.56f && a < 0.8f && spot.x > 0.7f && off.Length < 0.14f + (0.12f * spot.y) ? 2 : 0;
			}

			default:
				return 0;
		}
	}

	/// <summary>
	/// The patterns that blend more than two paints (from Tiger on); every step is explained at <c>Rich</c> in the shader. Hull and deck
	/// only. Paints: the part's own colour, then A to D. All colours are linear.
	/// </summary>
	private static Vector3 Rich( CamoPattern pattern, float x, float y, int c, Vector3[] paints, float soft )
	{
		var (own, a, b, c3, d4) = (paints[0], paints[1], paints[2], paints[3], paints[4]);
		var (beam, edge) = (Beam[c], DeckEdge[c]);
		var top = y < 0.42f;
		var v = (0.25f - y) * 2f;
		var h = (0.75f - y) * 2f;
		var n = top ? MathF.Abs( v ) / beam : 1f;
		var t = top ? 1f : h / edge;
		var over = top ? MathF.Abs( v ) : beam + edge - h;
		var sway = top ? v * (1f - n) : 0f;
		switch ( pattern )
		{
			case CamoPattern.Tiger:
			{
				var fur = !top && t < 0.54f + (0.08f * MathF.Sin( x * 17f )) ? b
					: top && n < 0.2f * MathF.Sqrt( MathF.Max( 0f, MathF.Sin( x * 3.1416f ) ) ) ? Vector3.Lerp( own, a, 0.5f ) : own;
				var inward = top ? 1f - n : Math.Clamp( 1f - t, 0f, 1f );
				var cell = MathF.Floor( x * 27f );
				for ( var i = -1; i <= 1; i++ )
				{
					var r = Hash( cell + i, 3f );
					var far = Hash( cell + i, top && v < 0f ? 12f : 11f );
					var reach = top ? 0.5f + (0.36f * far.x) : 0.45f + (0.45f * far.y);
					var at = ((cell + i + 0.5f + ((r.x - 0.5f) * 0.35f)) / 27f) - (0.02f * inward) - (0.006f * MathF.Sin( (inward * 7f) + cell + i ));
					if ( inward < reach && MathF.Abs( x - at ) < (0.0075f + (0.004f * r.y)) * MathF.Pow( 1f - (inward / reach), 0.6f ) )
					{
						fur = a;
					}
				}

				return fur;
			}

			case CamoPattern.Wildfire:
			{
				var heat = own;
				var along = x + (sway * 0.35f) - 0.47f;
				for ( var i = 0; i < Heat.Length; i++ )
				{
					var r = Hash( i, along > 0f ? 5f : 8f );
					var zig = MathF.Abs( (Frac( (over / (0.075f + (0.02f * r.y))) + r.x ) * 2f) - 1f ) - 0.5f;
					var reach = Heat[i] + (zig * (0.05f - (0.005f * i)));
					if ( MathF.Abs( along ) < reach )
					{
						heat = i switch { 0 => a, 1 => b, 2 => Vector3.Lerp( b, c3, 0.35f ), 3 => c3, _ => d4 };
					}
					else if ( MathF.Abs( along ) < reach + 0.009f )
					{
						heat = own * 0.4f;
					}
				}

				return heat;
			}

			case CamoPattern.EchoSounder:
			{
				foreach ( var at in Blips )
				{
					var blip = new Vector2( (x - at.x) * 2f, v - (at.y * beam) ).Length;
					if ( top && blip < 0.034f )
					{
						return blip < 0.019f ? b : Vector3.Lerp( own, a, 0.3f );
					}
				}

				var from = new Vector2( (Dome - x) * 2f, top ? v : over );
				var ring = MathF.Max( 0f, MathF.Round( (from.Length - 0.07f) / 0.1f ) );
				var bold = ring - (4f * MathF.Floor( ring / 4f )) == 3f ? 0.013f : 0.0075f;
				var glow = MathF.Abs( from.Length - 0.07f - (ring * 0.1f) ) < bold ? MathF.Max( 0.35f, 1f - (ring * 0.05f) ) : 0f;
				var turn = MathF.Atan2( from.y, from.x ) - 0.12f;
				if ( top && from.Length * MathF.Abs( turn ) < 0.007f )
				{
					glow = 1f;
				}
				else if ( top && turn is > 0f and < 0.5f )
				{
					glow = MathF.Max( glow, 0.32f * (1f - (turn / 0.5f)) );
				}

				return Vector3.Lerp( own, a, glow );
			}

			case CamoPattern.Frigatebird:
			{
				var throat = x - (top ? 0.715f + (0.05f * n * n) : 0.765f + (0.05f * (1f - t) * (1f - t)));
				if ( throat > 0f )
				{
					return throat < 0.02f ? b * 0.3f : MathF.Abs( throat - 0.075f ) < 0.006f || MathF.Abs( throat - 0.135f ) < 0.006f ? Vector3.Lerp( b, c3, 0.3f ) : b;
				}

				var breast = Math.Clamp( (x - 0.46f) / 0.24f, 0f, 1f );
				if ( top ? x < 0.16f && MathF.Abs( v ) < 0.26f * beam * (1f - (x / 0.16f)) : x > 0.46f && t < 0.72f * breast * breast * (3f - (2f * breast)) )
				{
					return c3;
				}

				var (sx, sy) = (x / 0.05f, over / ((beam + edge) / 3f));
				for ( var i = 2; i >= -1; i-- )
				{
					var row = MathF.Floor( sx ) + i;
					var odd = row - (2f * MathF.Floor( row * 0.5f ));
					var across = Frac( sy + (odd * 0.5f) + 0.5f ) - 0.5f;
					var inside = sx - row + (0.8f * MathF.Sqrt( MathF.Max( 0f, 1f - (4f * across * across) ) ));
					if ( inside > 0f )
					{
						return inside < 0.15f ? a : row - (3f * MathF.Floor( row / 3f )) < 0.5f ? Vector3.Lerp( own, a, 0.3f ) : own;
					}
				}

				return own;
			}

			case CamoPattern.Tartan:
			{
				const float sett = 0.3f;
				var ux = MathF.Abs( Frac( (x * 2f / sett) + 0.7f ) - 0.5f ) * 64f;
				var uy = MathF.Abs( Frac( (over / sett) + 0.5f ) - 0.5f ) * 64f;
				var thread = Math.Clamp( 0.0045f / soft, 0f, 1f );
				var cloth = Vector3.Lerp( own, a, uy is < 12f or (> 14.5f and < 17f) ? 0.45f : 0f );
				cloth = Vector3.Lerp( cloth, a, ux is < 12f or (> 14.5f and < 17f) ? 0.65f : 0f );
				if ( MathF.Min( MathF.Abs( ux - 29.5f ), MathF.Abs( uy - 29.5f ) ) < 0.9f )
				{
					cloth = Vector3.Lerp( cloth, c3, thread );
				}

				if ( MathF.Min( MathF.Abs( ux - 21f ), MathF.Abs( uy - 21f ) ) < 1.4f )
				{
					cloth = Vector3.Lerp( cloth, b, 0.5f + (0.5f * thread) );
				}

				return cloth * 0.87f; // the twill is too fine for a swatch
			}

			default: // Stained Glass
			{
				var size = c is 6 or 2 ? 0.09f : 0.085f;
				var s = (new Vector2( x * 2f, top ? edge + beam - v : h ) / size) + new Vector2( c * 5.7f, 2.3f );
				var cell = new Vector2( MathF.Floor( s.x ), MathF.Floor( s.y ) );
				var to = new Vector2[9];
				var near = 0;
				for ( var i = 0; i < 9; i++ )
				{
					var g = cell + new Vector2( (i % 3) - 1, (i / 3) - 1 );
					to[i] = g + new Vector2( 0.14f, 0.14f ) + (Hash( g.x, g.y ) * 0.72f) - s;
					if ( to[i].LengthSquared < to[near].LengthSquared )
					{
						near = i;
					}
				}

				var rim = 9f;
				for ( var i = 0; i < 9; i++ )
				{
					if ( i != near )
					{
						rim = MathF.Min( rim, Vector2.Dot( (to[near] + to[i]) * 0.5f, (to[i] - to[near]).Normal ) );
					}
				}

				if ( rim < 0.06f )
				{
					return own * 0.6f;
				}

				var id = cell + new Vector2( (near % 3) - 1, (near / 3) - 1 );
				var pane = Math.Clamp( MathF.Floor( ((id.x - (c * 5.7f) + 0.5f) * size * 3f) + (Hash( id.x + 29f, id.y + 29f ).x * 2.6f) - 0.3f ), 0f, 7f ) switch
				{
					< 1f => a * new Vector3( 0.35f, 0.8f, 0.65f ),
					< 2f => a,
					< 3f => Vector3.Lerp( a, b, 0.5f ),
					< 4f => b,
					< 5f => c3,
					< 6f => Vector3.Lerp( b, d4, 0.45f ),
					< 7f => d4,
					_ => Vector3.Lerp( d4, new Vector3( 0.7f, 0.7f, 0.7f ), 0.2f ),
				};
				var bright = Math.Clamp( (rim - 0.06f) / 0.34f, 0f, 1f );
				return pane * (0.85f + (0.3f * bright * bright * (3f - (2f * bright))));
			}
		}
	}

	private static Vector3 Linear( Color c ) => new( MathF.Pow( c.r, 2.2f ), MathF.Pow( c.g, 2.2f ), MathF.Pow( c.b, 2.2f ) );

	private static float Gamma( float v ) => MathF.Pow( v, 1f / 2.2f );

	private static int Curve( float[][] bands, float at, float q, float bend )
	{
		var paint = 0;
		foreach ( var band in bands )
		{
			if ( at > band[0] + (bend * MathF.Sin( (q * 3.4f) + (band[0] * 9f) )) )
			{
				paint = (int)band[1];
			}
		}

		return paint;
	}

	private static float Frac( float v ) => v - MathF.Floor( v );

	private static Vector2 Hash( float px, float py )
	{
		unchecked
		{
			var x = ((uint)((int)MathF.Round( px ) + 32768) * 1664525u) + 1013904223u;
			var y = ((uint)((int)MathF.Round( py ) + 32768) * 1664525u) + 1013904223u;
			x += y * 1664525u;
			y += x * 1664525u;
			x ^= x >> 16;
			y ^= y >> 16;
			x += y * 1664525u;
			y += x * 1664525u;
			x ^= x >> 16;
			y ^= y >> 16;
			return new Vector2( (x & 0xffffu) / 65535f, (y & 0xffffu) / 65535f );
		}
	}

	private static float Noise( float px, float py )
	{
		var (cx, cy) = (MathF.Floor( px ), MathF.Floor( py ));
		var (fx, fy) = (px - cx, py - cy);
		var u = fx * fx * (3f - (2f * fx));
		var v = fy * fy * (3f - (2f * fy));
		var low = MathX.Lerp( Hash( cx, cy ).x, Hash( cx + 1f, cy ).x, u );
		var high = MathX.Lerp( Hash( cx, cy + 1f ).x, Hash( cx + 1f, cy + 1f ).x, u );
		return MathX.Lerp( low, high, v );
	}
}
