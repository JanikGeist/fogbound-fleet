// Schiffe: ship paint (see docs/tech/features/ships.md). The baked detail (planks, plates, dirt, worn edges on neutral grey) is coloured by
// the livery through the draw's tint, and a camouflage pattern can replace the tint with one or two more paints. The pattern is computed
// in the Skin UV set, one projection over the whole ship in ship lengths, so it runs on across hull, bridge and turrets.
// ShipView sets the Camo attributes per ship; pattern 0 is plain paint.
import sbox.surface.v1;

[Features( FeatureSet.Sbox ), VertexLayout( VertexLayout.Standard ), Stream( Stream.SecondaryUv )]
public struct ShipPaint : ISurface
{
	[Group( "Paint", 10, 10 ), Input( Inputs.Color, "Paint", 10, 10 ), Pack( TextureFormat.DXT1 ), Channel( Mask.RGB, Inputs.Color ), Srgb] Texture2D Color;
	[Group( "Paint", 10, 20 ), Range( 0, 1 )] float PaintRoughness = 0.5;
	[Group( "Paint", 10, 30 ), Range( 0, 1 )] float PaintMetalness = 0;

	/// Schiffe.Presentation.CamoPattern: 0 none, 1 to 3 the free patterns, 4 to 24 the shop's.
	[Attribute( "CamoPattern" )] float CamoPattern = 0;
	/// The second and third paint (sRGB).
	[Attribute( "CamoColorA" )] float3 CamoColorA = float3( 0.2, 0.2, 0.2 );
	[Attribute( "CamoColorB" )] float3 CamoColorB = float3( 0.5, 0.5, 0.5 );
	/// Pattern size (1 = as designed) and an offset that gives each ship its own layout.
	[Attribute( "CamoScale" )] float CamoScale = 1;
	[Attribute( "CamoSeed" )] float CamoSeed = 0;
	/// Ship class (its place in Camouflages.ShipClasses) and part (1 hull, 3 deck, 4 superstructure, 5 turret), for the shop's patterns.
	[Attribute( "CamoClass" )] float CamoClass = 0;
	[Attribute( "CamoPart" )] float CamoPart = 1;

	/// Per class: half the beam and the height of the deck edge, in half ship lengths.
	static const float Beam[5] = { 0.194, 0.195, 0.125, 0.052, 0.113 };
	static const float DeckEdge[5] = { 0.17, 0.092, 0.088, 0.035, 0.08 };
	static const float Shift[5] = { 0, 0.02, -0.02, 0.03, -0.03 };

