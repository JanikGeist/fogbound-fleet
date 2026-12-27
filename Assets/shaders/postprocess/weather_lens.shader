// Schiffe Versenken rain on the lens (WeatherScreen.cs, docs/tech/features/weather-screen.md), drawn after the post-process stack
// and before the UI: small beads that land, sit and dry up, and a few larger drops that slide down in fits and starts and leave
// a trail of beads. Each drop is a little lens: it shows the picture behind it bent and flipped, with a dark rim and a glint.
// None in the middle of the screen, where the board is, more towards the edges.
// HEADER: Description = "Schiffe weather: water drops on the lens";

import sbox.post.v1;

public struct WeatherLens : IPostProcess
{
	float Drops;
	float DropTime;
	float Sliders = 1;
	float Snow; // 1: snowflakes land instead of drops, melt into a drop and dry up

	public float4 Shade( PostInput i )
	{
		float aspect = g_vViewportSize.x / max( g_vViewportSize.y, 1 );
		float2 uv = float2( i.Uv.x * aspect, i.Uv.y );
		float2 centre = (i.Uv - 0.5) * float2( aspect, 1 );
		float edge = smoothstep( 0.2, 0.75, length( centre ) );

		// x, y: the bend; z: coverage; w: rim
		float4 acc = 0;
		float ice = 0;
		if ( Snow > 0.5 )
		{
			Flakes( uv, 8, 0.0, 0.3, acc, ice );
			Flakes( uv + 0.21, 14, 4.7, 0.22, acc, ice );
			Flakes( uv + 0.37, 23, 9.3, 0.14, acc, ice );
		}
		else
		{
			Beads( uv, 11, 0.0, 0.22, acc );
			Beads( uv + 0.21, 19, 4.7, 0.14, acc );
			Beads( uv + 0.37, 34, 9.3, 0.08, acc );
		}

		if ( Sliders > 0.5 )
		{
			Slide( uv, 7, 2.1, acc );
			Slide( uv + float2( 0.051, 0 ), 11, 6.3, acc );
		}

		float amount = saturate( Drops ) * edge;
		float2 bend = acc.xy * amount;
		float4 source = i.Scene( i.Uv );
		float3 through = i.SceneColor( i.Uv - bend * 1.6 );
		float cover = saturate( acc.z ) * amount;
		// A drop is a little brighter than what it shows (it gathers light), its rim a little darker.
		float3 drop = through * (1.06 - 0.32 * saturate( acc.w ));
		// The glint: on the drop's upper left, where the light catches it.
		float glint = saturate( dot( normalize( acc.xy + 0.00001 ), float2( 0.6, 0.8 ) ) ) * saturate( acc.w ) * 0.25;
		drop += glint;
		float3 color = lerp( source.rgb, drop, cover );
		// Ice crystals are white, but only as bright as the picture allows: they catch the light around them.
		float3 white = max( through * 1.5, 0.35 + 0.45 * dot( through, float3( 0.3, 0.59, 0.11 ) ) );
		return float4( lerp( color, white, saturate( ice ) * amount * 0.8 ), source.a );
	}

	// One grid of beads: in some cells a drop lands, sits a while and dries up.
	void Beads( float2 uv, float cells, float seed, float share, inout float4 acc )
	{
		float2 p = uv * cells;
		float2 id = floor( p );
		float2 f = frac( p ) - 0.5;
		float h = Hash21( id + seed );
		if ( h > share * saturate( Drops * 1.3 ) )
		{
			return;
		}

		float period = 9 + 9 * Hash21( id + seed + 1.3 );
		float life = frac( DropTime / period + Hash21( id + seed + 4.4 ) );
		float fade = smoothstep( 0, 0.015, life ) * (1 - smoothstep( 0.6, 1, life ));
		float2 at = (float2( Hash21( id + seed + 7.7 ), Hash21( id + seed + 9.1 ) ) - 0.5) * 0.55;
		float radius = (0.08 + 0.17 * Hash21( id + seed + 2.2 )) * (0.55 + 0.45 * fade);
		Drop( (f - at) / radius, radius / cells, fade, acc );
	}

	// Flakes on the lens: one lands in some cells, stays a crystal for a while, melts from the tips inward into a drop, which dries up.
	void Flakes( float2 uv, float cells, float seed, float share, inout float4 acc, inout float ice )
	{
		float2 p = uv * cells;
		float2 cell = floor( p );
		float period = 10 + 8 * Hash21( cell + seed + 1.3 );
		float t = DropTime / period + Hash21( cell + seed + 4.4 );
		float life = frac( t );
		// Another flake in another place each time round.
		float2 id = cell + seed + floor( t ) * 17.3;
		if ( Hash21( id ) > share * saturate( Drops * 1.3 ) )
		{
			return;
		}

		float2 at = (float2( Hash21( id + 7.7 ), Hash21( id + 9.1 ) ) - 0.5) * 0.45;
		float radius = 0.13 + 0.13 * Hash21( id + 2.2 );
		float2 d = (frac( p ) - 0.5 - at) / radius;
		float melt = smoothstep( 0.25, 0.7, life );
		float land = smoothstep( 0, 0.012, life );
		float gone = 1 - smoothstep( 0.8, 1, life );

		// The water: a drop that gathers under the shrinking crystal.
		float water = 0.55 * smoothstep( 0.2, 0.75, life ) * (0.6 + 0.4 * gone);
		if ( water > 0.01 )
		{
			Drop( d / water, radius * water / cells, gone, acc );
		}

		if ( melt < 0.999 )
		{
			float pixel = cells / (radius * max( g_vViewportSize.y, 1 ));
			ice = max( ice, Crystal( d, Hash21( id + 5.2 ) * 6.28, melt, pixel ) * land * (1 - smoothstep( 0.75, 1, melt )) );
		}
	}

