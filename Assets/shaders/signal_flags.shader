// Schiffe: strings of signal flags, 'dressed overall' (docs/tech/features/victory-effects.md). One mesh holds the lines and all flags of a
// ship. A flag's points all lie on the line, at their own place along its hoist; the vertex stage lays the cloth out downwind from there, so
// one mesh serves every wind and heading. BuntingEffect sets the attributes. The patterns are drawn here; they spell nothing.
//
// Mesh: uv.x = 0..1 along the cloth, 2..3 for its back, below 0 for the line. uv.y = number of the flag + place along its hoist.
// Normal = the way the line runs.
import sbox.surface.v1;

public struct SignalVaryings
{
	public float2 Cloth : TEXCOORD8;
}

[Features( FeatureSet.Sbox ), VertexLayout( VertexLayout.Standard )]
public struct SignalFlags : ISurface
{
	typealias Varyings = SignalVaryings;

	/// Direction the wind blows to (world, level), how much the cloths glow by themselves, and how hard it blows, 0 calm to 1 gale.
	[Attribute( "FlagWind" )] float4 FlagWind = float4( 1, 0, 0, 0.4 );
	/// Length of a cloth (world units), where the waves have got to (radians), flags broken out and flags struck so far.
	[Attribute( "FlagRun" )] float4 FlagRun = float4( 200, 0, 100, 0 );

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Cloth = v.Uv;
		if ( v.Uv.x < 0 ) return;

		bool back = v.Uv.x > 1.5;
		float u = back ? v.Uv.x - 2 : v.Uv.x;
		float flag = floor( v.Uv.y );
		float hoist = v.Uv.y - flag;
		float open = smoothstep( 0, 1, saturate( (FlagRun.z - flag) / 1.5 ) ) * saturate( flag + 1 - FlagRun.w );

		float strength = saturate( FlagWind.w );
		float3 run = normalize( v.Normal );
		float3 fly = float3( FlagWind.xy, 0 ) * lerp( 0.45, 1.0, sqrt( strength ) ) + float3( 0, 0, -1 ) * lerp( 0.9, 0.35, sqrt( strength ) );
		fly = normalize( fly - run * dot( fly, run ) * 0.75 ); // a cloth never folds onto its own line
		float3 across = normalize( cross( run, fly ) );

		float a = u * 5.4 + hoist * 1.1 - FlagRun.y + flag * 1.9;
		float amount = FlagRun.x * 0.13;
		float wave = amount * u * sin( a );
		float slope = amount * (sin( a ) + u * 5.4 * cos( a ));
		v.Position += (fly * u * FlagRun.x + across * wave) * open;
		v.Normal = normalize( across * FlagRun.x - fly * slope ) * (back ? -1 : 1);
	}

	// 1 where x > 0, softened to one pixel.
	static float Over( float x, float pixel )
	{
		return saturate( x / max( pixel, 0.0001 ) + 0.5 );
	}

	static float3 Pattern( float number, float2 p, float2 px )
	{
		float3 red = float3( 0.67, 0.074, 0.045 );   // #d64a3c, linear, a little deeper: the sun bleaches it
		float3 blue = float3( 0.013, 0.078, 0.274 ); // #1f4f8f
		float3 white = float3( 0.88, 0.88, 0.84 );
		float3 yellow = float3( 0.8, 0.54, 0.045 );  // #e8c33c
		float2 c = abs( p - 0.5 );
		float2 mid = float2( Over( p.x - 0.5, px.x ), Over( p.y - 0.5, px.y ) );
		float2 bar = 1 - float2( Over( c.x - 0.13, px.x ), Over( c.y - 0.13, px.y ) );
		switch ( (int)fmod( number * 7, 10 ) )
		{
			case 0: return lerp( red, white, mid.x );
			case 1: return lerp( blue, white, max( bar.x, bar.y ) );
			case 2: return lerp( yellow, blue, mid.y );
			case 3: return lerp( white, red, max( bar.x, bar.y ) );
			case 4: return lerp( blue, white, (1 - Over( c.x - 0.25, px.x )) * (1 - Over( c.y - 0.25, px.y )) );
			case 5: return lerp( red, yellow, Over( p.x - p.y, px.x + px.y ) );
			case 6: return lerp( white, blue, abs( mid.x - mid.y ) );
			case 7: return lerp( red, white, 1 - Over( c.y - 0.17, px.y ) );
			case 8: return lerp( yellow, red, 1 - Over( length( c ) - 0.27, max( px.x, px.y ) ) );
			default: return lerp( blue, yellow, 1 - Over( c.x - 0.17, px.x ) );
		}
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float2 at = i.Varyings.Cloth;
		float2 px = abs( i.VaryingsDdx.Cloth ) + abs( i.VaryingsDdy.Cloth );
		float3 line = float3( 0.35, 0.33, 0.28 );
		o.Albedo = (at.x < 0 ? line : Pattern( floor( at.y ), float2( at.x > 1.5 ? at.x - 2 : at.x, frac( at.y ) ), px )) * i.VertexTint.rgb;
		o.Emission = at.x < 0 ? 0 : o.Albedo * FlagWind.z; // small and often in the ship's shade: they have to read from far above
		o.Opacity = 1;
		o.Roughness = 0.9;
		o.Metalness = 0;
		o.Specular = false;
	}

	/// Sunlight through the cloth, so the shaded side glows in its own colours.
	public float3 SunLight( SurfaceOutput m, SurfaceInput<Varyings> i, LightSample light )
	{
		if ( i.Varyings.Cloth.x < 0 ) return 0;
		return m.Albedo * light.Color * light.Attenuation * light.Visibility * saturate( -dot( m.Normal, light.Direction ) ) * 0.5;
	}
}
