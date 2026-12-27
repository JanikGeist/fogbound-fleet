using Schiffe.Core.Flags;

namespace Schiffe.Presentation;

/// <summary>
/// Draws a <see cref="FlagDesign"/> as a texture, for the cloth on the ships and for the UI (docs/tech/features/flags.md). Everything is a
/// polygon filled with exact edge coverage (<see cref="FlagRaster"/>), so there are no image files. Textures are cached; the cache is
/// bounded and drops only its own reference, so a texture still on a ship or a button stays alive.
/// </summary>
public static class FlagArt
{
	private const int Height = 256;
	private const int Width = Height * 3 / 2;
	private const int EmblemSize = 128;
	private const int MaxCached = 48;
	private const float TwoPi = MathF.PI * 2f;

	private static readonly Dictionary<string, Texture> Cache = new();
	private static readonly Queue<string> Order = new(); // oldest first
	private static float _drawnAt = -1f; // when a Try method last drew

	/// <summary>Where the loose end of a swallowtail is notched, as a share of the length.</summary>
	public const float SwallowNotch = 0.78f;

	/// <summary>How far each edge of a pennant comes in at the loose end, as a share of the height.</summary>
	public const float PennantTaper = 0.36f;

	/// <summary>The flag as a 3:2 texture, pole on the left, transparent outside its cut.</summary>
	public static Texture Texture( FlagDesign design ) => Draw( design ?? FlagDesign.Default, cut: true );

	/// <summary>The same without the cut, for the cloth: its mesh has the shape, so its edges need no transparency.</summary>
	internal static Texture Cloth( FlagDesign design ) => Draw( design ?? FlagDesign.Default, cut: false );

	/// <summary>One emblem in one colour on a transparent square, for the flag maker's buttons.</summary>
	public static Texture Emblem( string emblem, Color colour )
	{
		return Cached( EmblemKey( emblem, colour ), () =>
		{
			var r = new FlagRaster( EmblemSize, EmblemSize, new Vector3( colour.r, colour.g, colour.b ) );
			var mask = new FlagRaster( EmblemSize, EmblemSize, Vector3.Zero );
			mask.Emblem( emblem, EmblemSize * 0.5f, EmblemSize * 0.5f, EmblemSize * 0.0094f, Vector3.One );
			return r.ToTexture( mask, $"flag_emblem_{emblem}" );
		} );
	}

	/// <summary>
	/// As <see cref="Texture"/>, but draws at most one new picture a frame, whoever asks: false means ask again next frame. For screens that
	/// show many flags, or one that changes while a slider moves.
	/// </summary>
	public static bool TryTexture( FlagDesign design, out Texture texture ) => Try( Key( design, cut: true ), () => Texture( design ), out texture );

	/// <summary>As <see cref="Emblem"/>, within the same limit as <see cref="TryTexture"/>.</summary>
	public static bool TryEmblem( string emblem, Color colour, out Texture texture ) => Try( EmblemKey( emblem, colour ), () => Emblem( emblem, colour ), out texture );

	/// <summary>Gets a design ready for the cloth on a ship, within the same limit; false means ask again next frame.</summary>
	public static bool TryPrepareCloth( FlagDesign design ) => design.IsNone || Try( Key( design, cut: false ), () => Cloth( design ), out _ );

	private static bool Try( string key, Func<Texture> draw, out Texture texture )
	{
		if ( Cache.TryGetValue( key, out texture ) && texture.IsValid() )
		{
			return true;
		}

		if ( _drawnAt == RealTime.Now )
		{
			return false;
		}

		_drawnAt = RealTime.Now;
		texture = draw();
		return true;
	}

	private static string EmblemKey( string emblem, Color colour )
	{
		var c = colour.ToColor32();
		return $"emblem {emblem} {c.r:x2}{c.g:x2}{c.b:x2}";
	}

	/// <summary>Only what shows, so designs that look the same share a texture; a rectangle is the same with and without its cut.</summary>
	private static string Key( FlagDesign d, bool cut )
	{
		var emblem = d.Emblem == FlagDesign.NoEmblem ? "" : $"{d.Emblem}:{d.EmblemColour}:{(d.AtHoist ? $"hoist{(d.Shape == FlagShape.Pennant ? "p" : "")}" : "centre")}:{d.Size}";
		return $"{d.Pattern}:{string.Join( ":", d.ShownColours )}:{emblem}:{(cut && d.Shape != FlagShape.Rectangle ? d.Shape : "cloth")}";
	}

	private static Texture Draw( FlagDesign d, bool cut )
	{
		return Cached( Key( d, cut ), () =>
		{
			var r = new FlagRaster( Width, Height, Rgb( d.First ) );
			Pattern( r, d.Pattern, Rgb( d.Second ), Rgb( d.Third ) );
			r.Emblem( d.Emblem, Width * (d.AtHoist ? d.Shape == FlagShape.Pennant ? 0.24f : 0.26f : 0.5f), Height * 0.5f, Height * d.Size / 10000f, Rgb( d.EmblemColour ) );
			if ( !cut || d.Shape == FlagShape.Rectangle )
			{
				return r.ToTexture( null, "flag" );
			}

			var mask = new FlagRaster( Width, Height, Vector3.Zero );
			if ( d.Shape == FlagShape.Swallowtail )
			{
				mask.Poly( Vector3.One, (0, 0), (1, 0), (SwallowNotch, 0.5f), (1, 1), (0, 1) );
			}
			else
			{
				mask.Poly( Vector3.One, (0, 0), (1, PennantTaper), (1, 1f - PennantTaper), (0, 1) );
			}

			return r.ToTexture( mask, "flag" );
		} );
	}

