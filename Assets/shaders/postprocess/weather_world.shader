// Schiffe Versenken weather over the whole view (WeatherScreen.cs, docs/tech/features/weather-screen.md), drawn after the
// translucent pass so the grade, bloom and tonemap still apply to it:
//  - cloud shadows: a soft cloud field on the sea plane drifts with the wind; it darkens what lies under a cloud and lifts the gaps
//    (sun breaks, warm) so the average light stays where the conditions put it. Coverage follows the weather's cloud cover.
//  - low cloud: two thin layers of torn cloud (scud) between the camera and the sea, drifting faster than the shadows.
//  - rain: drops falling through the air between the camera and the sea, in layers at fixed heights (cells grow with the distance
//    from the camera, so near drops are big, long and fast on screen and far ones fine), leaning with the wind, drawn in perspective
//    (the streaks point at the spot below the camera) and hidden behind ships and islands. The whole layout grows in steps as the
//    view widens, so a zoomed-out view isn't filled with specks. Gusts cross the sea and bend the rain; bands of heavy rain with thin
//    rain between them drift with the wind; small splashes on the sea.
// HEADER: Description = "Schiffe weather: cloud shadows, low cloud and rain over the whole view";

import sbox.post.v1;

public struct WeatherWorld : IPostProcess
{
	// Shared
	float SeaLevel;
	float Flash;

	// Cloud shadows
	float2 CloudOffset;
	float CloudScale = 30000;
	float CloudCover;
	float CloudShadow;
	float3 SunBreakTint = 1;

	// Low cloud
	float LowCloud;
	float LowCloudHeight = 9000;
	float2 LowCloudOffset;
	float3 LowCloudColor = 0.5;

	// Rain
	float Rain;
	float Snow; // 1: the drops are snowflakes, short, slow and swaying
	float RainFall;
	float2 RainShear;
	float2 CurtainOffset;
	float2 GustOffset;
	float RainGust = 0.5;
	float RainScale = 1;
	float RainScaleNext = 1;
	float RainBlend;
	float3 RainColor = 0.6;
	float RainSlabs = 8;
	float RainPerCell = 1;
	float RainTop = 30000;
	float Cheap;
	float SplashTime;

	public float4 Shade( PostInput i )
	{
		float4 source = i.Scene( i.Uv );
		float3 color = source.rgb;

		// Where the pixel's ray meets the world: the depth buffer, or the sea plane when that is nearer (the water draws no depth).
		float3 cam = g_vCameraPositionWs.xyz;
		float3 hit = i.WorldPosition( i.Uv );
		float3 ray = hit - cam;
		float dist = length( ray );
		float3 dir = ray / max( dist, 0.001 );
		float pixelAngle = max( length( ddx( dir ) ), length( ddy( dir ) ) );
		bool sea = false;
		if ( dir.z < -0.0001 )
		{
			float t = (SeaLevel - cam.z) / dir.z;
			if ( t < dist + 4 )
			{
				dist = t;
				hit = cam + dir * t;
				sea = true;
			}
		}

		if ( CloudShadow > 0.001 && dir.z < 0 )
		{
			color *= CloudLight( hit.xy );
		}

		if ( Rain > 0.001 && sea && Snow < 0.5 )
		{
			color += Splashes( hit.xy, dist ) * (0.35 + 0.9 * Curtain( hit.xy )) * RainColor * (0.55 + 1.4 * Flash);
		}

		if ( LowCloud > 0.001 )
		{
			if ( Cheap < 0.5 )
			{
				color = LowCloudLayer( color, cam, dir, dist, LowCloudHeight * 1.45, 0.62, float2( 17.3, -4.1 ), 0.7 );
			}

			color = LowCloudLayer( color, cam, dir, dist, LowCloudHeight, 1.0, float2( 0, 0 ), 1.0 );
		}

		if ( Rain > 0.001 )
		{
			color = RainField( i, color, cam, dir, dist, pixelAngle );
		}

		return float4( color, source.a );
	}

	// Light under the cloud field at a point of the sea, around 1: below under thick cloud, above in the gaps.
	float3 CloudLight( float2 xy )
	{
		float2 p = xy / CloudScale + CloudOffset;
		float n = Fbm( p, 5 );
		// Even a closed deck keeps a third of the sea in the gaps, or there would be no light to move.
		float cover = clamp( CloudCover, 0.06, 0.62 );
		float cloud = smoothstep( 1 - cover - 0.16, 1 - cover + 0.2, n );
		// Thick cores are darker than the cloud's thin edges.
		cloud *= 0.8 + 0.2 * smoothstep( 0.5, 0.85, Fbm( p * 2.3 + 7.1, 3 ) );
		float shade = 1 - CloudShadow * cloud;
		float mean = 1 - CloudShadow * cover * 0.9;
		float3 light = shade / mean;
		// The gaps of a closed deck are where the sun breaks through: a little warmer.
		float gap = (1 - cloud) * smoothstep( 0.3, 0.6, cover );
		return light * lerp( 1, SunBreakTint, gap );
	}