	/// Layouts of the panel patterns, eight per class (start, lean, paint, height of the split or -1) and (slope of the split, paint below it).
	static const float4 PanelA[40] = {
		float4( -1, 0, 2, -1 ), float4( 0.12, 0.9, 1, 0.55 ), float4( 0.29, -1, 0, -1 ), float4( 0.41, 0.7, 2, 0.5 ),
		float4( 0.56, -0.6, 1, -1 ), float4( 0.67, 1, 0, 0.6 ), float4( 0.81, -0.8, 2, -1 ), float4( 0.92, 0.6, 1, -1 ),
		float4( -1, 0, 1, -1 ), float4( 0.09, -0.9, 0, -1 ), float4( 0.21, 0.7, 2, 0.7 ), float4( 0.37, -0.8, 1, -1 ),
		float4( 0.49, 1, 0, 0.5 ), float4( 0.63, -0.7, 2, -1 ), float4( 0.75, 0.8, 1, 0.6 ), float4( 0.89, -0.9, 0, -1 ),
		float4( -1, 0, 0, -1 ), float4( 0.11, 0.8, 2, -1 ), float4( 0.22, -0.9, 1, 0.5 ), float4( 0.4, 0.9, 2, -1 ),
		float4( 0.5, -0.7, 0, 0.6 ), float4( 0.65, 0.9, 1, -1 ), float4( 0.78, -0.8, 2, 0.5 ), float4( 0.92, 0.6, 0, -1 ),
		float4( -1, 0, 2, -1 ), float4( 0.1, -0.8, 1, -1 ), float4( 0.25, 0.9, 0, 0.6 ), float4( 0.42, -0.9, 2, -1 ),
		float4( 0.54, 0.6, 1, 0.5 ), float4( 0.7, -1, 0, -1 ), float4( 0.83, 0.8, 1, -1 ), float4( 9, 0, 0, -1 ),
		float4( -1, 0, 1, -1 ), float4( 0.14, 1, 2, 0.6 ), float4( 0.3, -0.7, 0, -1 ), float4( 0.44, 0.9, 1, -1 ),
		float4( 0.57, -0.9, 2, 0.5 ), float4( 0.72, 0.7, 0, -1 ), float4( 0.85, -0.8, 1, -1 ), float4( 9, 0, 0, -1 ) };
	static const float2 PanelB[40] = {
		float2( 0, 2 ), float2( 2, 0 ), float2( 0, 0 ), float2( -2, 1 ), float2( 0, 1 ), float2( 3, 2 ), float2( 0, 2 ), float2( 0, 1 ),
		float2( 0, 1 ), float2( 0, 0 ), float2( -2, 1 ), float2( 0, 1 ), float2( 2, 2 ), float2( 0, 2 ), float2( -2, 0 ), float2( 0, 0 ),
		float2( 0, 0 ), float2( 0, 2 ), float2( 1, 0 ), float2( 0, 2 ), float2( -2, 1 ), float2( 0, 1 ), float2( 2, 0 ), float2( 0, 0 ),
		float2( 0, 2 ), float2( 0, 1 ), float2( 2, 1 ), float2( 0, 2 ), float2( -1, 2 ), float2( 0, 0 ), float2( 0, 1 ), float2( 0, 0 ),
		float2( 0, 1 ), float2( -2, 0 ), float2( 0, 0 ), float2( 0, 1 ), float2( 2, 1 ), float2( 0, 0 ), float2( 0, 1 ), float2( 0, 0 ) };
	/// Sawtooth: start, end, height.
	static const float3 Teeth[6] = {
		float3( 0, 0.15, 0.75 ), float3( 0.11, 0.35, 1 ), float3( 0.31, 0.45, 0.6 ), float3( 0.42, 0.68, 1.05 ), float3( 0.64, 0.77, 0.62 ), float3( 0.73, 0.93, 0.95 ) };
	/// Swell and Night Convoy: start of a band, paint.
	static const float2 Bands[12] = {
		float2( 0.04, 1 ), float2( 0.12, 2 ), float2( 0.145, 0 ), float2( 0.27, 1 ), float2( 0.4, 2 ), float2( 0.425, 0 ),
		float2( 0.56, 1 ), float2( 0.66, 2 ), float2( 0.685, 0 ), float2( 0.8, 1 ), float2( 0.91, 2 ), float2( 0.93, 0 ) };
	static const float2 Arcs[12] = {
		float2( 0.06, 1 ), float2( 0.2, 2 ), float2( 0.222, 1 ), float2( 0.31, 0 ), float2( 0.47, 2 ), float2( 0.51, 0 ),
		float2( 0.53, 2 ), float2( 0.542, 1 ), float2( 0.7, 0 ), float2( 0.81, 2 ), float2( 0.832, 0 ), float2( 0.9, 1 ) };
	/// Regatta: start, lean, stripe direction, stripes per ship length; share of dark, second paint.
	static const float4 StripesA[7] = {
		float4( -1, 0, 0.9, 15 ), float4( 0.17, -1, -1.1, 17 ), float4( 0.33, 1, 0.35, 11 ), float4( 0.46, -0.8, -0.9, 19 ),
		float4( 0.6, 0.9, 1.3, 14 ), float4( 0.74, -1, -0.5, 17 ), float4( 0.87, 0.9, 1, 14 ) };
	static const float2 StripesB[7] = {
		float2( 0.5, 0 ), float2( 0.5, 0 ), float2( 0.55, 2 ), float2( 0.45, 0 ), float2( 0.5, 2 ), float2( 0.5, 0 ), float2( 0.55, 0 ) };