	private static Texture Cached( string key, Func<Texture> draw )
	{
		if ( Cache.TryGetValue( key, out var texture ) && texture.IsValid() )
		{
			return texture;
		}

		texture = draw();
		if ( !Cache.ContainsKey( key ) )
		{
			Order.Enqueue( key );
			while ( Order.Count > MaxCached )
			{
				Cache.Remove( Order.Dequeue() );
			}
		}

		return Cache[key] = texture;
	}

	private static Vector3 Rgb( string id )
	{
		var c = Color.Parse( FlagDesign.Colour( id ).Hex ) ?? Color.White;
		return new Vector3( c.r, c.g, c.b );
	}

	/// <summary>Paints a pattern over the field, <paramref name="b"/> and <paramref name="c"/> the second and third colour.</summary>
	private static void Pattern( FlagRaster r, string id, Vector3 b, Vector3 c )
	{
		const float ratio = (float)Width / Height;
		switch ( id )
		{
			case "two_bands":
				r.Rect( b, 0, 0.5f, 1, 1 );
				break;
			case "two_pales":
				r.Rect( b, 0.5f, 0, 1, 1 );
				break;
			case "three_bands":
				r.Rect( b, 0, 1 / 3f, 1, 1 );
				r.Rect( c, 0, 2 / 3f, 1, 1 );
				break;
			case "three_pales":
				r.Rect( b, 1 / 3f, 0, 1, 1 );
				r.Rect( c, 2 / 3f, 0, 1, 1 );
				break;
			case "quarters":
				r.Rect( b, 0.5f, 0, 1, 0.5f );
				r.Rect( b, 0, 0.5f, 0.5f, 1 );
				break;
			case "saltire":
				r.Line( b, 0.2f, -0.1f, -0.1f, 1.1f, 1.1f );
				r.Line( b, 0.2f, -0.1f, 1.1f, 1.1f, -0.1f );
				break;
			case "cross":
				r.Rect( b, 0.44f, 0, 0.56f, 1 );
				r.Rect( b, 0, 0.41f, 1, 0.59f );
				break;
			case "offset_cross":
				r.Rect( b, 0.28f, 0, 0.4f, 1 );
				r.Rect( b, 0, 0.41f, 1, 0.59f );
				break;
			case "hoist":
				r.Rect( b, 0, 0.5f, 1, 1 );
				r.Poly( c, (0, 0), (0.45f, 0.5f), (0, 1) );
				break;
			case "disc":
				r.Poly( b, Enumerable.Range( 0, 96 ).Select( i => (0.5f + (MathF.Cos( i * TwoPi / 96 ) * 0.34f / ratio), 0.5f + (MathF.Sin( i * TwoPi / 96 ) * 0.34f)) ).ToArray() );
				break;
			case "border":
				r.Rect( b, 0, 0, 1, 0.12f );
				r.Rect( b, 0, 0.88f, 1, 1 );
				r.Rect( b, 0, 0, 0.12f / ratio, 1 );
				r.Rect( b, 1 - (0.12f / ratio), 0, 1, 1 );
				break;
			case "diagonal":
				r.Poly( b, (0, 1), (1, 0), (1, 1) );
				break;
			case "waves":
				for ( var row = 0; row < 3; row++ )
				{
					const int steps = 96;
					var top = 0.22f + (row * 0.3f);
					float Y( int i ) => top + (MathF.Sin( (float)i / steps * TwoPi * 2.5f ) * 0.055f);
					r.Poly( b, Enumerable.Range( 0, steps + 1 ).Select( i => ((float)i / steps, Y( i )) )
						.Concat( Enumerable.Range( 0, steps + 1 ).Select( i => ((float)(steps - i) / steps, Y( steps - i ) + 0.13f) ) ).ToArray() );
				}

				break;
			case "chevrons":
				for ( var i = 0; i < 4; i++ )
				{
					var (back, tip) = ((i * 0.28f) - 0.15f, (i * 0.28f) + 0.2f);
					var lean = 0.35f * ratio / 0.6f;
					var half = 0.065f * MathF.Sqrt( 1f + (lean * lean) ) / ratio; // half the stroke, measured along the flag
					r.Poly( b, (back - half, -0.1f), (tip - half, 0.5f), (back - half, 1.1f), (back + half, 1.1f), (tip + half, 0.5f), (back + half, -0.1f) );
				}

				break;
			case "checks":
				for ( var i = 0; i < 24; i++ )
				{
					var (x, y) = (i % 6, i / 6);
					if ( (x + y) % 2 == 1 )
					{
						r.Rect( b, x / 6f, y / 4f, (x + 1) / 6f, (y + 1) / 4f );
					}
				}

				break;
			case "stripes":
				for ( var i = 1; i < 7; i += 2 )
				{
					r.Rect( b, 0, i / 7f, 1, (i + 1) / 7f );
				}

				break;
			case "rays":
				for ( var i = 0; i < 8; i++ )
				{
					var (from, to) = (i * TwoPi / 8f, (i + 0.5f) * TwoPi / 8f);
					r.Poly( b, (0.5f, 0.5f), (0.5f + MathF.Cos( from ), 0.5f + (MathF.Sin( from ) * ratio)), (0.5f + MathF.Cos( to ), 0.5f + (MathF.Sin( to ) * ratio)) );
				}

				break;
		}
	}
}