	// One layer of low cloud at a height: drawn where the view ray crosses that height before it meets the world.
	float3 LowCloudLayer( float3 color, float3 cam, float3 dir, float dist, float height, float scale, float2 shift, float amount )
	{
		if ( cam.z <= height || dir.z >= -0.0001 )
		{
			return color;
		}

		float t = (height - cam.z) / dir.z;
		if ( t > dist )
		{
			return color;
		}

		float2 p = (cam.xy + dir.xy * t) / (CloudScale * 0.42 * scale) + LowCloudOffset * (1.25 / scale) + shift;
		// Torn: stretched along the drift, a warped field, thresholded high so most of the view stays clear.
		float2 warp = Cheap > 0.5 ? 0 : float2( Fbm( p * 0.7 + 3.3, 3 ), Fbm( p * 0.7 - 5.9, 3 ) ) - 0.5;
		float n = Fbm( p + warp * 1.6, 5 );
		float density = smoothstep( 0.6, 0.9, n + 0.12 * LowCloud ) * LowCloud * amount;
		// Lit from above: the side towards the light is brighter than the belly.
		float relief = Cheap > 0.5 ? 0 : Fbm( p + warp * 1.6 + float2( 0.05, 0.05 ), 4 ) - n;
		float3 c = LowCloudColor * (0.92 - 2.5 * relief) * (1 + 1.8 * Flash);
		return lerp( color, c, saturate( density ) * 0.6 );
	}

	// Rings and specks where drops hit the sea, on a world grid so they stay put as the camera moves.
	float Splashes( float2 xy, float dist )
	{
		float total = 0;
		[unroll]
		for ( int k = 0; k < 2; k++ )
		{
			float cell = k == 0 ? 520 : 760;
			float2 p = xy / cell + k * 0.37;
			float2 id = floor( p );
			float2 f = frac( p ) - 0.5;
			float h = Hash21( id + k * 19.1 );
			if ( h > 0.25 + 0.6 * Rain )
			{
				continue;
			}

			float life = frac( SplashTime * (1.4 + 0.8 * h) + h * 11.7 );
			float2 at = float2( Hash21( id + 3.3 ), Hash21( id + 8.1 ) ) - 0.5;
			float r = length( f - at * 0.6 );
			float radius = 0.08 + 0.32 * life;
			float width = max( 0.06, fwidth( r ) * 1.2 );
			float ring = 1 - smoothstep( 0, width, abs( r - radius ) );
			float speck = (1 - smoothstep( 0, max( 0.08, fwidth( r ) ), r )) * step( life, 0.12 );
			total += (ring * 0.55 + speck) * (1 - life) * (1 - life);
		}

		// Fade out where a cell is smaller than a couple of pixels: it would only shimmer.
		float sharp = 1 - smoothstep( 0.9, 1.6, fwidth( xy.x / 520 ) * 4 );
		return total * Rain * 0.22 * sharp;
	}

	// Curtains of heavier rain: a field on the ground plan, 0 between showers, 1 in the thick of one. Broad showers with smaller,
	// faster squalls inside them, so the edges never stand still. Contrast is high: thin rain between them is what makes them read.
	float Curtain( float2 xy )
	{
		float broad = Fbm( xy / 26000 - CurtainOffset, 3 );
		float squall = ValueNoise( xy / 8500 - CurtainOffset * 4.6 + 31.7 );
		return smoothstep( 0.32, 0.62, broad * 0.72 + squall * 0.28 );
	}

	// The wind's lean at a place: gusts travel over the sea, strengthen or slacken the lean (from nearly upright to strong) and swing it
	// to the side. The noise is stretched because its middle values are by far the most common, and layers differ a little (`layer`).
	float2 GustShear( float2 xy, float layer, out float gust )
	{
		float2 p = xy / 11000 - GustOffset + layer * 0.09;
		gust = clamp( ValueNoise( p ) * 3 - 1.5, -1, 1 );
		float swing = clamp( ValueNoise( p * 0.8 + 47.3 ) * 3 - 1.5, -1, 1 );
		return RainShear * (1 + RainGust * gust) + float2( -RainShear.y, RainShear.x ) * (RainGust * 0.6 * swing);
	}