	// A six-armed crystal, 1 across from the middle to the tips; melting shortens and thickens the arms until only a blob is left.
	float Crystal( float2 d, float turn, float melt, float pixel )
	{
		float size = 1 - 0.6 * melt;
		float r = length( d ) / size;
		if ( r > 1.1 )
		{
			return 0;
		}

		const float sixth = 1.0471976;
		float a = atan2( d.y, d.x ) + turn;
		a = abs( a - sixth * round( a / sixth ) );
		float2 q = float2( cos( a ), sin( a ) ) * r; // x along the nearest arm, y away from it
		float soft = pixel / size + 0.03 + 0.12 * melt;
		float width = 0.045 + 0.13 * melt;
		float arm = (1 - smoothstep( width, width + soft, q.y )) * (1 - smoothstep( 0.95, 1.05, q.x ));
		// Two pairs of side branches, at 60 degrees to the arm.
		float branch = 0;
		for ( int k = 0; k < 2; k++ )
		{
			float2 b = q - float2( 0.4 + 0.27 * k, 0 );
			float along = b.x * 0.5 + b.y * 0.866;
			float off = abs( b.y * 0.5 - b.x * 0.866 );
			branch = max( branch, (1 - smoothstep( width * 0.8, width * 0.8 + soft, off )) * step( 0, along ) * (1 - smoothstep( 0.24 - 0.07 * k, 0.3 - 0.07 * k, along )) );
		}

		float core = 1 - smoothstep( 0.16 + 0.3 * melt, 0.16 + 0.3 * melt + soft, r );
		return max( core * 0.8, max( arm, branch * (1 - melt) ) );
	}

	// Larger drops that run down the screen in fits and starts and leave beads behind.
	void Slide( float2 uv, float columns, float seed, inout float4 acc )
	{
		float colX = uv.x * columns;
		float col = floor( colX );
		float h = Hash21( float2( col, seed ) );
		if ( h > 0.5 * saturate( Drops * 1.4 - 0.3 ) )
		{
			return;
		}

		float period = 5 + 6 * Hash21( float2( col, seed + 3.1 ) );
		float t = DropTime / period + h * 7;
		float cycle = floor( t );
		float phase = frac( t );
		// Stop and go: six surges a run, each eased in and out.
		float surge = phase * 6;
		float yHead = (floor( surge ) + pow( smoothstep( 0, 1, frac( surge ) ), 2.5 )) / 6 * 1.4 - 0.2;
		float wander = Hash21( float2( col, cycle + seed ) );
		float radius = (0.16 + 0.1 * wander) / columns;
		float fx = frac( colX ) - 0.5;
		// The path wanders a little sideways as it runs.
		float pathX = (wander - 0.5) * 0.4 + 0.06 * sin( uv.y * 23 + wander * 40 );
		float2 d = float2( (fx - pathX) / columns, uv.y - yHead );
		d.y *= d.y > 0 ? 0.75 : 1.2; // heavier at the bottom
		Drop( d / radius, radius, 1, acc );

		// The trail: beads left behind on the path, smaller and fewer the older they are.
		float behind = yHead - uv.y;
		if ( behind > 0 && behind < 0.4 )
		{
			float step = radius * 2.4;
			float k = floor( uv.y / step );
			float age = behind / 0.4;
			if ( Hash21( float2( col * 3.1 + seed, k ) ) < 0.75 - 0.5 * age )
			{
				float2 b = float2( (fx - pathX) / columns, frac( uv.y / step ) * step - step * 0.5 );
				float r = radius * (0.32 - 0.18 * age) * (0.7 + 0.6 * Hash21( float2( k, col ) ));
				Drop( b / r, r, 1 - age, acc );
			}
		}
	}

	// A round drop: d is the position across it (1 at the rim), size its radius in screen units.
	void Drop( float2 d, float size, float fade, inout float4 acc )
	{
		float r = length( d );
		if ( r >= 1 || fade <= 0 )
		{
			return;
		}

		float body = (1 - smoothstep( 0.82, 1, r )) * fade;
		// A lens: the bend grows towards the rim, where the surface is steepest.
		acc.xy += d * size * (0.6 + 1.6 * r * r) * body;
		acc.z = max( acc.z, body );
		acc.w = max( acc.w, smoothstep( 0.55, 0.95, r ) * body );
	}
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