	/// Per class: where the funnels stand (from, to; from, to), and the height their casing starts, in half ship lengths.
	static const float4 Funnels[5] = {
		float4( 0.415, 0.476, 9, 9 ), float4( 0.378, 0.4235, 0.4236, 0.49 ), float4( 0.386, 0.447, 0.476, 0.541 ), float4( 9, 9, 9, 9 ),
		float4( 0.36, 0.422, 0.505, 0.575 ) };
	static const float FunnelBase[5] = { 0.185, 0.137, 0.15, 9, 0.165 };

	static bool In( float a, float low, float high ) { return a > low && a < high; }

	/// Two random numbers per whole-numbered cell. Integer maths: a sine hash rounds differently for the same cell seen from its
	/// neighbour, which cuts the patches along the cell borders.
	static float2 Hash2( float2 p )
	{
		uint2 v = uint2( int2( round( p ) ) + 32768 );
		v = v * 1664525u + 1013904223u;
		v.x += v.y * 1664525u;
		v.y += v.x * 1664525u;
		v ^= v >> 16;
		v.x += v.y * 1664525u;
		v.y += v.x * 1664525u;
		v ^= v >> 16;
		return float2( v & 0xffffu ) / 65535.0;
	}

	static float Noise( float2 p )
	{
		float2 c = floor( p );
		float2 f = frac( p );
		float2 u = f * f * (3 - 2 * f);
		return lerp( lerp( Hash2( c ).x, Hash2( c + float2( 1, 0 ) ).x, u.x ), lerp( Hash2( c + float2( 0, 1 ) ).x, Hash2( c + float2( 1, 1 ) ).x, u.x ), u.y );
	}

	/// How much of paint A (x) and B (y) covers the point; `soft` is the edge width in ship lengths.
	float2 Pattern( float2 uv, float soft )
	{
		float2 p = uv / max( CamoScale, 0.01 );
		soft /= max( CamoScale, 0.01 );
		if ( CamoPattern < 1.5 )
		{
			// Splinter: straight-edged cells, leaning.
			float2 q = float2( p.x * 11 + p.y * 8, p.y * 20 - p.x * 4 ) + CamoSeed * 7.3;
			float2 c = floor( q );
			float best = 9;
			float2 id = 0;
			for ( int y = -1; y <= 1; y++ )
			{
				for ( int x = -1; x <= 1; x++ )
				{
					float2 cell = c + float2( x, y );
					float2 d = cell + 0.15 + 0.7 * Hash2( cell ) - q;
					float dd = dot( d, d );
					if ( dd < best )
					{
						best = dd;
						id = cell;
					}
				}
			}

			float pick = Hash2( id + 17 ).x;
			return float2( pick < 0.4 ? 1 : 0, pick > 0.72 ? 1 : 0 );
		}

		if ( CamoPattern < 2.5 )
		{
			// Dazzle: bold diagonals that change direction along the hull.
			float bay = p.x * 3.2 + CamoSeed * 3.1;
			float fold = abs( frac( bay * 0.5 ) * 2 - 1 );
			float s = frac( fold * 2.6 + p.y * 9 );
			float w = soft * 9;
			return float2( smoothstep( 0, w, s ) * (1 - smoothstep( 0.42, 0.42 + w, s )), smoothstep( 0.66, 0.66 + w, s ) * (1 - smoothstep( 0.86, 0.86 + w, s )) );
		}

		// Patches: large rounded clouds in two tones.
		float2 q = p * float2( 13, 20 ) + CamoSeed * 11.7;
		float a = Noise( q ) * 0.72 + Noise( q * 2.3 + 5 ) * 0.28;
		float b = Noise( q * 0.9 + 31 ) * 0.72 + Noise( q * 2.1 + 47 ) * 0.28;
		float w = 0.012 + soft * 10;
		return float2( smoothstep( 0.51 - w, 0.51 + w, a ), smoothstep( 0.57 - w, 0.57 + w, b ) );
	}

	/// Distance from the ship's side to the middle, bending once off the centre line (n = -1 to 1 across the deck).
	static float Kink( float n, float at ) { return max( 0, min( (1 + n) / (1 + at), (1 - n) / (1 - at) ) ); }

