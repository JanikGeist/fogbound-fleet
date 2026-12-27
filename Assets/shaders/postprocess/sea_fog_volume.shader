// Schiffe: the sea fog over enemy waters (SeaFog.cs, SeaFogScreen.cs, docs/tech/features/sea-fog.md, ADR-0033), a full-screen pass
// after the translucent pass and before the weather. Each view ray is followed through a low volume of fog down to the sea or to
// whatever stands in the fog, so masts, buoys and islands rise out of it. The banks drift with the wind and shade themselves.
// Where fog may lie comes from the cover map alone (public shots, never a fleet). The ocean shader reads the same map, with the same
// frayed edge (OceanFogCalmAt).
// HEADER: Description = "Schiffe sea fog: a drifting volume over enemy waters";

import sbox.post.v1;

static const float BankSize = 70400;  // world units one tile of the noise spans: banks about 5 cells wide
static const float MistSize = 17000;  // heaps of mist about a cell wide, longer along the wind

public struct SeaFogVolume : IPostProcess
{
	Texture2D Cover;   // r: fog over the sea, g: fog drawn here (thinner over the labels)
	Texture2D Noise;   // tiling cloud noise
	Texture2D Glow;    // light of lamps and fires in the fog, over the grid and GlowPad cells around it
	float GlowPad;
	float4 Frame;      // the grid's centre (world xy), 1 / cell size, height of the mean sea
	float4 Grid;       // rows, columns, cells of fine margin, cells of coarse reach
	float4 Texels;     // texels per cell: fine, coarse
	float3 Tint;
	float4 Drift;      // how far the banks (xy) and the mist (zw) have drifted, world units
	float4 Shape;      // height of the highest banks, thickness, steps, contrast of the light
	float4 Light;      // horizontal directions: towards the sun (xy), of the wind (zw)

	float NoiseAt( float2 p, float size )
	{
		return Noise.SampleLevel( g_sBilinearWrap, p / size, 0 ).r;
	}

	/// Texel of a cell coordinate along one axis (SeaFog.AxisCells inverted), as OceanFogTexel in the ocean shader.
	float Texel( float cell, float cells )
	{
		float inner = clamp( cell, -Grid.z, cells + Grid.z );
		return (inner + Grid.z) * Texels.x + (cell - inner + Grid.w) * Texels.y;
	}

	/// The cover drawn at a point of the board (world xy).
	float Veil( float2 xy )
	{
		float2 cell = Grid.xy * 0.5 - (xy - Frame.xy) * Frame.z;
		float2 texel = float2( Texel( cell.x, Grid.x ), Texel( cell.y, Grid.y ) );
		float2 size = Grid.xy * Texels.x + 2 * (Grid.z * Texels.x + Grid.w * Texels.y);
		float2 cover = Cover.SampleLevel( g_sBilinearClamp, texel / size, 0 ).rg;
		return cover.g * smoothstep( 0.32, 0.8, cover.r ); // a cleared cell is clear to its edge, as the calm sea under it
	}

	/// Light of the lamps and fires at a point of the board.
	float3 GlowAt( float2 xy )
	{
		float2 cell = Grid.xy * 0.5 - (xy - Frame.xy) * Frame.z;
		float2 uv = (cell + GlowPad) / (Grid.xy + 2 * GlowPad);
		return any( uv < 0 ) || any( uv > 1 ) ? 0 : Glow.SampleLevel( g_sBilinearClamp, uv, 0 ).rgb;
	}

	/// Density at a world xy and a height (0 at the sea, 1 at the highest banks). Solid low down, torn into strands towards the edges.
	float Banks( float2 p, float height, float strands )
	{
		float bank = NoiseAt( p - Drift.xy, BankSize );
		float2 q = p - Drift.zw + (bank - 0.5) * 3000;
		q = float2( dot( q, Light.zw ) * 0.75, dot( q, float2( -Light.w, Light.z ) ) ); // drawn out along the wind
		float mist = NoiseAt( q, MistSize );
		float top = lerp( 0.12, 0.8, smoothstep( 0.25, 0.75, bank ) ) + (mist - 0.5) * 0.85;
		float body = max( saturate( (top - height) * 2.4 ), saturate( (0.28 - height) * 4 ) * 0.6 ); // a low haze closes the gaps
		if ( strands <= 0 || body <= 0 )
			return body;

		float2 fine = q + height * float2( 500, -400 );
		float torn = NoiseAt( fine + 900, 4700 ) * 0.6 + NoiseAt( fine.yx, 1900 ) * 0.4;
		float loss = (1 - torn) * strands * saturate( 0.4 + height * 1.8 ); // eats the edges, leaves the cores
		return saturate( (body - loss) / max( 1 - loss, 0.1 ) );
	}