	// Rain in the air: in each layer every cell holds one drop on a vertical line (sheared by the wind) that falls through the layer
	// and wraps round. A pixel sees a drop where its ray passes the line within the drop's radius and inside the drop's streak.
	// `scale` sizes the whole layout (heights, cells, streaks, speed): the picture from twice as high keeps the drop count of the near
	// view instead of four times as many. Adds to rain, bend and veil (xyz), weighted by `amount`.
	float3 RainLayers( float3 cam, float3 dir, float dist, float pixelAngle, float scale, float amount )
	{
		const float shutter = 0.15;
		bool snow = Snow > 0.5;
		float fallSpeed = (snow ? 800 : 5200) * scale;
		float radius = (snow ? 17 : 9) * sqrt( scale );
		float top = RainTop * scale;
		// Wider views keep somewhat more, smaller drops than the near view.
		float fine = pow( scale, -0.25 );
		int slabs = (int)RainSlabs;
		int perCell = (int)RainPerCell;
		float rain = 0;
		float bend = 0;
		float veil = 0;
		[loop]
		for ( int k = 0; k < slabs; k++ )
		{
			// Near layers first: depth below the top falls off geometrically, so the layers are evenly spread on screen.
			float f = slabs > 1 ? k / (float)(slabs - 1) : 0;
			float below = top * 0.16 * pow( 5.4, f );
			float h = SeaLevel + top - below;
			float cell = max( 285 * scale, 0.08 * below ) * fine;
			float thick = cell * 0.85;
			float len = snow ? radius * 2.2 : min( fallSpeed * shutter, thick * 0.85 );
			if ( cam.z < h + thick * 0.5 || h - thick * 0.5 < SeaLevel )
			{
				continue;
			}

			float tMid = (h - cam.z) / dir.z;
			if ( tMid > dist + thick * 2 )
			{
				continue;
			}

			// The wind leans the drops: shear the plan so each drop's path is vertical. The shift is zero at the layer's middle, so a
			// gust tilts the paths there without making the drops jump, and `mid` is the same place with or without it.
			float2 mid = cam.xy + dir.xy * tMid;
			float gust;
			float2 shear = GustShear( mid, k, gust );
			float2 camS = cam.xy + shear * (cam.z - h);
			float2 dirS = dir.xy + shear * dir.z;
			float showers = Curtain( mid );
			veil += showers * 0.75;
			// A lull thins the rain but never stops it: one can cover the whole view, and a storm must not look dry.
			float share = (0.62 + 0.38 * Rain) * lerp( 0.25 + 0.2 * Rain, 1.15, showers ) * (1 + 0.17 * RainGust * gust);
			float dd = max( dot( dirS, dirS ), 1e-6 );
			float pix = tMid * pixelAngle;
			float width = max( radius, pix * 0.6 );
			// Drops thinner than a pixel fade rather than fatten.
			float weight = saturate( radius / (pix * 0.6) ) * 0.3 + 0.7;
			// Only the cells whose drops the ray can pass inside this layer: the ray's stretch through the layer on the plan,
			// widened by the drop's width; a drop sits within 0.2..0.8 of its cell.
			float2 reach = abs( dirS ) * (thick * 0.5 / -dir.z) + width + pix;
			int2 lo = (int2)ceil( (mid - reach) / cell - 0.8 );
			int2 hi = min( (int2)floor( (mid + reach) / cell - 0.2 ), lo + 3 );
			[loop]
			for ( int cy = lo.y; cy <= hi.y; cy++ )
			{
				[loop]
				for ( int cx = lo.x; cx <= hi.x; cx++ )
				{
					float2 id = float2( cx, cy );
					[loop]
					for ( int j = 0; j < perCell; j++ )
					{
						float seed = k * 37.1 + j * 101.3;
						// Drops fade in and out as a shower passes over them.
						float present = saturate( (share - Hash21( id + seed )) * 8 );
						if ( present <= 0 )
						{
							continue;
						}

						float2 q = (id + 0.5 + (float2( Hash21( id + seed + 3.7 ), Hash21( id + seed + 8.9 ) ) - 0.5) * 0.6) * cell;
						if ( snow )
						{
							// Flakes sway as they fall, each at its own pace; the cell's margin (0.2) leaves room for it.
							float phase = Hash21( id + seed + 6.1 ) * 6.28;
							q += float2( sin( RainFall * 0.9 + phase ), cos( RainFall * 0.7 + phase * 1.7 ) ) * cell * 0.09;
						}

						float t = dot( q - camS, dirS ) / dd;
						if ( t <= 0 || t > dist )
						{
							continue;
						}

						float2 off = camS + dirS * t - q;
						float d = length( off );
						if ( d > width + pix )
						{
							continue;
						}

						// The streak: its head (lowest point) falls through the layer; it is brightest at the head.
						float z = cam.z + dir.z * t;
						if ( snow )
						{
							len = max( len, 2 * (width + pix) ); // round, also where a flake is smaller than a pixel
						}

						float streak = len * (0.55 + 0.45 * Hash21( id + seed + 2.9 ));
						float cycle = thick + len;
						float speed = fallSpeed * (0.85 + 0.3 * Hash21( id + seed + 1.3 ));
						float head = h + thick * 0.5 - frac( Hash21( id + seed + 5.5 ) + RainFall * speed / cycle ) * cycle;
						float along = (z - head) / streak;
						if ( along < 0 || along > 1 )
						{
							continue;
						}

						float edge = smoothstep( 0, 0.2, (z - (h - thick * 0.5)) / thick ) * (1 - smoothstep( 0.8, 1, (z - (h - thick * 0.5)) / thick ));
						float body = (1 - along) * smoothstep( 0, 0.12, along ) * 1.6;
						float across = 1 - smoothstep( width * 0.35, width + pix * 0.5, d );
						if ( snow )
						{
							float2 round = float2( d / (width + pix), along * 2 - 1 );
							body = 1.3 * (1 - smoothstep( 0.35, 1, length( round ) ));
							across = 1;
						}

						// Drops right in front of the lens would be huge, soft smears: let them go.
						float a = across * body * edge * weight * present * (0.8 + 0.35 * showers) * smoothstep( 1500 * scale, 5000 * scale, t );
						rain += a;
						bend += a * sign( dot( off, float2( -dirS.y, dirS.x ) ) );
					}
				}
			}
		}

		return float3( rain, bend, veil / max( slabs, 1 ) ) * amount;
	}