	/// The paint of the panel a point lies in: straight edges that climb the side and carry on over the deck.
	static float Panel( int layout, float2 p, bool top, float n, float h, int c, float lean )
	{
		int hit = 0;
		for ( int i = 0; i < 8; i++ )
		{
			float4 a = PanelA[layout * 8 + i];
			float r = top ? DeckEdge[c] + Beam[c] * Kink( n, (i & 1) != 0 ? 0.4 : -0.35 ) : h;
			if ( p.x > a.x + a.y * lean * r ) hit = i;
		}

		float4 q = PanelA[layout * 8 + hit];
		float2 split = PanelB[layout * 8 + hit];
		return q.w >= 0 && !top && h / DeckEdge[c] < q.w + split.x * (p.x - q.x) ? split.y : q.z;
	}

	/// The shop's patterns: 0 the part's own colour, 1 paint A, 2 paint B. x runs from the stern (0) to the bow (1); y below 0.42 is a
	/// surface seen from above, anything else a side. r unfolds the two, 0 at the waterline, so an edge runs on from the hull to the deck.
	/// The same maths is in Schiffe.Presentation.CamoMath.
	float Cover( float2 p )
	{
		int k = int( CamoPattern + 0.5 );
		int c = clamp( int( CamoClass + 0.5 ), 0, 4 );
		int part = int( CamoPart + 0.5 );
		float x = p.x;
		float B = Beam[c];
		float D = DeckEdge[c];
		bool top = p.y < 0.42;
		float v = (0.25 - p.y) * 2;
		float h = (0.75 - p.y) * 2;
		float m = max( 0, 1 - abs( v ) / B );
		float r = top ? D + B * m : h;
		float t = h / D;
		float q = r / (D + B);
		float sway = top ? v * (1 - abs( v ) / B) * 0.9 : 0; // the two sides are not mirror images
		float shift = Shift[c];
		float n = top ? v / B : 0;
		bool funnel = part == 4 && !top && h > FunnelBase[c] && (In( x, Funnels[c].x, Funnels[c].y ) || In( x, Funnels[c].z, Funnels[c].w ));

		if ( k == 4 || k == 8 )
		{
			return Panel( (c + (k == 8 ? 2 : 0)) % 5, p, top, n, h, c, k == 8 ? 0.8 : 0.7 );
		}

		if ( k == 5 )
		{
			if ( top ) return part != 3 ? 0 : m < 0.2 ? 1 : x > 0.9 - 0.1 * m || x < 0.05 + 0.06 * m ? 2 : 0;
			float bow = x < 0.9 ? pow( max( 0, (x - 0.74) / 0.16 ), 1.7 ) : max( 0, 1 - (x - 0.9) / 0.045 );
			float stern = x < 0.12 ? 0.5 * max( 0, 1 - x / 0.12 ) : 0;
			return part == 1 ? (t < bow * 0.85 || t < stern ? 2 : t < 0.68 ? 1 : 0) : t > 1.55 ? 2 : 0;
		}

		if ( k == 6 )
		{
			float height = top ? (D + B * Kink( n, 0.25 )) / (D + B) : q;
			float paint = 0;
			for ( int i = 0; i < 6; i++ )
			{
				float a = Teeth[i].x + shift;
				float e = Teeth[i].y + shift;
				if ( x > a - 0.035 && x < e )
				{
					float u = (x - a) / (e - a);
					float tip = (u < 0.86 ? u / 0.86 : (1 - u) / 0.14) * Teeth[i].z;
					if ( u > 0 && height < tip ) return 1;
					if ( u < 0.86 && height < tip + 0.13 ) paint = 2;
				}
			}

			return paint;
		}

		if ( k == 7 || k == 9 )
		{
			bool swell = k == 7;
			float at = x + sway * (swell ? 1 : 1.4) - (swell ? shift : shift - 0.06) - (swell ? -0.55 : 0.75) * r;
			float paint = 0;
			for ( int i = 0; i < 12; i++ )
			{
				float2 band = swell ? Bands[i] : Arcs[i];
				if ( at > band.x + (swell ? 0.022 : 0.04) * sin( q * 3.4 + band.x * 9 ) ) paint = band.y;
			}

			return paint;
		}

		if ( k == 10 )
		{
			float2 s = float2( x * 8 + c * 5.3, (top ? D + B - v * 0.999 : h) * 13 + c * 2.1 );
			float2 w = float2( Noise( s * 1.7 + float2( 9, 0 ) ), Noise( s * 1.7 + float2( 0, 17 ) ) ) * 0.9;
			if ( Noise( s + w ) * 0.8 + Noise( s * 2.7 + w ) * 0.2 > 0.545 ) return 1;
			return Noise( s * 1.1 + float2( 40, 3 ) + w.yx ) > 0.63 ? 2 : 0;
		}

		if ( k == 11 )
		{
			int hit = 0;
			for ( int i = 0; i < 7; i++ )
			{
				float edge = top ? D + B * Kink( n, (i & 1) != 0 ? 0.4 : -0.35 ) : h;
				if ( x + shift > StripesA[i].x + StripesA[i].y * 0.8 * edge ) hit = i;
			}

			float4 a = StripesA[hit];
			float up = top ? D + B * Kink( n, a.z > 0 ? 0.3 : -0.3 ) : h;
			return frac( (x + shift + a.z * up) * a.w ) < StripesB[hit].x ? 1 : StripesB[hit].y;
		}

		if ( k == 12 )
		{
			if ( part == 1 && !top ) return t > 0.54 && t < 0.8 ? 1 : 0;
			float s = (x + abs( v ) * 0.7 - 0.86) * 24;
			return part == 3 && x > 0.8 && s > 0 && s < 3 && frac( s ) < 0.55 ? 1 : 0;
		}

		if ( k == 13 )
		{
			if ( !top ) return Panel( 4, p, top, n, h, c, 0.7 );
			float dx = x - 0.47;
			float z = v / B - dx * 1.05 + 0.02;
			float u = dx / 0.36;
			float w = 0.36 * pow( max( 0, 1 - pow( abs( u ), u > 0 ? 2 : 3.5 ) ), 0.75 );
			float az = abs( z );
			if ( w > 0 && az < w )
			{
				if ( az > w - 0.05 ) return 2;
				bool fitting = (abs( dx - 0.21 ) < 0.028 && az < 0.13) || (abs( dx - 0.135 ) < 0.024 && az < 0.13) || (abs( dx + 0.2 ) < 0.03 && az < 0.13)
					|| (abs( dx - 0.02 ) < 0.055 && az < 0.16) || (abs( dx + 0.09 ) < 0.022 && az < 0.1) || (abs( dx - 0.245 ) < 0.03 && az < 0.03) || (abs( dx + 0.245 ) < 0.035 && az < 0.03);
				return fitting ? 2 : 1;
			}

			return m < 0.1 && frac( x * 14 ) < 0.5 ? 1 : 0;
		}

		if ( k == 14 )
		{
			float j = abs( frac( x * 15 + 0.35 * sin( x * 31 ) ) - 0.5 ) * 2;
			if ( !top && part == 1 && t < 0.45 + 0.18 * sin( x * 40 ) ) return 2;
			if ( top && part == 1 && m < 0.42 ) return j < 0.12 ? 1 : 2;
			float bar = top ? 0.45 + 0.55 * m : saturate( 0.55 + t * 0.12 );
			return j < 0.44 * bar || (top && part == 3 && x > 0.93) ? 1 : 0;
		}

		if ( k == 16 )
		{
			// Jubilee: a line under the deck edge, scrollwork on the bow, painted funnels.
			if ( part == 1 )
			{
				if ( top ) return 0;
				if ( In( t, 0.8, 0.9 ) ) return 1;
				float s = (x - 0.8) / 0.17;
				if ( s > 0 && s < 1 && abs( t - 0.6 - 0.1 * sin( s * 9.4 ) ) < 0.085 * (1 - s) + 0.012 ) return 1;
				return In( t, 0.3, 0.4 ) ? 2 : 0;
			}

			if ( part == 3 ) return m < 0.07 ? 2 : In( m, 0.07, 0.12 ) ? 1 : 0;
			return funnel ? 1 : 0;
		}

		if ( k == 17 )
		{
			// Orca, submarine only. Its round hull counts as seen from above near the deck, so both views share the patches.
			if ( part == 1 || part == 3 )
			{
				float up = top ? D + B - abs( v ) : h;
				float off = up - D - B * 0.42;
				if ( length( float2( ((x - 0.8) * 2 - off * 1.2) / 0.115, off / 0.0165 ) ) < 1 ) return 1; // the eye patch
				if ( up > D + B * 0.35 && In( (x - 0.37) * 2 + abs( v ) * 2.2, -0.17, 0 ) ) return 2; // the saddle behind the tower
				float lobe = (x - 0.27 - up * 0.8) / 0.045;
				return up < D * (0.62 + 0.1 * sin( x * 9 ) + 1.1 * exp( -lobe * lobe ) + 0.5 * smoothstep( 0.84, 0.95, x )) ? 1 : 0;
			}

			return part == 4 && !top && In( h, 0.095, 0.108 ) ? 2 : 0;
		}

		if ( k == 18 )
		{
			// Koi: large patches, and a few spots over them.
			float2 s = float2( x * 6.8 + c * 7.3 + 0.6, (top ? D + B - v : part > 3 ? D + B * 0.7 + h * 0.5 : h) * 4.3 + c * 3.1 );
			float2 w = float2( Noise( s * 1.5 + 9 ), Noise( s * 1.5 + float2( 3, 31 ) ) ) * 0.8;
			if ( Noise( s * 1.5 + float2( 50, 7 ) + w * 1.3 ) * 0.88 + Noise( s * 5 + float2( 5, 70 ) ) * 0.12 > 0.7 ) return 2;
			return Noise( s * 0.9 + w ) * 0.86 + Noise( s * 3.1 + w ) * 0.14 > 0.55 ? 1 : 0;
		}

		if ( k == 19 )
		{
			// Kintsugi: seams along the borders of cells, and a second glaze on some of them.
			float2 s = float2( x * 10.4 + c * 4.7, (top ? D + B - v : h) * 6.4 + 1.3 );
			s += (float2( Noise( s * 1.3 ), Noise( s * 1.3 + 40 ) ) - 0.5) * 0.55;
			float2 cell = floor( s );
			float d1 = 9;
			float d2 = 9;
			float2 near = 0;
			float2 next = 0;
			float2 id = 0;
			for ( int j = -1; j <= 1; j++ )
			{
				for ( int i = -1; i <= 1; i++ )
				{
					float2 g = cell + float2( i, j );
					float2 to = g + 0.1 + 0.8 * Hash2( g ) - s;
					float d = dot( to, to );
					if ( d < d1 )
					{
						d2 = d1;
						next = near;
						d1 = d;
						near = to;
						id = g;
					}
					else if ( d < d2 )
					{
						d2 = d;
						next = to;
					}
				}
			}

			if ( dot( 0.5 * (near + next), normalize( next - near ) ) < 0.022 + 0.036 * Noise( s * 2.3 + 11 ) ) return 1;
			return Hash2( id + 23 ).x > 0.74 ? 2 : 0;
		}

		if ( k == 20 )
		{
			// Woodcut: waves of overlapping fans with a foam crest, up the side and in over the deck edge.
			if ( part >= 4 ) return funnel && In( h, FunnelBase[c] + 0.045, FunnelBase[c] + 0.08 ) ? 1 : 0;
			if ( part == 1 && top ) return 1;
			float size = c >= 3 ? 0.034 : 0.052;
			float along = x * 2;
			float up = top ? B - abs( v ) : h;
			float z = frac( x * (c <= 1 ? 4 : 5) + 0.1 );
			float wave = z < 0.72 ? pow( z / 0.72, 1.6 ) : pow( (1 - z) / 0.28, 0.8 ); // long back, steep face
			float crest = top ? B * (0.16 + 0.62 * wave) : D * ((c == 4 ? 0.72 : 0.56) + 0.62 * wave);
			if ( up > crest ) return 0;
			if ( up > crest - 0.01 - 0.016 * abs( sin( along * 46 ) ) * wave ) return 2;
			float row = floor( up / (size * 0.5) );
			for ( int i = -1; i <= 2; i++ ) // the lower fan lies in front
			{
				float line = row - 1 + i;
				float off = (line - 2 * floor( line * 0.5 )) * size;
				float at = floor( (along - off) / (2 * size) + 0.5 ) * 2 * size + off;
				float d = length( float2( along - at, up - line * size * 0.5 ) ) / size;
				if ( d < 1 ) return d > 0.86 ? 2 : d > 0.58 ? 1 : d > 0.44 ? 2 : 1;
			}

			return 1;
		}

		if ( k == 21 )
		{
			// Grand Saloon: speed lines that lift towards the bow, a sunburst at each end of the deck, striped funnels.
			if ( part == 1 )
			{
				if ( top ) return c != 3 || In( m, 0.1, 0.16 ) || In( m, 0.24, 0.3 ) || In( m, 0.38, 0.44 ) ? 1 : 0;
				float lift = 0.55 * pow( max( 0, (x - 0.7) / 0.3 ), 2.2 );
				for ( int i = 0; i < 3; i++ )
				{
					if ( x > 0.16 - 0.05 * i && abs( t - 0.42 - 0.17 * i - lift * (1 - 0.28 * i) ) < 0.038 ) return 1;
				}

				return In( t, 0.93, 1.1 ) ? 1 : 0;
			}

			if ( part == 3 )
			{
				if ( m < 0.05 ) return 2;
				float2 ray = float2( max( x - (c == 0 ? 0.74 : 0.6), (c == 0 ? 0.2 : 0.36) - x ) * 2, v );
				return ray.x > 0 && length( ray ) > 0.16 && frac( atan2( ray.y, ray.x ) * (c == 0 ? 6 : 9) / 1.5708 + 0.5 ) < 0.46 ? 1 : 0;
			}

			if ( !funnel ) return 0;
			float z = h - FunnelBase[c];
			return z < 0.035 ? 0 : In( z, 0.075, 0.083 ) || In( z, 0.091, 0.099 ) ? 1 : 2;
		}

		if ( k == 22 )
		{
			// Compass Rose, carrier only: sixteen points and a degree ring between the lifts.
			if ( part == 3 )
			{
				float2 f = float2( (x - 0.483) * 2, v );
				float R = length( f );
				float S = B * 0.8;
				if ( R > S * 1.04 ) return m < 0.045 ? 1 : 0;
				if ( R > S * 0.985 || In( R, S * 0.83, S * 0.855 ) || In( R, S * 0.4, S * 0.425 ) ) return 1;
				if ( R > S * 0.855 ) return frac( atan2( f.y, f.x ) / 6.28319 * 36 + 0.25 ) < 0.5 ? 1 : 0;
				float hit = 0;
				for ( int i = 0; i < 16; i++ ) // the short points first, the long ones on top
				{
					float turn = i < 8 ? (i + 0.5) * 0.785398 : i < 12 ? (i - 7.5) * 1.570796 : (i - 12) * 1.570796;
					float len = S * (i < 8 ? 0.5 : i < 12 ? 0.66 : 0.83);
					float wide = S * (i < 8 ? 0.07 : i < 12 ? 0.115 : 0.15);
					float2 s = float2( f.x * cos( turn ) + f.y * sin( turn ), f.y * cos( turn ) - f.x * sin( turn ) );
					if ( s.x > 0 && s.x < len && abs( s.y ) < (s.x < wide ? s.x : wide * (len - s.x) / (len - wide)) ) hit = s.y > 0 ? 1 : i < 12 ? 0 : 2;
				}

				return hit;
			}

			if ( part == 1 && !top ) return In( t, 0.36, 0.42 ) || In( t, 0.46, 0.49 ) ? 1 : 0;
			return funnel && In( h, FunnelBase[c] + 0.03, FunnelBase[c] + 0.06 ) ? 2 : 0;
		}

		if ( k == 23 )
		{
			// Lightship: bands on the hull and the bridge tower, spiral stripes on the funnels, marked turret roofs.
			if ( part == 1 )
			{
				if ( top ) return c != 3 || In( m, 0.22, 0.36 ) ? 2 : 0;
				return In( t, 0.86, 1.2 ) || In( t, 0.4, 0.58 ) ? 2 : 0;
			}

			if ( part == 3 ) return m < 0.06 ? 1 : x > 0.9 || x < 0.06 ? 2 : 0;
			if ( part == 5 ) return top ? 1 : 0;
			if ( top ) return 0;
			if ( funnel ) return frac( (h + x * 1.6) / 0.075 ) < 0.5 ? 1 : 0;
			return h > D * 1.75 && frac( (h - D * 1.75) / 0.082 ) < 0.5 ? 1 : 0;
		}

		if ( k == 24 )
		{
			// Manta, carrier only: the ray seen from above fills the flight deck.
			if ( part == 3 )
			{
				float a = abs( v ) / B;
				float along = (x - 0.7) * 2;
				float front = 0.1 - 0.16 * a - 0.1 * a * a;
				float back = front - 0.13 - 0.1 * sin( a * 3 );
				if ( In( a, 0.1, 0.9 ) && along < front && along > back ) return 1; // the shoulder patches
				if ( In( a, 0.62, 0.84 ) && along <= back && along > back - 0.16 * (a - 0.62) / 0.22 ) return 1; // and their hooks
				if ( m < 0.05 && x < 0.8 ) return 1;
				if ( x < 0.44 && a < 0.1 * (1 - 0.65 * smoothstep( -0.1, 0.75, (x - 0.1) * 2 )) ) return 2; // the spine
				float2 q = float2( x * 2, v ) * 20;
				float2 spot = Hash2( floor( q ) + 3 );
				return x < 0.56 && a < 0.8 && spot.x > 0.7 && length( frac( q ) - 0.5 - (spot - 0.5) * 0.4 ) < 0.14 + 0.12 * spot.y ? 2 : 0;
			}

			if ( part == 1 )
			{
				if ( top || t > 0.6 + 0.1 * sin( x * 11 ) ) return 1;
				return In( x, 0.7, 0.84 ) && In( t, 0.24, 0.52 ) && frac( (x - 0.7) / 0.028 + t * 1.2 ) < 0.36 ? 1 : 0; // the gill slits
			}

			return part == 4 && !top && In( h, D + 0.055, D + 0.07 ) ? 2 : 0;
		}

		// 15, Spearhead
		if ( top )
		{
			float a = x - 1.05 * (B - abs( v ));
			return a > 0.83 ? 1 : a > 0.8 ? 0 : a > 0.755 ? 2 : a > 0.725 ? 0 : a > 0.6 ? 1 : a > 0.585 ? 0 : a > 0.555 ? 2 : a < 0.1 && a > 0.04 ? 1 : a < 0.02 && a > -0.01 ? 2 : 0;
		}

		float line = (x - 0.1) * 1.5;
		return t < line - 0.34 ? 1 : t < line - 0.12 && t > line - 0.26 ? 2 : 0;
	}

