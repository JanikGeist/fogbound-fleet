// Schiffe: the islands' ground (see docs/tech/features/islands.md). The mesh carries the material as vertex colour (sand, wet sand,
// grass, rock, cliff, blended across the triangles, so the ground has no facets of flat colour); the shader adds a fine world-space
// mottle so a close camera sees grain instead of smooth paint, and keeps the ground matte. Lit by the scene like any opaque surface.
import sbox.surface.v1;

public struct IslandTerrainPaint
{
	public float4 Color : COLOR0;
}

[Features( FeatureSet.Sbox ), VertexLayout( VertexLayout.Standard ), Stream( Stream.Color )]
public struct IslandTerrain : ISurface
{
	typealias Varyings = IslandTerrainPaint;

	[Group( "Ground", 10, 10 ), Range( 0, 1 )] float GroundRoughness = 0.92;
	[Group( "Ground", 10, 20 ), Range( 0, 1 )] float MottleAmount = 0.16;
	[Group( "Ground", 10, 30 ), Range( 1, 2000 )] float MottleScale = 140;

	/// Interpolate in linear colour space.
	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Color.rgb = SrgbGammaToLinear( values.Color.rgb );
	}

	static float Hash( float2 p )
	{
		return frac( sin( dot( p, float2( 127.1, 311.7 ) ) ) * 43758.5453 );
	}

	static float Noise( float2 p )
	{
		float2 c = floor( p );
		float2 f = frac( p );
		float2 u = f * f * (3 - 2 * f);
		return lerp( lerp( Hash( c ), Hash( c + float2( 1, 0 ) ), u.x ), lerp( Hash( c + float2( 0, 1 ) ), Hash( c + float2( 1, 1 ) ), u.x ), u.y );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		// Mottle on the plane and on the height, so steep cliffs get streaks instead of stretched blots.
		float2 p = i.Position.xy / MottleScale;
		float n = Noise( p ) * 0.5 + Noise( p * 2.7 + 13 ) * 0.3 + Noise( float2( p.x * 4.1, i.Position.z / MottleScale * 5.3 ) ) * 0.2;
		float grain = 1 + (n - 0.5) * 2 * MottleAmount;
		o.Albedo = i.Varyings.Color.rgb * grain * i.VertexTint.rgb;
		o.Opacity = 1;
		o.Roughness = GroundRoughness;
		o.Metalness = 0;
		o.AmbientOcclusion = saturate( i.Varyings.Color.a );
	}
}