	// The rain over a pixel: one layout, or two crossfading while the camera moves from one step of the view's size to the next.
	float3 RainField( PostInput i, float3 color, float3 cam, float3 dir, float dist, float pixelAngle )
	{
		if ( dir.z > -0.02 )
		{
			return color;
		}

		float3 sum = 0;
		if ( RainBlend < 0.999 )
		{
			sum += RainLayers( cam, dir, dist, pixelAngle, RainScale, 1 - RainBlend );
		}

		if ( RainBlend > 0.001 )
		{
			sum += RainLayers( cam, dir, dist, pixelAngle, RainScaleNext, RainBlend );
		}

		float rain = saturate( sum.x );
		float bend = sum.y;
		float pixel = 1 / max( g_vViewportSize.y, 1 );
		// A drop bends the light behind it a little and catches the sky: brighter than what it falls across.
		float3 behind = i.SceneColor( i.Uv + float2( bend * pixel * 2, 0 ) );
		float3 lit = max( behind * 1.12, RainColor * (1.25 + 1.3 * Flash) );
		float3 streaked = lerp( color, lit, rain * (0.5 + 0.3 * Rain) );
		if ( Snow > 0.5 )
		{
			streaked = lerp( color, RainColor * (2.1 + 1.3 * Flash), rain * (0.6 + 0.3 * Rain) ); // flakes hide what is behind them
		}

		// Under a shower the air itself greys: the curtains read as slanting veils drifting over the sea.
		float shower = saturate( sum.z );
		return lerp( streaked, RainColor * (1 + 0.8 * Flash), (0.02 + 0.24 * shower) * Rain );
	}
}

float Hash11( float x )
{
	uint h = asuint( x ) * 0x9e3779b9u;
	h ^= h >> 16;
	h *= 0x7feb352du;
	h ^= h >> 15;
	return float( h >> 8 ) / 16777216.0;
}

float Hash21( float2 p )
{
	uint h = asuint( p.x ) * 0x9e3779b9u + asuint( p.y ) * 0x85ebca6bu;
	h ^= h >> 16;
	h *= 0x7feb352du;
	h ^= h >> 15;
	h *= 0x846ca68bu;
	h ^= h >> 16;
	return float( h >> 8 ) / 16777216.0;
}

float ValueNoise( float2 p )
{
	float2 i = floor( p );
	float2 f = frac( p );
	float2 u = f * f * (3 - 2 * f);
	float a = Hash21( i );
	float b = Hash21( i + float2( 1, 0 ) );
	float c = Hash21( i + float2( 0, 1 ) );
	float d = Hash21( i + float2( 1, 1 ) );
	return lerp( lerp( a, b, u.x ), lerp( c, d, u.x ), u.y );
}

float Fbm( float2 p, int octaves )
{
	float sum = 0;
	float amp = 0.5;
	float norm = 0;
	[loop]
	for ( int o = 0; o < octaves; o++ )
	{
		sum += ValueNoise( p ) * amp;
		norm += amp;
		p = float2( p.x * 1.62 - p.y * 1.18, p.x * 1.18 + p.y * 1.62 ) + 11.3;
		amp *= 0.5;
	}

	return sum / norm;
}
