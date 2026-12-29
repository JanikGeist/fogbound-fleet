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

	/// Schiffe.Presentation.CamoPattern: 0 none, 1 to 3 the free patterns, 4 to 30 the shop's.
	[Attribute( "CamoPattern" )] float CamoPattern = 0;
	/// The second and third paint (sRGB).
	[Attribute( "CamoColorA" )] float3 CamoColorA = float3( 0.2, 0.2, 0.2 );
	[Attribute( "CamoColorB" )] float3 CamoColorB = float3( 0.5, 0.5, 0.5 );
	/// Two more, only for the patterns from Tiger on.
	[Attribute( "CamoColorC" )] float3 CamoColorC = float3( 0.5, 0.5, 0.5 );
	[Attribute( "CamoColorD" )] float3 CamoColorD = float3( 0.5, 0.5, 0.5 );
	/// Pattern size (1 = as designed) and an offset that gives each ship its own layout.
	[Attribute( "CamoScale" )] float CamoScale = 1;
	[Attribute( "CamoSeed" )] float CamoSeed = 0;
	/// Ship class (its place in Camouflages.ShipClasses) and part (1 hull, 3 deck, 4 superstructure, 5 turret), for the shop's patterns.
	[Attribute( "CamoClass" )] float CamoClass = 0;
	[Attribute( "CamoPart" )] float CamoPart = 1;

	/// Per class: half the beam and the height of the deck edge, in half ship lengths.
	static const float Beam[7] = { 0.194, 0.195, 0.125, 0.052, 0.113, 0.124, 0.114 };
	static const float DeckEdge[7] = { 0.17, 0.092, 0.088, 0.035, 0.08, 0.08, 0.085 };
	static const float Shift[7] = { 0, 0.02, -0.02, 0.03, -0.03, -0.01, 0.01 };

	/// Layouts of the panel patterns, eight per class (start, lean, paint, height of the split or -1) and (slope of the split, paint below it).
	static const float4 PanelA[56] = {
		float4( -1, 0, 2, -1 ), float4( 0.12, 0.9, 1, 0.55 ), float4( 0.29, -1, 0, -1 ), float4( 0.41, 0.7, 2, 0.5 ),
		float4( 0.56, -0.6, 1, -1 ), float4( 0.67, 1, 0, 0.6 ), float4( 0.81, -0.8, 2, -1 ), float4( 0.92, 0.6, 1, -1 ),
		float4( -1, 0, 1, -1 ), float4( 0.09, -0.9, 0, -1 ), float4( 0.21, 0.7, 2, 0.7 ), float4( 0.37, -0.8, 1, -1 ),
		float4( 0.49, 1, 0, 0.5 ), float4( 0.63, -0.7, 2, -1 ), float4( 0.75, 0.8, 1, 0.6 ), float4( 0.89, -0.9, 0, -1 ),
		float4( -1, 0, 0, -1 ), float4( 0.11, 0.8, 2, -1 ), float4( 0.22, -0.9, 1, 0.5 ), float4( 0.4, 0.9, 2, -1 ),
		float4( 0.5, -0.7, 0, 0.6 ), float4( 0.65, 0.9, 1, -1 ), float4( 0.78, -0.8, 2, 0.5 ), float4( 0.92, 0.6, 0, -1 ),
		float4( -1, 0, 2, -1 ), float4( 0.1, -0.8, 1, -1 ), float4( 0.25, 0.9, 0, 0.6 ), float4( 0.42, -0.9, 2, -1 ),
		float4( 0.54, 0.6, 1, 0.5 ), float4( 0.7, -1, 0, -1 ), float4( 0.83, 0.8, 1, -1 ), float4( 9, 0, 0, -1 ),
		float4( -1, 0, 1, -1 ), float4( 0.14, 1, 2, 0.6 ), float4( 0.3, -0.7, 0, -1 ), float4( 0.44, 0.9, 1, -1 ),
		float4( 0.57, -0.9, 2, 0.5 ), float4( 0.72, 0.7, 0, -1 ), float4( 0.85, -0.8, 1, -1 ), float4( 9, 0, 0, -1 ),
		float4( -1, 0, 2, -1 ), float4( 0.1, 0.9, 1, -1 ), float4( 0.24, -0.8, 0, 0.6 ), float4( 0.38, 0.8, 1, -1 ),
		float4( 0.51, -1, 2, 0.5 ), float4( 0.64, 0.8, 0, -1 ), float4( 0.77, -0.7, 1, 0.6 ), float4( 0.9, 0.7, 2, -1 ),
		float4( -1, 0, 0, -1 ), float4( 0.13, -0.9, 1, -1 ), float4( 0.28, 0.8, 2, 0.5 ), float4( 0.43, -0.8, 0, -1 ),
		float4( 0.56, 0.9, 1, 0.6 ), float4( 0.71, -0.8, 2, -1 ), float4( 0.86, 0.7, 0, -1 ), float4( 9, 0, 0, -1 ) };
	static const float2 PanelB[56] = {
		float2( 0, 2 ), float2( 2, 0 ), float2( 0, 0 ), float2( -2, 1 ), float2( 0, 1 ), float2( 3, 2 ), float2( 0, 2 ), float2( 0, 1 ),
		float2( 0, 1 ), float2( 0, 0 ), float2( -2, 1 ), float2( 0, 1 ), float2( 2, 2 ), float2( 0, 2 ), float2( -2, 0 ), float2( 0, 0 ),
		float2( 0, 0 ), float2( 0, 2 ), float2( 1, 0 ), float2( 0, 2 ), float2( -2, 1 ), float2( 0, 1 ), float2( 2, 0 ), float2( 0, 0 ),
		float2( 0, 2 ), float2( 0, 1 ), float2( 2, 1 ), float2( 0, 2 ), float2( -1, 2 ), float2( 0, 0 ), float2( 0, 1 ), float2( 0, 0 ),
		float2( 0, 1 ), float2( -2, 0 ), float2( 0, 0 ), float2( 0, 1 ), float2( 2, 1 ), float2( 0, 0 ), float2( 0, 1 ), float2( 0, 0 ),
		float2( 0, 2 ), float2( 0, 1 ), float2( -2, 2 ), float2( 0, 1 ), float2( 2, 0 ), float2( 0, 0 ), float2( -2, 2 ), float2( 0, 2 ),
		float2( 0, 0 ), float2( 0, 1 ), float2( 2, 0 ), float2( 0, 0 ), float2( -2, 2 ), float2( 0, 2 ), float2( 0, 0 ), float2( 0, 0 ) };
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
	static const float4 Funnels[7] = {
		float4( 0.415, 0.476, 9, 9 ), float4( 0.378, 0.4235, 0.4236, 0.49 ), float4( 0.386, 0.447, 0.476, 0.541 ), float4( 9, 9, 9, 9 ),
		float4( 0.36, 0.422, 0.505, 0.575 ), float4( 0.3565, 0.4178, 0.5004, 0.5623 ), float4( 0.4543, 0.5198, 9, 9 ) };
	static const float FunnelBase[7] = { 0.185, 0.137, 0.15, 9, 0.165, 0.13, 0.15 };
	/// The rest is only for the patterns from Tiger on, which only battlecruiser and frigate wear. Bridge tower (from, to, height it starts),
	/// middles of the turrets, the frigate's sonar dome (under the forefoot).
	static const float3 Bridge[7] = { float3( 9, 9, 9 ), float3( 9, 9, 9 ), float3( 9, 9, 9 ), float3( 9, 9, 9 ), float3( 9, 9, 9 ), float3( 0.56, 0.636, 0.12 ), float3( 0.586, 0.691, 0.1125 ) };
	static const float4 Turrets[7] = { float4( 9, 9, 9, 9 ), float4( 9, 9, 9, 9 ), float4( 9, 9, 9, 9 ), float4( 9, 9, 9, 9 ), float4( 9, 9, 9, 9 ), float4( 0.2275, 0.6835, 0.7834, 9 ), float4( 0.282, 0.8125, 9, 9 ) };
	static const float Dome = 0.783;
	/// Wildfire: how far each heat reaches from amidships. Echo Sounder: the contacts (along the ship, across it in half beams).
	static const float Heat[5] = { 0.36, 0.28, 0.205, 0.135, 0.065 };
	static const float2 Blips[4] = { float2( 0.53, 0.78 ), float2( 0.63, -0.76 ), float2( 0.92, 0.1 ), float2( 0.13, -0.4 ) };

	/// Echo Sounder: how bright its lines are by themselves, so they still show at night.
	static const float Glow = 0.12;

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
		int c = clamp( int( CamoClass + 0.5 ), 0, 6 );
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
			// Koi: large patches, and a few spots over them. The offsets of the last two classes are picked so the red spreads along the ship.
			float2 s = float2( x * 6.8 + c * 7.3 + (c == 5 ? 60.6 : c == 6 ? 136.1 : 0.6), (top ? D + B - v : part > 3 ? D + B * 0.7 + h * 0.5 : h) * 4.3 + c * 3.1 );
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
			float size = c == 3 || c == 4 ? 0.034 : 0.052;
			float along = x * 2;
			float up = top ? B - abs( v ) : h;
			float z = frac( x * (c <= 1 || c == 5 ? 4 : 5) + 0.1 );
			float wave = z < 0.72 ? pow( z / 0.72, 1.6 ) : pow( (1 - z) / 0.28, 0.8 ); // long back, steep face
			float crest = top ? B * (0.16 + 0.62 * wave) : D * ((c == 4 || c == 6 ? 0.72 : 0.56) + 0.62 * wave);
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

	/// Where a turret stands that a point belongs to: the distance to its middle along the ship, forward positive as the turret faces,
	/// in thirtieths of half the beam. Directors, boats and other gear share the part, far from any turret.
	static float OnTurret( float x, int c )
	{
		float4 at = Turrets[c];
		float d = x - at.x;
		if ( abs( x - at.y ) < abs( d ) ) d = x - at.y;
		if ( abs( x - at.z ) < abs( d ) ) d = x - at.z;
		if ( abs( x - at.w ) < abs( d ) ) d = x - at.w;
		return d * 60 / Beam[c] * (x < 0.4 ? -1 : 1) * (c == 6 ? 1.3 : 1); // the frigate's guns are smaller
	}

	/// The patterns from Tiger on use more than two paints and blend them, so they return the colour itself (linear), and in w how much of
	/// it glows. Coordinates as in Cover; `over` runs from the centre line over the deck edge and down the side.
	/// The same maths, for hull and deck, is in Schiffe.Presentation.CamoMath.Rich.
	float4 Rich( float2 p, float3 own, float3 a, float3 b, float3 c3, float3 d4, float soft )
	{
		int k = int( CamoPattern + 0.5 );
		int c = clamp( int( CamoClass + 0.5 ), 0, 6 );
		int part = int( CamoPart + 0.5 );
		float x = p.x;
		float B = Beam[c];
		float D = DeckEdge[c];
		bool top = p.y < 0.42;
		float v = (0.25 - p.y) * 2;
		float h = (0.75 - p.y) * 2;
		float n = top ? abs( v ) / B : 1;
		float t = top ? 1 : h / D;
		float over = top ? abs( v ) : B + D - h;
		float sway = top ? v * (1 - n) : 0;
		float side = top && v < 0 ? 1 : 0;
		bool skin = part == 1 || part == 3;
		bool funnel = part == 4 && !top && h > FunnelBase[c] && (In( x, Funnels[c].x, Funnels[c].y ) || In( x, Funnels[c].z, Funnels[c].w ));
		bool bridge = part == 4 && !funnel && In( x, Bridge[c].x, Bridge[c].y ) && (top || h > Bridge[c].z);
		float2 gun = part == 5 ? float2( OnTurret( x, c ), top ? abs( v ) * 30 / B * (c == 6 ? 1.3 : 1) : 14 ) : 0;

		if ( k == 25 )
		{
			// Tiger: stripes grow in from the deck edge, inward and down the side alike, and leave the line of the back free.
			if ( part == 5 )
			{
				float reach = saturate( (gun.y - 2) / 12 );
				return float4( abs( frac( gun.x / 8 + side * 0.4 + 0.3 * reach ) - 0.5 ) < 0.24 * sqrt( reach ) ? a : own, 0 );
			}

			if ( part == 4 )
			{
				if ( funnel ) return float4( h > FunnelBase[c] + 0.02 && frac( (h - FunnelBase[c]) / 0.05 ) < 0.45 ? a : own, 0 );
				return float4( bridge ? b : lerp( own, a, 0.8 ), 0 );
			}

			float3 fur = !top && t < 0.54 + 0.08 * sin( x * 17 ) ? b : top && n < 0.2 * sqrt( max( 0, sin( x * 3.1416 ) ) ) ? lerp( own, a, 0.5 ) : own;
			float inward = top ? 1 - n : saturate( 1 - t );
			float cell = floor( x * 27 );
			for ( int i = -1; i <= 1; i++ )
			{
				float2 r = Hash2( float2( cell + i, 3 ) );
				float2 far = Hash2( float2( cell + i, 11 + side ) );
				float reach = top ? 0.5 + 0.36 * far.x : 0.45 + 0.45 * far.y;
				float at = (cell + i + 0.5 + (r.x - 0.5) * 0.35) / 27 - 0.02 * inward - 0.006 * sin( inward * 7 + cell + i );
				if ( inward < reach && abs( x - at ) < (0.0075 + 0.004 * r.y) * pow( 1 - inward / reach, 0.6 ) ) fur = a;
			}

			return float4( fur, 0 );
		}

		if ( k == 26 )
		{
			// Wildfire: jagged rings of heat around amidships, each with a scorched rim.
			float3 orange = lerp( b, c3, 0.35 );
			if ( part == 5 )
			{
				float q = gun.x + (top ? gun.y * 0.45 : 0);
				return float4( In( q, -9, 0 ) ? orange : In( q, 0, 4.5 ) ? c3 : own, 0 );
			}

			if ( part == 4 ) return float4( funnel && h > FunnelBase[c] + 0.09 ? c3 : bridge ? lerp( own, a, 0.8 ) : own, 0 );
			float3 heat = own;
			float along = x + sway * 0.35 - 0.47;
			for ( int i = 0; i < 5; i++ )
			{
				float2 r = Hash2( float2( i, along > 0 ? 5 : 8 ) );
				float zig = abs( frac( over / (0.075 + 0.02 * r.y) + r.x ) * 2 - 1 ) - 0.5;
				float edge = Heat[i] + zig * (0.05 - 0.005 * i);
				if ( abs( along ) < edge ) heat = i == 0 ? a : i == 1 ? b : i == 2 ? orange : i == 3 ? c3 : d4;
				else if ( abs( along ) < edge + 0.009 ) heat = own * 0.4;
			}

			return float4( heat, 0 );
		}

		if ( k == 27 )
		{
			// Echo Sounder: rings around the sonar dome, a sweep and a few contacts. The lines glow a little.
			if ( part == 5 )
			{
				float ring = length( float2( gun.x, gun.y ) );
				bool line = top && abs( gun.x ) < 15 && (abs( ring - 6.5 ) < 1 || min( gun.y, abs( gun.x ) ) < 0.7);
				return float4( line ? a : own, line ? 0.6 : 0 );
			}

			if ( part == 4 )
			{
				if ( funnel ) return h > FunnelBase[c] + 0.09 ? float4( a, 0.6 ) : float4( own * 0.25, 0 );
				return float4( bridge ? own * 0.4 : own, 0 );
			}

			float2 from = float2( (Dome - x) * 2, top ? v : over );
			float R = length( from );
			for ( int i = 0; i < 4; i++ )
			{
				float blip = length( float2( (x - Blips[i].x) * 2, v - Blips[i].y * B ) );
				if ( top && blip < 0.034 ) return blip < 0.019 ? float4( b, 1 ) : float4( lerp( own, a, 0.3 ), 0.3 );
			}

			float ring = max( 0, round( (R - 0.07) / 0.1 ) );
			float bold = ring - 4 * floor( ring / 4 ) == 3 ? 0.013 : 0.0075;
			float glow = abs( R - 0.07 - ring * 0.1 ) < bold ? max( 0.35, 1 - ring * 0.05 ) : 0;
			float turn = atan2( from.y, from.x ) - 0.12; // the sweep runs aft beside the casing, its trail outward
			if ( top && R * abs( turn ) < 0.007 ) glow = 1;
			else if ( top && turn > 0 && turn < 0.5 ) glow = max( glow, 0.32 * (1 - turn / 0.5) );
			return float4( lerp( own, a, glow ), glow );
		}

		if ( k == 28 )
		{
			// Frigatebird: feathers in offset rows, tips aft, the front ones on top; pale tail and breast, scarlet bow.
			if ( part == 5 ) return float4( In( gun.x, -15, -6 ) ? a : own, 0 );
			if ( part == 4 )
			{
				return float4( funnel ? (h > FunnelBase[c] + 0.09 ? b : own * 0.4) : bridge ? c3 : own, 0 );
			}

			float throat = x - (top ? 0.715 + 0.05 * n * n : 0.765 + 0.05 * (1 - t) * (1 - t));
			if ( throat > 0 )
			{
				return float4( throat < 0.02 ? b * 0.3 : abs( throat - 0.075 ) < 0.006 || abs( throat - 0.135 ) < 0.006 ? lerp( b, c3, 0.3 ) : b, 0 );
			}

			if ( top && x < 0.16 && abs( v ) < 0.26 * B * (1 - x / 0.16) ) return float4( c3, 0 );
			if ( !top && x > 0.46 && t < 0.72 * smoothstep( 0.46, 0.7, x ) ) return float4( c3, 0 );
			float2 s = float2( x / 0.05, over / ((B + D) / 3) );
			for ( int i = 2; i >= -1; i-- )
			{
				float row = floor( s.x ) + i;
				float odd = row - 2 * floor( row * 0.5 );
				float across = frac( s.y + odd * 0.5 + 0.5 ) - 0.5;
				float in_ = s.x - row + 0.8 * sqrt( max( 0, 1 - 4 * across * across ) );
				if ( in_ > 0 )
				{
					float3 plume = row - 3 * floor( row / 3 ) < 0.5 ? lerp( own, a, 0.3 ) : own;
					return float4( in_ < 0.15 ? a : plume, 0 );
				}
			}

			return float4( own, 0 );
		}

		if ( k == 29 )
		{
			// Tartan: the same sett along and across, so the checks carry on over the deck edge. Threads and twill fade with distance.
			if ( part == 5 ) return float4( In( gun.x, -4, 3 ) ? d4 : In( gun.x, 5.5, 7.5 ) ? c3 : own, 0 );
			if ( part == 4 ) return float4( funnel ? b : bridge ? d4 : own, 0 );
			const float sett = 0.3;
			float2 u = abs( frac( float2( x * 2, over ) / sett + float2( 0.2, 0 ) + 0.5 ) - 0.5 ) * 64; // 0 in the middle of a moss band, 32 between two
			float thread = saturate( 0.0045 / soft );
			float3 cloth = own;
			for ( int i = 0; i < 2; i++ )
			{
				float at = i == 0 ? u.y : u.x;
				cloth = lerp( cloth, a, at < 12 || In( at, 14.5, 17 ) ? (i == 0 ? 0.45 : 0.65) : 0 );
			}

			float2 cream = float2( abs( u.x - 29.5 ), abs( u.y - 29.5 ) );
			float2 gold = float2( abs( u.x - 21 ), abs( u.y - 21 ) );
			if ( min( cream.x, cream.y ) < 0.9 ) cloth = lerp( cloth, c3, thread );
			if ( min( gold.x, gold.y ) < 1.4 ) cloth = lerp( cloth, b, 0.5 + 0.5 * thread );
			float twill = frac( (x * 2 + over) / 0.02 ) < 0.3 ? 0.55 : 1;
			return float4( cloth * lerp( twill, 0.87, smoothstep( 0.0016, 0.0034, soft ) ), 0 );
		}

		// 30, Stained Glass: panes between thick lead lines, violet astern to amber at the bow; the part's own colour is the lead.
		if ( part == 4 ) return float4( funnel ? b : own, 0 );
		float size = part == 5 ? 0.045 : c == 6 || c == 2 ? 0.09 : 0.085;
		float2 s = float2( x * 2, top ? D + B - v : h ) / size + float2( c * 5.7, 2.3 );
		float2 cell = floor( s );
		float2 to[9];
		int near = 0;
		for ( int i = 0; i < 9; i++ )
		{
			float2 g = cell + float2( i % 3 - 1, i / 3 - 1 );
			to[i] = g + 0.14 + 0.72 * Hash2( g ) - s;
			if ( dot( to[i], to[i] ) < dot( to[near], to[near] ) ) near = i;
		}

		float rim = 9;
		for ( int i = 0; i < 9; i++ )
		{
			if ( i != near ) rim = min( rim, dot( 0.5 * (to[near] + to[i]), normalize( to[i] - to[near] ) ) );
		}

		if ( rim < (part == 5 ? 0.09 : 0.06) ) return float4( part == 5 ? own : own * 0.6, 0 );
		float2 id = cell + float2( near % 3 - 1, near / 3 - 1 );
		float2 r = Hash2( id + 29 );
		float hue = part == 5 ? floor( r.x * 6 + 2 ) : clamp( floor( ((id.x - c * 5.7 + 0.5) * size * 0.5) * 6 + r.x * 2.6 - 0.3 ), 0, 7 );
		float3 pane = hue < 1 ? a * float3( 0.35, 0.8, 0.65 ) : hue < 2 ? a : hue < 3 ? lerp( a, b, 0.5 ) : hue < 4 ? b : hue < 5 ? c3 : hue < 6 ? lerp( b, d4, 0.45 ) : hue < 7 ? d4 : lerp( d4, float3( 0.7, 0.7, 0.7 ), 0.2 );
		return float4( pane * (0.85 + 0.3 * smoothstep( 0.06, 0.4, rim )), 0 );
	}

	/// Eight samples spread over exactly the screen pixel (right and down: its edges in Skin coordinates), so thin lines stay sharp.
	float4 RichCovers( float2 uv, float2 right, float2 down, float3 own, float3 a, float3 b, float3 c, float3 d )
	{
		float soft = max( length( right ), length( down ) );
		float4 sum = 0;
		for ( int i = 0; i < 8; i++ )
		{
			int across = (i * 3 + 1) % 8;
			sum += Rich( uv + right * ((i + 0.5) / 8 - 0.5) + down * ((across + 0.5) / 8 - 0.5), own, a, b, c, d, soft ) * 0.125;
		}

		return sum;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float3 paint = i.VertexTint.rgb;
		float3 glow = 0;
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
			else if ( CamoPattern > 24.5 )
			{
				float2 right = ddx( i.Uv2 );
				float2 down = ddy( i.Uv2 );
				if ( kSampleWithGradients || i.Gradients )
				{
					// No hardware derivatives here: about a pixel at 1080p.
					right = float2( i.ViewDistance * 0.00000012, 0 );
					down = right.yx;
				}

				float4 rich = RichCovers( i.Uv2, right, down, paint, a, b, SrgbGammaToLinear( CamoColorC ), SrgbGammaToLinear( CamoColorD ) );
				paint = rich.rgb;
				glow = rich.rgb * rich.w * Glow;
			}
			else
			{
				float2 m = Covers( i.Uv2, soft );
				paint = paint * (1 - m.x - m.y) + a * m.x + b * m.y;
			}
		}

		float3 detail = i.Sample( Color, i.Uv ).rgb;
		o.Albedo = detail * paint;
		o.Emission = detail * glow;
		o.Opacity = 1;
		o.Roughness = PaintRoughness;
		o.Metalness = PaintMetalness;
		o.AmbientOcclusion = 1;
	}
}
