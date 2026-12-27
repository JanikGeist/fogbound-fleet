// Schiffe: the flag on a ship and its staff (docs/tech/features/flags.md). The mesh is a staff (uv.x < 0) and a cloth whose points all lie
// on the staff at their own height; the vertex stage lays the cloth out downwind from there, so one mesh serves every wind and heading.
// FlagCloth sets the attributes per ship. The cut is in the mesh, so the shader needs no alpha.
import sbox.surface.v1;

public struct FlagVaryings
{
	public float2 Cloth : TEXCOORD8; // along, down; along < 0 is the staff
}

[Features( FeatureSet.Sbox ), VertexLayout( VertexLayout.Standard )]
public struct FlagCloth : ISurface
{
	typealias Varyings = FlagVaryings;

	/// The drawn flag, without its cut.
	[Attribute( "FlagArt" ), Srgb] Texture2D FlagArt;
	/// Direction the wind blows to (world, level) and how hard, 0 calm to 1 gale.
	[Attribute( "FlagWind" )] float4 FlagWind = float4( 1, 0, 0, 0.4 );
	/// Length and height of the cloth (world units), where the waves have got to (radians), 1 for a burnt ship.
	[Attribute( "FlagSize" )] float4 FlagSize = float4( 400, 266, 0, 0 );

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Cloth = v.Uv;
		if ( v.Uv.x < 0 ) return;

		float strength = saturate( FlagWind.w );
		float3 down = float3( 0, 0, -1 );
		float3 side = float3( -FlagWind.y, FlagWind.x, 0 );
		float hang = lerp( 1.0, 0.04, sqrt( strength ) );        // radians below level: a light air barely lifts it
		float3 along = FlagWind.xyz * cos( hang ) + down * sin( hang );

		// Two waves run down the cloth, growing from the staff; the lower half lags a little.
		float u = v.Uv.x;
		float grow = u * (1.6 - 0.6 * u);
		float amount = FlagSize.x * lerp( 0.10, 0.08, strength );
		float a = u * 8.2 + v.Uv.y * 0.9 - FlagSize.z;
		float b = u * 15.7 - v.Uv.y * 1.7 - FlagSize.z * 1.63 + 1.3;
		float wave = amount * grow * (sin( a ) + 0.3 * sin( b ));
		float slope = amount * grow * (8.2 * cos( a ) + 0.3 * 15.7 * cos( b )) + amount * (1.6 - 1.2 * u) * (sin( a ) + 0.3 * sin( b ));
		float slopeDown = amount * grow * (0.9 * cos( a ) - 0.3 * 1.7 * cos( b ));

		v.Position += along * u * FlagSize.x * 0.97 + side * wave;
		float3 across = normalize( along * FlagSize.x + side * slope );
		float3 fall = normalize( down * FlagSize.y + side * slopeDown );
		v.Normal = normalize( cross( across, fall ) ) * (v.ObjectNormal.y < 0 ? -1 : 1);
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float2 at = i.Varyings.Cloth;
		float3 staff = float3( 0.16, 0.14, 0.12 );
		float3 cloth = FlagArt.SampleGrad( g_MaterialFiltering, saturate( at ), i.VaryingsDdx.Cloth, i.VaryingsDdy.Cloth ).rgb;
		cloth *= at.x < 0.02 ? 0.8 : 1; // the hem round the halyard
		o.Albedo = (at.x < 0 ? staff : cloth) * lerp( 1, 0.5, FlagSize.w ) * i.VertexTint.rgb;
		o.Opacity = 1;
		o.Roughness = 0.9;
		o.Metalness = 0;
		o.Specular = false;
	}

	/// Sunlight through the cloth, so the shaded side glows in its own colours.
	public float3 SunLight( SurfaceOutput m, SurfaceInput<Varyings> i, LightSample light )
	{
		if ( i.Varyings.Cloth.x < 0 ) return 0;
		return m.Albedo * light.Color * light.Attenuation * light.Visibility * saturate( -dot( m.Normal, light.Direction ) ) * 0.45;
	}
}