	public float4 Shade( PostInput i )
	{
		float4 source = i.Scene( i.Uv );
		float3 cam = g_vCameraPositionWs.xyz;
		float3 hit = i.WorldPosition( i.Uv );
		float3 ray = hit - cam;
		float dist = length( ray );
		float3 dir = ray / max( dist, 0.001 );
		if ( dir.z > -0.01 || cam.z <= Frame.w )
			return source;

		// The ray leaves the fog at the sea (the water draws no depth) or at what stands in front of it.
		float toSea = (Frame.w - cam.z) / dir.z;
		float2 sea = cam.xy + dir.xy * toSea;
		float end = min( dist, toSea );
		float start = max( (Frame.w + Shape.x - cam.z) / dir.z, 0 );
		if ( end <= start )
			return source;

		// Frayed by the drifting mist, at most about a tenth of a cell. The same in the ocean shader.
		float2 fray = (float2( NoiseAt( sea - Drift.zw, 6000 ), NoiseAt( sea.yx - Drift.wz + 2900, 6000 ) ) - 0.5) * 0.35 / Frame.z;
		int steps = (int)clamp( Shape.z, 3, 20 );
		float stride = (end - start) / steps;
		float thickness = stride * -dir.z / Shape.x; // in fog heights, whatever the angle of the view
		float strands = 1 - smoothstep( 45000, 120000, toSea ); // smaller than a pixel out there
		// Each pixel starts at another depth, which hides the steps.
		float jitter = frac( 52.9829189 * frac( dot( floor( i.Uv * g_vViewportSize.xy ), float2( 0.06711056, 0.00583715 ) ) ) );
		float clear = 1;
		float3 light = 0;
		for ( int s = 0; s < steps; s++ )
		{
			float3 p = cam + dir * (start + (s + jitter) * stride);
			float height = (p.z - Frame.w) / Shape.x;
			// A cleared cell is a pit in the fog with walls. They lean only part of the way with the view, so the pit stays on its cell.
			float2 board = lerp( sea, p.xy, 0.35 ) + fray;
			float veil = Veil( board );
			if ( veil < 0.004 )
				continue;

			float density = Banks( p.xy, height, strands ) * veil;
			if ( density < 0.004 )
				continue;

			// How much fog lies between here and the sun: banks shade their far side and the hollows behind them.
			float shade = Banks( p.xy + Light.xy * 550, height + 0.15, 0 ) * Veil( board + Light.xy * 350 )
				+ Banks( p.xy + Light.xy * 1600, height + 0.38, 0 );
			float sunlit = lerp( 0.5, exp( -shade * 2.0 ), Shape.w );
			float3 colour = lerp( float3( 0.6, 0.68, 0.8 ) * (0.7 + 0.3 * saturate( height * 2 )), 1.65, sunlit );

			float covered = 1 - exp( -density * Shape.y * 3.6 * thickness );
			light += clear * covered * (Tint * colour + GlowAt( board ) * lerp( 1.6, 0.5, saturate( height ) ));
			clear *= 1 - covered;
		}

		// What stands in the fog never drowns in it: an island goes in at the beach and comes out towards its summit, the banks only a
		// veil over it.
		float above = hit.z - Frame.w;
		float least = above > 0 ? lerp( 0.45, 0.8, smoothstep( 40, 420, above ) ) * smoothstep( -20, 150, above ) : 0;
		if ( clear < least )
		{
			light *= (1 - least) / (1 - clear);
			clear = least;
		}

		return float4( source.rgb * clear + light, source.a );
	}
}