	/// The same for one pixel: four samples, so the edges stay clean.
	float2 Covers( float2 uv, float soft )
	{
		float2 sum = 0;
		for ( int i = 0; i < 4; i++ )
		{
			float2 at = float2( i == 1 ? 3 : i == 3 ? 1 : i == 0 ? -1 : -3, i == 0 ? -3 : i == 1 ? -1 : i == 2 ? 1 : 3 ) * soft * 0.25;
			float paint = Cover( uv + at );
			sum += float2( paint == 1 ? 0.25 : 0, paint == 2 ? 0.25 : 0 );
		}

		return sum;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float3 paint = i.VertexTint.rgb;
		if ( CamoPattern > 0.5 )
		{
			float3 a = SrgbGammaToLinear( CamoColorA );
			float3 b = SrgbGammaToLinear( CamoColorB );
			float soft = 0.0008 + i.ViewDistance * 0.0000002;
			if ( CamoPattern < 3.5 )
			{
				float2 m = Pattern( i.Uv2, soft );
				paint = lerp( lerp( paint, b, m.y ), a, m.x );
			}
			else
			{
				float2 m = Covers( i.Uv2, soft );
				paint = paint * (1 - m.x - m.y) + a * m.x + b * m.y;
			}
		}

		o.Albedo = i.Sample( Color, i.Uv ).rgb * paint;
		o.Opacity = 1;
		o.Roughness = PaintRoughness;
		o.Metalness = PaintMetalness;
		o.AmbientOcclusion = 1;
	}
}
