// Schiffe Versenken ocean: the engine's water shader (core/shaders/water.shader, engine 26.12.18) plus a wind sea.
// HEADER: Description = "Schiffe ocean: engine water plus wind-sea normals, filtered glints, whitecaps and crest light";
//
// Why a fork, and why this file name: see docs/adr/0023-project-ocean-shader.md. WaterBody only draws materials whose shader
// path starts with "shaders/water.shader", so the file is called water.shader_ocean.shader. Everything the engine does
// (clipmap mesh, refraction, overlays, fog) is unchanged, except that the sea reflects only the sky; the changes are marked "Schiffe:". The engine's wave
// header is replaced by the project's sea (16 components, mirrored on the CPU by OceanMath.Sea / OceanWaves.Height).
// When the engine's water.shader changes, re-copy it and re-apply the marked blocks.

#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
#include "sbox/common_features.slangh"
Feature( F_CAUSTICS, 0..1, "Caustics" );

// The material editor's view of the shader (docs/reference/borealis-standalone-modules.md, "Material editor")
#if MATERIAL_INPUTS
#include "sbox/common_features.slangh"
float CausticsBrightness < Default( 1 ); Range( 0, 16 ); UiGroup( "Caustics,40/20" ); >;
float CausticsContrast < Default( 1 ); Range( 0, 8 ); UiGroup( "Caustics,40/30" ); >;
float CausticsIntensity < Default( 1 ); Range( 0, 8 ); UiGroup( "Caustics,40/15" ); >;
float CausticsScale < Default( 1 ); Range( 0.01, 16 ); UiGroup( "Caustics,40/35" ); >;
float DetailSpeed < Default( 0.607 ); Range( 0, 10 ); UiGroup( "Detail,20/30" ); >;
float3 WaterFogColor < UiType( Color ); Default3( 0.01, 0.171, 0.262 ); UiGroup( "Through-Surface Fog,35/10" ); >;
float WaterFogDepthCurve < Default( 0.5 ); Range( 0.1, 4 ); UiGroup( "Through-Surface Fog,35/30" ); >;
float2 WaterFogDepthRange < Default2( 0, 128 ); Range2( 0, 0, 4096, 4096 ); UiGroup( "Through-Surface Fog,35/20" ); >;
float DetailScale < Default( 376.988 ); Range( 1, 4096 ); UiGroup( "Detail,20/20" ); >;
float DetailStrength < Default( 0.156 ); Range( 0, 4 ); UiGroup( "Detail,20/40" ); >;
float3 SurfaceColor < UiType( Color ); Default3( 0.01, 0.171, 0.262 ); UiGroup( "Surface,10/10" ); >;
float Opacity < Default( 0.5 ); Range( 0, 1 ); UiGroup( "Surface,10/20" ); >;
float g_fRoughness < Default( 0 ); Range( 0, 1 ); UiGroup( "Surface,10/30" ); >;
float3 UndersideColor < UiType( Color ); Default3( 0.01, 0.171, 0.262 ); UiGroup( "Underside,50/10" ); >;
float UndersideOpacity < Default( 0 ); Range( 0, 1 ); UiGroup( "Underside,50/20" ); >;
float RefractionStrength < Default( 1 ); Range( 0, 10 ); UiGroup( "Refraction,30/10" ); >;
bool g_bFogEnabled < Default( 1 ); UiGroup( "Fog,300" ); >;
BoolAttribute( NeedsLightProbe, false );
// Schiffe: the wind sea (OceanSurface.cs sets these at runtime).
float OceanChop < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,60/10" ); >;
float OceanBands < Default( 16 ); Range( 0, 32 ); UiGroup( "Ocean,60/20" ); >;
float OceanWindAngle < Default( 0 ); Range( -720, 720 ); UiGroup( "Ocean,60/30" ); >;
float OceanGust < Default( 0.5 ); Range( 0, 1 ); UiGroup( "Ocean,60/40" ); >;
float OceanWhitecaps < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,60/50" ); >;
float3 OceanFoamColor < UiType( Color ); Default3( 0.82, 0.86, 0.86 ); UiGroup( "Ocean,60/60" ); >;
float3 OceanScatterColor < UiType( Color ); Default3( 0, 0, 0 ); UiGroup( "Ocean,60/70" ); >;
float3 OceanSunDirection < Default3( 0, 0, 1 ); UiGroup( "Ocean,60/80" ); >;
float OceanCross < Default( 0 ); Range( 0, 2 ); UiGroup( "Ocean,60/90" ); >;
float OceanCrossAngleA < Default( 120 ); Range( -720, 720 ); UiGroup( "Ocean,60/91" ); >;
float OceanCrossAngleB < Default( -60 ); Range( -720, 720 ); UiGroup( "Ocean,60/92" ); >;
float OceanHeightScale < Default( 1 ); Range( 0, 16 ); UiGroup( "Ocean,60/93" ); >;
float OceanSpread < Default( 1 ); Range( 0, 4 ); UiGroup( "Ocean,60/94" ); >;
float OceanWindStart < Default( 1 ); Range( 0.5, 8 ); UiGroup( "Ocean,60/95" ); >;
float OceanWindStep < Default( 1.1 ); Range( 1, 2 ); UiGroup( "Ocean,60/96" ); >;
float2 OceanWindResolve < Default2( 0.02, 0.05 ); Range2( 0, 0, 4, 4 ); UiGroup( "Ocean,60/97" ); >;
float OceanSwellResolve < Default( 1 ); Range( 0.1, 4 ); UiGroup( "Ocean,60/98" ); >;
float OceanRoughCap < Default( 0.3 ); Range( 0, 1 ); UiGroup( "Ocean,60/99" ); >;
float OceanCrestContrast < Default( 0.4 ); Range( 0, 4 ); UiGroup( "Ocean,61/10" ); >;
float OceanBodyLight < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,61/20" ); >;
float OceanSunRoughness < Default( 0.1 ); Range( 0, 1 ); UiGroup( "Ocean,61/30" ); >;
float OceanSunGlint < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,61/40" ); >;
float OceanGloss < Default( 0.65 ); Range( 0, 2 ); UiGroup( "Ocean,61/45" ); >; // scales the sky and scene reflection
float OceanPeakLight < Default( 4 ); Range( 0, 8 ); UiGroup( "Ocean,61/50" ); >;
float OceanBreak < Default( 0.4 ); Range( 0, 1 ); UiGroup( "Ocean,61/60" ); >;
float OceanFoamTrail < Default( 1.2 ); Range( 0, 2 ); UiGroup( "Ocean,61/70" ); >;
float2 OceanCurrent < Default2( 0, 0 ); Range2( -500, -500, 500, 500 ); UiGroup( "Ocean,61/80" ); >;
float2 OceanPeakRange < Default2( 0.2, 0.7 ); Range2( 0, 0, 2, 2 ); UiGroup( "Ocean,61/90" ); >;
float OceanPeakHeight < Default( 0.5 ); Range( 0, 1 ); UiGroup( "Ocean,61/91" ); >;
float OceanFormLight < Default( 0 ); Range( 0, 16 ); UiGroup( "Ocean,61/92" ); >;
float3 OceanFormDirection < Default3( 0, 1, 0 ); UiGroup( "Ocean,61/93" ); >;
float3 OceanFormLit < Default3( 1, 1, 1 ); UiGroup( "Ocean,61/94" ); >;
float3 OceanFormShade < Default3( 1, 1, 1 ); UiGroup( "Ocean,61/95" ); >;
float OceanGridSteady < Default( 0 ); Range( 0, 1 ); UiGroup( "Ocean,61/96" ); >;
#endif

#define S_SPECULAR 1
#include "sbox/shared.slangh"
float3 Origin < Attribute( "Origin" ); >;
float3 AxisX < Attribute( "AxisX" ); Default3( 1, 0, 0 ); >;
float3 AxisY < Attribute( "AxisY" ); Default3( 0, 1, 0 ); >;
float3 SurfaceNormal < Attribute( "SurfaceNormal" ); Default3( 0, 0, 1 ); >;
float2 HalfSize < Attribute( "HalfSize" ); Default2( 1024, 1024 ); >;
bool WaterOcean < Attribute( "WaterOcean" ); Default( 0 ); >;
float3 GridCamera < Attribute( "GridCamera" ); >;
int ClipmapLevels < Attribute( "ClipmapLevels" ); Default( 0 ); >;
int ClipmapCells < Attribute( "ClipmapCells" ); Default( 64 ); >;
float ClipmapBaseCell < Attribute( "ClipmapBaseCell" ); Default( 4 ); >;
// ---------------------------------------------------------------------------------------------------------------------
// Schiffe: the sea. This replaces the engine's sbox/water/waves.slangh (same function names, same include guard), so the mesh,
// the per-pixel shading, the planar-reflection occlusion (lighting.slangh) and the CPU (OceanMath.Sea) all see one surface.
// The engine builds its swell from four bands at fixed angles around one heading: a regular, long-crested lattice that marches
// in from one side. Here sixteen Gerstner components in four systems make a short-crested, confused sea:
//   0  the main swell along WaveDirection, 1 and 2  two cross swells (OceanCrossAngleA/B, strength OceanCross), 3  wind chop.
// The headings wander slowly, and systems 0..2 travel in wave groups (patches that move at the group speed) while the cross
// swells come and go over a few minutes, so swells meet and pile up from different directions now and then.
// Heights are shares of WaveHeight that sum to at most one (the reflection occlusion assumes |height| <= WaveHeight),
// horizontal displacement shares a compression budget below one (no loops). OceanMath.cs mirrors this exactly: keep in sync.
// ---------------------------------------------------------------------------------------------------------------------
#define WATER_WAVES_HLSL

float WaveTime < Attribute( "WaveTime" ); >;
float EngineWaveHeight < Attribute( "WaveHeight" ); Default( 0 ); >; // 0 when the body does not render waves
// The engine clamps WaterBody.WaveHeight to 256 inches, too low for a gale; OceanSurface sets the rest of the height here
// (OceanWaves.HeightScale on the CPU). Everything below, the engine's lighting and particle includes too, sees the scaled height.
float OceanHeightScale < Default( 1 ); Range( 0, 16 ); UiGroup( "Ocean,60/93" ); >;
#define WaveHeight (EngineWaveHeight * OceanHeightScale)
float WaveSteepness < Attribute( "WaveSteepness" ); Default( 0.5 ); >;
float4 Wave0 < Attribute( "Wave0" ); >; // the engine's main band: direction (xy) and wavenumber (z) of WaveDirection, WaveLength
float4 Wave1 < Attribute( "Wave1" ); >;
float4 Wave2 < Attribute( "Wave2" ); >;
float4 Wave3 < Attribute( "Wave3" ); >;

float OceanCross < Default( 0 ); Range( 0, 2 ); UiGroup( "Ocean,60/90" ); >;            // strength of the cross swells
float OceanCrossAngleA < Default( 120 ); Range( -720, 720 ); UiGroup( "Ocean,60/91" ); >; // degrees
float OceanCrossAngleB < Default( -60 ); Range( -720, 720 ); UiGroup( "Ocean,60/92" ); >;
float OceanWindAngle < Default( 0 ); Range( -720, 720 ); UiGroup( "Ocean,60/30" ); >;    // degrees, same convention as WaveDirection
float OceanSpread < Default( 1 ); Range( 0, 4 ); UiGroup( "Ocean,60/94" ); >;          // scales each component's turn from its system heading (the tables already hold the spread; 1 = as drawn)

float3 WaterLocal( float3 position )
{
	float3 p = position - Origin;
	return float3( dot( p, AxisX ), dot( p, AxisY ), dot( p, SurfaceNormal ) );
}

float3 WaterWorld( float3 position )
{
	return Origin + AxisX * position.x + AxisY * position.y + SurfaceNormal * position.z;
}

// Schiffe: the islands' ground under the sea (ShoreFoam.cs). Each zone with islands sends its ground heights (world units above the
// sea, 16 per cell) and the mapping from world xy to texels: t = (dot( xy - origin, U.xy ), dot( xy - origin, V.xy )) × size, size
// in U.w and V.w. Read with a manual bilinear filter, so ShoreFoam.Calm on the CPU gets exactly the same values.
Texture2D OceanShoreA < Attribute( "OceanShoreA" ); SrgbRead( false ); >;
Texture2D OceanShoreB < Attribute( "OceanShoreB" ); SrgbRead( false ); >;
int OceanShoreCount < Attribute( "OceanShoreCount" ); Default( 0 ); >;
float4 OceanShoreOriginA < Attribute( "OceanShoreOriginA" ); Default4( 0, 0, 0, 0 ); >; // texel (0, 0) in world xy, the zone's z
float4 OceanShoreUA < Attribute( "OceanShoreUA" ); Default4( 0, 0, 0, 1 ); >;
float4 OceanShoreVA < Attribute( "OceanShoreVA" ); Default4( 0, 0, 0, 1 ); >;
float4 OceanShoreOriginB < Attribute( "OceanShoreOriginB" ); Default4( 0, 0, 0, 0 ); >;
float4 OceanShoreUB < Attribute( "OceanShoreUB" ); Default4( 0, 0, 0, 1 ); >;
float4 OceanShoreVB < Attribute( "OceanShoreVB" ); Default4( 0, 0, 0, 1 ); >;

float OceanShoreTexel( Texture2D ground, float4 origin, float4 u, float4 v, float2 xy )
{
	float2 rel = xy - origin.xy;
	float2 size = float2( u.w, v.w );
	float2 t = float2( dot( rel, u.xy ), dot( rel, v.xy ) ) * size;
	if ( any( t < -0.5 ) || any( t > size - 0.5 ) )
		return -10000;

	float2 c = clamp( t, 0, size - 1 );
	int2 i0 = (int2)floor( c );
	int2 i1 = min( i0 + 1, (int2)size - 1 );
	float2 f = c - i0;
	float a = ground.Load( int3( i0.x, i0.y, 0 ) ).r;
	float b = ground.Load( int3( i1.x, i0.y, 0 ) ).r;
	float d = ground.Load( int3( i0.x, i1.y, 0 ) ).r;
	float e = ground.Load( int3( i1.x, i1.y, 0 ) ).r;
	return lerp( lerp( a, b, f.x ), lerp( d, e, f.x ), f.y ) + origin.z;
}

// The ground's world height under a point, or far below the sea where no island texture covers it.
float OceanShoreGround( float2 xy )
{
	float ground = -10000;
	if ( OceanShoreCount > 0 )
		ground = max( ground, OceanShoreTexel( OceanShoreA, OceanShoreOriginA, OceanShoreUA, OceanShoreVA, xy ) );
	if ( OceanShoreCount > 1 )
		ground = max( ground, OceanShoreTexel( OceanShoreB, OceanShoreOriginB, OceanShoreUB, OceanShoreVB, xy ) );
	return ground;
}

// The sea around the islands (mirrors ShoreFoam.Calm, which the floats and ships use): the swell runs out towards the shore. Its height
// is softly limited, to 28 units at the waterline and more with every bit of depth and distance, so a storm sea breaks on the beach
// instead of rolling over the island, while small waves pass as they are. From a cell and a half out the sea is the open one. The
// ground falls by 4000 units per cell past the slope's foot (-300, IslandShape.Shelter), which tells the distance to the coast.
// The water never sinks below the seabed, so a trough beside an island does not uncover the slope. Returns the height above the mean
// water level; scales the slope to match.
float OceanShoreCalm( float2 xy, float z, inout float2 slope )
{
	if ( OceanShoreCount <= 0 )
		return z;

	float ground = OceanShoreGround( xy ) - dot( Origin, SurfaceNormal );
	float away = max( -300 - ground, 0 ) / 4000; // cells past the foot of the slope
	if ( away >= 1.25 )
		return z;

	float limit = 28 + 250 * saturate( (8 - ground) / 308 ) + 1000 * away;
	float share = 1 / sqrt( 1 + z * z / (limit * limit) );
	float open = smoothstep( 0.25, 1.25, away );
	z *= lerp( share, 1, open );
	slope *= lerp( share * share * share, 1, open );
	float bed = min( ground + 15, -15 );
	float h = max( 30 - abs( z - bed ), 0 ) / 30;
	slope *= saturate( (z - bed) / 30 + 0.5 );
	return max( z, bed ) + h * h * 7.5; // smooth maximum (k = 30)
}

#define WATER_PIXEL_FADE float2( 0.5, 3 )
#define WATER_MESH_FADE float2( 1.5708, 3.1416 )

static const float OceanGravity = 386.09; // inches per second squared, as the engine's WaterWaveMath
static const float OceanPi = 3.14159265;

// One row per component: system, wavelength ratio (× WaveLength), heading offset from its system (degrees), height weight, phase.
#define OCEAN_COMPONENTS 16
static const float OceanSystem[16] = { 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 3, 3, 3, 3 };
// Cross swell A is a long swell from a distant storm (×1.6, it runs about a quarter faster than the main swell), cross swell B a
// short local sea (×0.75, slower): swells of different speeds overtake each other.
static const float OceanRatio[16] = { 1.00, 0.81, 0.69, 0.55, 0.45, 1.47, 1.12, 0.85, 0.66, 0.59, 0.45, 0.35, 0.34, 0.28, 0.23, 0.19 };
static const float OceanOffset[16] = { 0, 29, -23, 49, -43, 0, 32, -37, 17, 0, -28, 42, 74, -58, 126, -154 };
static const float OceanWeight[16] = { 0.150, 0.095, 0.085, 0.055, 0.045, 0.120, 0.080, 0.055, 0.040, 0.095, 0.065, 0.045, 0.016, 0.014, 0.011, 0.009 };
static const float OceanPhase[16] = { 0.0, 1.7, 4.1, 2.6, 5.3, 3.3, 0.4, 5.9, 2.2, 1.2, 4.7, 3.8, 2.9, 6.0, 1.5, 3.4 };
static const float4 OceanSystemWeight = float4( 0.430, 0.295, 0.205, 0.050 ); // sum of the weights per system
static const float OceanShortestRatio = 0.19;

float OceanWaveLength()
{
	return max( 2 * OceanPi / max( Wave0.z, 0.000001 ), 4 );
}

// Heading of a system in radians: the base heading plus a slow wander (±20° main, ±28° cross, ±15° chop, periods 6-11 minutes).
float OceanHeading( int s )
{
	float base = s == 0 ? atan2( Wave0.y, Wave0.x ) : radians( s == 1 ? OceanCrossAngleA : s == 2 ? OceanCrossAngleB : OceanWindAngle );
	float wander = s == 0 ? 0.35 : s == 3 ? 0.26 : 0.49;
	float rate = s == 0 ? 0.0105 : s == 1 ? 0.0151 : s == 2 ? 0.0127 : 0.0093;
	return base + wander * sin( WaveTime * rate + s * 1.9 );
}

// Strength of a system at a rest point, 0..1: wave groups travelling at the group speed, and for the cross swells a slow
// coming and going. The main swell never drops below 55 %.
float OceanEnvelope( int s, float2 rest, float2 d, float waveLength )
{
	if ( s == 3 )
		return 1;

	float groupLength = waveLength * (s == 0 ? 1.0 : s == 1 ? 1.4 : 0.5);
	float k = 2 * OceanPi / groupLength;
	float groupSpeed = 0.5 * sqrt( OceanGravity / k );
	float u = (dot( rest, d ) - groupSpeed * WaveTime) / (groupLength * 3.0);
	float v = dot( rest, float2( -d.y, d.x ) ) / (groupLength * 2.2);
	float n = sin( 2 * OceanPi * u + s * 2.4 ) * cos( 2 * OceanPi * v + s * 1.1 + WaveTime * 0.01 );
	float n2 = sin( 2 * OceanPi * (0.61 * u + 0.47 * v) * 0.73 + s * 4.1 - WaveTime * 0.017 );
	float e = saturate( 0.5 + 0.42 * n + 0.3 * n2 );
	e = smoothstep( 0.2, 0.9, e );
	if ( s == 0 )
		return 0.55 + 0.45 * e;

	float slow = saturate( 0.5 + 0.8 * sin( WaveTime * (s == 1 ? 0.041 : 0.029) + s * 2.0 ) );
	return e * slow;
}

// A slow, smooth distortion of the sea's coordinates (domain warp): crests bend and the spacing between them varies across
// the sea, so the sum of a few sines never settles into a repeating lattice. Returns the warp and its derivative
// (ddx: d(warp)/dx, ddy: d(warp)/dy); its slope stays below OCEAN_WARP_SLOPE.
#define OCEAN_WARP_SLOPE 0.25
float2 OceanWarp( float2 rest, float waveLength, out float2 ddx, out float2 ddy )
{
	float amplitude = 0.08 * waveLength;
	float2 q1 = float2( 0.80, 0.60 ) * (2 * OceanPi / (3.3 * waveLength));
	float2 q2 = float2( -0.50, 0.87 ) * (2 * OceanPi / (4.6 * waveLength));
	float2 q3 = float2( 0.28, -0.96 ) * (2 * OceanPi / (3.9 * waveLength));
	float2 q4 = float2( 0.94, 0.34 ) * (2 * OceanPi / (5.3 * waveLength));
	float a1 = dot( q1, rest ) + 0.7 + WaveTime * 0.013;
	float a2 = dot( q2, rest ) + 2.9 - WaveTime * 0.009;
	float a3 = dot( q3, rest ) + 4.4 + WaveTime * 0.011;
	float a4 = dot( q4, rest ) + 1.3 - WaveTime * 0.007;
	float2 gx = amplitude * (cos( a1 ) * q1 + 0.6 * cos( a2 ) * q2); // gradient of warp.x
	float2 gy = amplitude * (cos( a3 ) * q3 + 0.6 * cos( a4 ) * q4); // gradient of warp.y
	ddx = float2( gx.x, gy.x );
	ddy = float2( gx.y, gy.y );
	return amplitude * float2( sin( a1 ) + 0.6 * sin( a2 ), sin( a3 ) + 0.6 * sin( a4 ) );
}

float OceanSystemScale( int s )
{
	return s == 1 || s == 2 ? max( OceanCross, 0 ) : 1;
}

float OceanTotalWeight()
{
	return OceanSystemWeight.x + max( OceanCross, 0 ) * (OceanSystemWeight.y + OceanSystemWeight.z) + OceanSystemWeight.w;
}

// Displacement, height gradient and horizontal Jacobian at a rest point; bands the footprint can't resolve fade out, and the
// slope variance they carried is returned for the shading to widen its lobe by. swellSlope is the height gradient of the long
// waves alone (in rest space, so it stays smooth where crests squeeze together): the form light shades with it.
void OceanSea( float2 rest, float footprint, float2 fade, out float3 offset, out float2 slope, out float3 jacobian, out float lostVariance, out float2 swellSlope )
{
	swellSlope = 0;
	offset = 0;
	slope = 0;
	jacobian = float3( 1, 0, 1 );
	lostVariance = 0;
	if ( WaveHeight <= 0 )
		return;

	float waveLength = OceanWaveLength();
	float total = max( OceanTotalWeight(), 0.0001 );
	// The warp can tighten the waves by up to OCEAN_WARP_SLOPE: the compression budget leaves room for it (no loops).
	float compression = saturate( WaveSteepness ) * 0.95 / (1 + OCEAN_WARP_SLOPE);
	float2 warpX, warpY;
	float2 warped = rest + OceanWarp( rest, waveLength, warpX, warpY );
	float2 heading[4];
	float strength[4];
	[unroll]
	for ( int s = 0; s < 4; s++ )
	{
		float a = OceanHeading( s );
		heading[s] = float2( cos( a ), sin( a ) );
		strength[s] = OceanSystemScale( s ) * OceanEnvelope( s, rest, heading[s], waveLength ) / total;
	}

	float2 tangentX = float2( 1, 0 );
	float2 tangentY = float2( 0, 1 );
	[unroll]
	for ( int i = 0; i < OCEAN_COMPONENTS; i++ )
	{
		int s = (int)OceanSystem[i];
		float turn = radians( OceanOffset[i] ) * OceanSpread;
		float2 h = heading[s];
		float2 d = float2( h.x * cos( turn ) - h.y * sin( turn ), h.x * sin( turn ) + h.y * cos( turn ) );
		float k = 2 * OceanPi / (waveLength * OceanRatio[i]);
		float share = OceanWeight[i] * strength[s];
		float resolved = 1 - smoothstep( fade.x, fade.y, footprint * k );
		float amplitude = WaveHeight * share;
		float horizontal = compression * share / k * resolved;
		float phase = k * dot( d, warped ) - sqrt( OceanGravity * k ) * WaveTime + OceanPhase[i];
		float2 g = k * float2( d.x + dot( warpX, d ), d.y + dot( warpY, d ) ); // gradient of the phase
		float sn = sin( phase );
		float cs = cos( phase );
		offset.xy += d * (horizontal * cs);
		offset.z += amplitude * resolved * sn;
		slope += g * (amplitude * resolved * cs);
		swellSlope += g * (amplitude * resolved * cs * smoothstep( 0.25, 0.6, OceanRatio[i] ));
		float squeeze = horizontal * sn;
		tangentX -= d * (squeeze * g.x);
		tangentY -= d * (squeeze * g.y);
		float bandSlope = k * amplitude;
		lostVariance += bandSlope * bandSlope * 0.5 * (1 - resolved * resolved);
	}

	// Height derivative through the inverse transpose of the horizontal Jacobian (as the engine).
	float determinant = tangentX.x * tangentY.y - tangentY.x * tangentX.y;
	jacobian = float3( tangentX.x, 0.5 * (tangentX.y + tangentY.x), tangentY.y ); // nearly symmetric (the warp is gentle)
	slope = float2(
		tangentY.y * slope.x - tangentX.y * slope.y,
		tangentX.x * slope.y - tangentY.x * slope.x ) / max( determinant, 0.000001 );
}

// The engine's entry points, on the new sea.
void WaterWaves( float2 rest, float footprint, float2 fade, out float3 offset, out float2 slope, out float3 jacobian )
{
	float lost;
	float2 swell;
	OceanSea( rest, footprint, fade, offset, slope, jacobian, lost, swell );
}

void WaterWaves( float2 rest, float footprint, out float3 offset, out float2 slope, out float3 jacobian )
{
	WaterWaves( rest, footprint, WATER_MESH_FADE, offset, slope, jacobian );
}

void WaterWaves( float2 rest, float footprint, out float3 offset, out float2 slope )
{
	float3 jacobian;
	WaterWaves( rest, footprint, offset, slope, jacobian );
}

void WaterWaves( float2 rest, out float3 offset, out float2 slope, out float3 jacobian )
{
	WaterWaves( rest, 0, offset, slope, jacobian );
}

void WaterWaves( float2 rest, out float3 offset, out float2 slope )
{
	WaterWaves( rest, 0, offset, slope );
}

// Invert the horizontal displacement for a surface point (bounded Newton solve, as the engine and OceanMath.Sea).
float2 WaterRestPoint( float2 point, float footprint, out float3 offset, out float2 slope )
{
	float2 rest = point;
	float3 jacobian;
	WaterWaves( rest, footprint, offset, slope, jacobian );
	[loop]
	for ( int iteration = 0; iteration < 8; iteration++ )
	{
		float2 error = rest + offset.xy - point;
		float errorSquared = dot( error, error );
		if ( errorSquared < 0.000001 )
			break;

		float determinant = max( jacobian.x * jacobian.z - jacobian.y * jacobian.y, 0.000001 );
		float2 delta = float2( jacobian.z * error.x - jacobian.y * error.y,
			jacobian.x * error.y - jacobian.y * error.x ) / determinant;
		bool advanced = false;
		[loop]
		for ( int attempt = 0; attempt < 4; attempt++ )
		{
			float2 candidate = rest - delta;
			float3 candidateOffset, candidateJacobian;
			float2 candidateSlope;
			WaterWaves( candidate, footprint, candidateOffset, candidateSlope, candidateJacobian );
			float2 candidateError = candidate + candidateOffset.xy - point;
			if ( dot( candidateError, candidateError ) < errorSquared )
			{
				rest = candidate;
				offset = candidateOffset;
				jacobian = candidateJacobian;
				slope = candidateSlope;
				advanced = true;
				break;
			}

			delta *= 0.5;
		}

		if ( !advanced )
			break;
	}

	return rest;
}

float2 WaterRestPoint( float2 point, out float3 offset, out float2 slope )
{
	return WaterRestPoint( point, 0, offset, slope );
}

// Residual bounds prevent an unresolved steep crest from erasing an exposed reflected object.
float WaterHeightLowerBound( float2 point, float footprint )
{
	float3 offset;
	float2 slope;
	float2 rest = WaterRestPoint( point, footprint, offset, slope );
	float waveLength = OceanWaveLength();
	float total = max( OceanTotalWeight(), 0.0001 );
	float gradientBound = 0;
	[unroll]
	for ( int i = 0; i < OCEAN_COMPONENTS; i++ )
		gradientBound += 2 * OceanPi / (waveLength * OceanRatio[i]) * OceanWeight[i] * OceanSystemScale( (int)OceanSystem[i] );
	gradientBound *= WaveHeight / total * (1 + OCEAN_WARP_SLOPE);
	float errorBound = length( rest + offset.xy - point ) * gradientBound / (1 - saturate( WaveSteepness ) * 0.95);
	return offset.z - errorBound;
}

float WaterHeightLowerBound( float2 point )
{
	return WaterHeightLowerBound( point, 0 );
}

// Snap each clipmap level to twice its cell size so alternate vertices align with the coarser grid.
float2 WaterClipmapCamera()
{
	return WaterLocal( GridCamera ).xy;
}

float WaterClipmapCell( int level )
{
	return ClipmapBaseCell * exp2( level );
}

float2 WaterClipmapCenter( float cell, float2 camera )
{
	float snap = cell * 2;
	return round( camera / snap ) * snap;
}

// Morph across the outer eighth of the level so the transition finishes at the coarser hole. Measure from the
// camera for smooth motion between grid snaps.
float WaterClipmapMorph( float2 point, float2 camera, float cell, int level )
{
	if ( level >= ClipmapLevels - 1 )
		return 0;

	float2 distance = abs( point - camera ) / cell;
	float range = ClipmapCells / 8.0;
	return saturate( (max( distance.x, distance.y ) - (ClipmapCells * 0.5 - range)) / range );
}

// Mesh spacing that wave filtering assumes at a point, matching the vertex shader's morphed footprint.
float WaterGridFootprintAtPoint( float2 point )
{
	if ( ClipmapLevels <= 0 )
		return 0;

	float2 camera = WaterClipmapCamera();
	float2 offset = abs( point - camera );
	float reach = max( offset.x, offset.y ) / (ClipmapCells * 0.5 * ClipmapBaseCell);
	int level = clamp( (int)ceil( log2( max( reach, 0.000001 ) ) ), 0, max( ClipmapLevels - 1, 0 ) );
	float cell = WaterClipmapCell( level );
	return cell * (1 + WaterClipmapMorph( point, camera, cell, level ));
}

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	float2 waterPoint : TEXCOORD8;
	float2 waterRest : TEXCOORD9;
	// The underside mesh has reversed winding.
	nointerpolation float waterUnderside : TEXCOORD10;
};

#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput i )
{
	// Evaluate waves before the other vertex attributes to shorten their live ranges.
	float3 vWaterWs = 0;
	float3 vWaterNormalWs = 0;
	float2 vWaterPoint = 0;
	float2 vWaterRest = 0;
	if ( ClipmapLevels > 0 )
	{
		int level = (int)i.vTexCoord2.x;
		float2 camera = WaterClipmapCamera();
		float cell = WaterClipmapCell( level );
		float2 center = WaterClipmapCenter( cell, camera );
		float2 p = center + i.vTexCoord.xy * cell;

		// Merge odd vertices with their even neighbours and match the coarser wave footprint to prevent cracks.
		float morph = WaterClipmapMorph( p, camera, cell, level );
		float2 index = round( center / cell ) + i.vTexCoord.xy;
		p -= (index - 2 * floor( index * 0.5 )) * cell * morph;
		float footprint = cell * (1 + morph);

		// Collapse excess cells onto the coarser hole boundary or the walls of a finite body.
		float2 lower = -1e30;
		float2 upper = 1e30;
		if ( level < ClipmapLevels - 1 )
		{
			float parentCell = cell * 2;
			float2 parentCenter = WaterClipmapCenter( parentCell, camera );
			float hole = (ClipmapCells / 4 + 1) * parentCell;
			lower = parentCenter - hole;
			upper = parentCenter + hole;
		}
		if ( !WaterOcean )
		{
			lower = max( lower, -HalfSize );
			upper = min( upper, HalfSize );
		}

		// Collapse unused levels and levels outside a finite pool to a point.
		p = level >= ClipmapLevels || any( lower > upper ) ? clamp( camera, -HalfSize, HalfSize ) : clamp( p, lower, upper );

		float3 offset;
		float2 slope;
		WaterWaves( p, footprint, offset, slope );
		if ( !WaterOcean )
		{
			// Pin boundary vertices and clamp displaced interior vertices to the pool walls.
			float2 displaced = p + offset.xy;
			float2 bounded = clamp( displaced, -HalfSize, HalfSize );
			bounded = lerp( bounded, p, step( HalfSize, abs( p ) ) );
			if ( any( bounded != displaced ) )
			{
				p = WaterRestPoint( bounded, footprint, offset, slope );
				offset.xy = bounded - p;
			}
		}

		// Schiffe: the sea calms over the islands' slopes and stays over the seabed (ShoreFoam.cs).
		offset.z = OceanShoreCalm( WaterWorld( float3( p + offset.xy, 0 ) ).xy, offset.z, slope );
		vWaterWs = WaterWorld( float3( p + offset.xy, offset.z ) );
		vWaterNormalWs = normalize( SurfaceNormal - AxisX * slope.x - AxisY * slope.y );
		vWaterPoint = p + offset.xy;
		vWaterRest = p;
	}

	PixelInput o = ProcessVertex( i );
	o.waterUnderside = i.vTexCoord2.y;
	if ( ClipmapLevels > 0 )
	{
		o.vPositionWs = vWaterWs;
		o.vPositionPs = Position3WsToPs( o.vPositionWs );
		o.vNormalWs = vWaterNormalWs;
		o.waterPoint = vWaterPoint;
		o.waterRest = vWaterRest;
	}
	else
	{
		o.waterPoint = WaterLocal( o.vPositionWs ).xy;
		o.waterRest = o.waterPoint;
	}

	return FinalizeVertex( o );
}


// Use per-pixel DDGI/IBL instead of choosing one baked probe volume for the entire surface.
#define NEEDS_LIGHT_PROBE false
#define S_DIFFUSE_TWO_SIDED 1
#include "sbox/pixel.slangh"
#include "sbox/water/detail.slangh"
#include "sbox/water/overlays.slangh"

// A WaterBody draws the surface twice, the underside with flipped winding, so each draw shows one side.
RenderState( CullMode, BACK );

bool HasRefractionTexture < Attribute( "HasRefractionTexture" ); Default( 0 ); >;
bool HasPlanarReflection < Attribute( "HasPlanarReflection" ); Default( 0 ); >;
bool ReflectionEnabled < Attribute( "ReflectionEnabled" ); Default( 1 ); >;
Texture2D RefractionTexture < Attribute( "RefractionTexture" ); SrgbRead( false ); >;
float4 RefractionViewport < Attribute( "RefractionViewport" ); Default4( 0, 0, 1, 1 ); >;
Texture2D PlanarReflectionTexture < Attribute( "PlanarReflectionTexture" ); SrgbRead( false ); >;
Texture2D PlanarReflectionDepthTexture < Attribute( "PlanarReflectionDepthTexture" ); SrgbRead( false ); >;
// Lit colour, and how much of it covers the captured scene behind: zero transmits it, one is opaque.
float3 SurfaceColor < UiType( Color ); Default3( 0.01, 0.171, 0.262 ); UiGroup( "Surface,10/10" ); >;
float Opacity < Default( 0.5 ); Range( 0, 1 ); UiGroup( "Surface,10/20" ); >;
float g_fRoughness < Default( 0 ); Range( 0, 1 ); UiGroup( "Surface,10/30" ); >;

float3 UndersideColor < UiType( Color ); Default3( 0.01, 0.171, 0.262 ); UiGroup( "Underside,50/10" ); >;
float UndersideOpacity < Default( 0 ); Range( 0, 1 ); UiGroup( "Underside,50/20" ); >;

float RefractionStrength < Default( 1 ); Range( 0, 10 ); UiGroup( "Refraction,30/10" ); >;

// WaterFogColor tints the refraction fog and supplies the default underwater colour.
// WaterBody uses UnderwaterFogColor underwater when OverrideUnderwaterFogColor is enabled.
float3 WaterFogColor < UiType( Color ); Default3( 0.01, 0.171, 0.262 ); UiGroup( "Through-Surface Fog,35/10" ); >;
float2 WaterFogDepthRange < Default2( 0, 128 ); Range2( 0, 0, 4096, 4096 ); UiGroup( "Through-Surface Fog,35/20" ); >;
float WaterFogDepthCurve < Default( 0.5 ); Range( 0.1, 4 ); UiGroup( "Through-Surface Fog,35/30" ); >;
// Retain CPU-only parameters in compiled materials, even though no GPU instruction reads them.
Float3Attribute( WaterFogColor, WaterFogColor );
FloatAttribute( WaterFogStart, WaterFogDepthRange.x );
FloatAttribute( WaterFogEnd, WaterFogDepthRange.y );
FloatAttribute( WaterFogDepthCurve, WaterFogDepthCurve );

// The caustics projector runs separately. The texture attribute retains its texture in the compiled material.
CreateInputTexture2D( Caustics, Linear, 8, "", "", "Caustics,40/10", Default3( 1, 1, 1 ) );
// The projector uses alpha as coverage; RGB-only packing would leave it at zero.
Texture2D g_tCaustics < Channel( RGBA, Box( Caustics ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
TextureAttribute( WaterCaustics, g_tCaustics );
float CausticsIntensity < Default( 1 ); Range( 0, 8 ); UiGroup( "Caustics,40/15" ); >;
float CausticsBrightness < Default( 1 ); Range( 0, 16 ); UiGroup( "Caustics,40/20" ); >;
float CausticsContrast < Default( 1 ); Range( 0, 8 ); UiGroup( "Caustics,40/30" ); >;
float CausticsScale < Default( 1 ); Range( 0.01, 16 ); UiGroup( "Caustics,40/35" ); >;
FloatAttribute( CausticsIntensity, CausticsIntensity );
FloatAttribute( CausticsBrightness, CausticsBrightness );
FloatAttribute( CausticsContrast, CausticsContrast );
FloatAttribute( CausticsScale, CausticsScale );

#include "sbox/water/lighting.slangh"

// Schiffe: the engine's WaterShade (sbox/water/lighting.slangh, engine 26.12.18) with the sun lit by a tight lobe; see OceanShade.
// Re-copy it with the engine's water shader when the engine changes.
float OceanSunRoughness < Default( 0.1 ); Range( 0, 1 ); UiGroup( "Ocean,61/30" ); >;
float OceanSunGlint < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,61/40" ); >;
float OceanGloss < Default( 0.65 ); Range( 0, 2 ); UiGroup( "Ocean,61/45" ); >; // scales the sky and scene reflection
#define OCEAN_SUN_ROUGHNESS OceanSunRoughness
#define OCEAN_SUN_GLINT OceanSunGlint
float4 OceanShade( Material m, CombinerInput input, float3 reflection, float3 capturedReflection, float capturedReflectionWeight, float fresnel, float3 transmitted, float transmittedCoverage, bool underwater, float glint )
{
	// Water starts at two percent reflectance, independent of its surface colour.
	input.vSpecularColor = float3( 0.02037, 0.02037, 0.02037 );
	LightingTerms_t lighting = InitLightingTerms();
	// Schiffe: the sun is lit with its own tight lobe. With the filtered (Toksvig) roughness, every swell face that tilts towards
	// a low sun became a large soft white patch over the board (the in-game sun stands 10-15 degrees high, ahead of the camera).
	// A tight lobe turns that into thin, sparkling glints along the crests; reflections keep the filtered roughness.
	CombinerInput sunInput = input;
	sunInput.vRoughness = min( input.vRoughness, OCEAN_SUN_ROUGHNESS );
	ComputeDirectLighting( lighting, sunInput );
	CalculateIndirectLighting( lighting, input );
	float3 diffuseAo = CalculateDiffuseAmbientOcclusion( input, lighting );
	float3 specularAo = CalculateSpecularAmbientOcclusion( input, lighting );
	float3 diffuse = (lighting.vDiffuse.rgb * lerp( 1, diffuseAo, input.flAmbientOcclusionDirectDiffuse )
		+ lighting.vIndirectDiffuse.rgb * diffuseAo) * input.vDiffuseColor.rgb;
	float3 directSpecular = underwater ? 0 : lighting.vSpecular.rgb * lerp( 1, specularAo, input.flAmbientOcclusionDirectSpecular ) * OCEAN_SUN_GLINT * glint;
	float3 selectedFactor = 0;
	if ( !underwater && ReflectionEnabled )
	{
		// Correct the Schlick factor to water's dielectric Fresnel while preserving the BRDF's roughness response.
		float cosine = saturate( dot( WaterSurfaceToEye( m.WorldPosition ), m.Normal ) );
		float grazing = pow( 1 - cosine, 5 );
		float waterSchlick = 0.02037 + (1 - 0.02037) * grazing;
		float fresnelCorrection = fresnel / max( waterSchlick, 0.0001 );

		// The first BRDF texel loses energy at grazing angles and low roughness. Clamp only the lookup to the second
		// texel centre.
		uint brdfWidth, brdfHeight;
		BRDFLookup.GetDimensions( brdfWidth, brdfHeight );
		float lookupCosine = max( cosine, 1.5 / brdfWidth );
		float3 reflectionFactor = CalcBRDFReflectionFactor( lookupCosine, IsotropicRoughnessFromAnisotropicRoughness( input.vRoughness ), input.vSpecularColor );
		selectedFactor = reflectionFactor * fresnelCorrection * specularAo * OceanGloss;
	}

	float3 indirectSpecular = reflection * selectedFactor;
	// Emissive decals remain visible without scene lights.
	float4 color = float4( diffuse + directSpecular + indirectSpecular + transmitted + m.Emission, 1 );
	if ( g_bWireframeMode )
		return g_vWireframeColor;
	if ( ToolsVis::WantsToolsVis() )
		return ShadingModelStandard::DoToolsVis( color, m, lighting );
	if ( !g_bFogEnabled )
		return color;

	// Water fog replaces the capture's scene atmosphere. Apply the viewer's analytic fog
	// only to radiance and coverage that do not already contain it; fog is affine (A*C+B).
	float3 reflectedCapture = capturedReflection * selectedFactor;
	float3 reflectedCoverage = capturedReflectionWeight * selectedFactor;
	// The capture's oblique far plane clips what lies under the farthest water, so it holds no fog there.
	float captured = saturate( 2 - 4 * distance( m.WorldPosition, g_vCameraPositionWs ) / g_flFarPlane );
	float3 remote = transmitted * captured + reflectedCapture;
	float3 remoteCoverage = transmittedCoverage * captured + reflectedCoverage;
	float3 foggedRemote = (RefractionHasSceneFog ? transmitted * captured : 0) + reflectedCapture;
	float3 foggedCoverage = (RefractionHasSceneFog ? transmittedCoverage * captured : 0) + reflectedCoverage;
	float3 scatter = Fog::Apply( m.WorldPosition, 0 );
	float3 transmission = Fog::Apply( m.WorldPosition, 1 ) - scatter;
	float3 foggedColor = transmission * (color.rgb - foggedRemote)
		+ scatter * (1 - foggedCoverage) + foggedRemote;

	// Both captures already contain volumetric fog, independently of their analytic override, except planar reflection views.
	bool planar = !underwater && ReflectionMode == REFLECTION_MODE_PLANAR && WaterHasPlanarReflection();
	float3 volumeRemote = foggedRemote + transmission * (remote - foggedRemote) - (planar ? reflectedCapture : 0);
	float3 volumeCoverage = foggedCoverage + transmission * (remoteCoverage - foggedCoverage) - (planar ? reflectedCoverage : 0);
	float3 volumeScatter = ApplyVolumetricFog( 0, m.WorldPosition, m.ScreenPosition.xy );
	float3 volumeLocal = ApplyVolumetricFog( foggedColor - volumeRemote, m.WorldPosition, m.ScreenPosition.xy );
	return float4( volumeLocal + volumeRemote - volumeScatter * volumeCoverage, 1 );
}

#include "sbox/forward_normals.slangh"

// ---------------------------------------------------------------------------------------------------------------------
// Schiffe: the wind sea. The engine's four swell bands sit at fixed angles (0, 31, -24, 57 degrees) and lengths, so on their
// own they form a regular lattice: the sun glitter breaks into rows of blocks and the sea looks uniform. These pixel-only
// bands add the short wind waves a real sea has: a spread of directions around the wind, a constant slope per band
// (an equilibrium-range spectrum), deep-water dispersion on the shared wave clock, and a large-scale gust field. Bands too
// small for a pixel fade out, and their slope variance widens the specular lobe instead (Toksvig), so distant glitter
// becomes a smooth sun path rather than aliased sparkle.
// ---------------------------------------------------------------------------------------------------------------------
float OceanChop < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,60/10" ); >;         // total mean-square slope of the wind sea (Cox-Munk)
float OceanBands < Default( 16 ); Range( 0, 32 ); UiGroup( "Ocean,60/20" ); >;      // band count (graphics quality)
float OceanGust < Default( 0.5 ); Range( 0, 1 ); UiGroup( "Ocean,60/40" ); >;       // how patchy the wind sea is
float OceanWhitecaps < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,60/50" ); >;    // 0 none, 1 fresh breeze, 2 gale
float3 OceanFoamColor < UiType( Color ); Default3( 0.82, 0.86, 0.86 ); UiGroup( "Ocean,60/60" ); >;
float3 OceanScatterColor < UiType( Color ); Default3( 0, 0, 0 ); UiGroup( "Ocean,60/70" ); >; // light through the crests, pre-lit
float3 OceanSunDirection < Default3( 0, 0, 1 ); UiGroup( "Ocean,60/80" ); >;        // towards the sun
// Look from the tactical camera (ADR-0024): wind-sea range, sun lobe, peak glow, breaking, foam trails, current.
float OceanWindStart < Default( 1 ); Range( 0.5, 8 ); UiGroup( "Ocean,60/95" ); >;
float OceanWindStep < Default( 1.1 ); Range( 1, 2 ); UiGroup( "Ocean,60/96" ); >;
float2 OceanWindResolve < Default2( 0.02, 0.05 ); Range2( 0, 0, 4, 4 ); UiGroup( "Ocean,60/97" ); >;
float OceanSwellResolve < Default( 1 ); Range( 0.1, 4 ); UiGroup( "Ocean,60/98" ); >;
float OceanRoughCap < Default( 0.3 ); Range( 0, 1 ); UiGroup( "Ocean,60/99" ); >;
float OceanCrestContrast < Default( 0.4 ); Range( 0, 4 ); UiGroup( "Ocean,61/10" ); >;
float OceanBodyLight < Default( 0 ); Range( 0, 4 ); UiGroup( "Ocean,61/20" ); >;
float OceanPeakLight < Default( 4 ); Range( 0, 8 ); UiGroup( "Ocean,61/50" ); >;
float OceanBreak < Default( 0.4 ); Range( 0, 1 ); UiGroup( "Ocean,61/60" ); >;
float OceanFoamTrail < Default( 1.2 ); Range( 0, 2 ); UiGroup( "Ocean,61/70" ); >;
float2 OceanCurrent < Default2( 0, 0 ); Range2( -500, -500, 500, 500 ); UiGroup( "Ocean,61/80" ); >;
float2 OceanPeakRange < Default2( 0.2, 0.7 ); Range2( 0, 0, 2, 2 ); UiGroup( "Ocean,61/90" ); >;
float OceanPeakHeight < Default( 0.5 ); Range( 0, 1 ); UiGroup( "Ocean,61/91" ); >;
// Form light (ADR-0030): shades the long swells by which way they face, so they read as volumes from above. The light comes from
// the side of the view, not from the sun ahead of the camera; colours multiply the water's body colour.
float OceanFormLight < Default( 0 ); Range( 0, 16 ); UiGroup( "Ocean,61/92" ); >;   // contrast (0 = off)
float3 OceanFormDirection < Default3( 0, 1, 0 ); UiGroup( "Ocean,61/93" ); >;       // horizontal, towards the light (world)
float3 OceanFormLit < Default3( 1, 1, 1 ); UiGroup( "Ocean,61/94" ); >;
float3 OceanFormShade < Default3( 1, 1, 1 ); UiGroup( "Ocean,61/95" ); >;
// Steady grid (ADR-0034): how far the tactical grid ignores the swell on screen. 0 = it rides the waves, 1 = it stays as on a flat sea.
float OceanGridSteady < Default( 0 ); Range( 0, 1 ); UiGroup( "Ocean,61/96" ); >;

// Schiffe: the sea under the sea fog (SeaFog.cs, ADR-0032). The fog sheets are translucent, so foam, glints and ripples showed
// through them. SeaFog sends its cover (without the fog's noise) and the shader calms the water where the fog lies on screen.
Texture2D OceanFogCover < Attribute( "OceanFogCover" ); SrgbRead( false ); >;
float4 OceanFogFrame < Attribute( "OceanFogFrame" ); Default4( 0, 0, 1, 0 ); >; // the grid's centre (world xy), 1 / cell size, height of the mean sea
float4 OceanFogGrid < Attribute( "OceanFogGrid" ); Default4( 10, 10, 4, 44 ); >; // rows, columns, cells of fine margin, cells of coarse reach
float4 OceanFogTexels < Attribute( "OceanFogTexels" ); Default4( 16, 8, 0, 0 ); >; // texels per cell: fine, coarse
Texture2D SeaFogNoise < Attribute( "SeaFogNoise" ); SrgbRead( false ); >;         // the fog's drifting noise, which frays its edges
float4 SeaFogDrift < Attribute( "SeaFogDrift" ); Default4( 0, 0, 0, 0 ); >;
float4 OceanFogTint < Attribute( "OceanFogTint" ); Default4( 0, 0, 0, 0 ); >;  // the fog's colour, how far the water takes it
float OceanFogCalm < Attribute( "OceanFogCalm" ); Default( 0 ); >;             // 0 = no fog, 1 = no foam or glint left under full fog

// Texel of a cell coordinate along one axis (the cover is coarse, fine over the grid and its margin, coarse): SeaFog.AxisCells inverted.
float OceanFogTexel( float cell, float cells )
{
	float inner = clamp( cell, -OceanFogGrid.z, cells + OceanFogGrid.z );
	return (inner + OceanFogGrid.z) * OceanFogTexels.x + (cell - inner + OceanFogGrid.w) * OceanFogTexels.y;
}

// How calm the fog makes the water at a point of the surface (world xy), 0..1, with the frayed edge of sea_fog_volume.shader (Veil).
float OceanFogCalmAt( float2 xy )
{
	if ( !( OceanFogCalm > 0 ) )
		return 0;

	float2 fray = float2( SeaFogNoise.SampleLevel( g_sBilinearWrap, (xy - SeaFogDrift.zw) / 6000, 0 ).r,
		SeaFogNoise.SampleLevel( g_sBilinearWrap, (xy.yx - SeaFogDrift.wz + 2900) / 6000, 0 ).r ) - 0.5;
	xy += fray * 0.35 / OceanFogFrame.z;
	float2 cell = OceanFogGrid.xy * 0.5 - (xy - OceanFogFrame.xy) * OceanFogFrame.z;
	float2 texel = float2( OceanFogTexel( cell.x, OceanFogGrid.x ), OceanFogTexel( cell.y, OceanFogGrid.y ) );
	float2 size;
	OceanFogCover.GetDimensions( size.x, size.y );
	float cover = OceanFogCover.SampleLevel( g_sBilinearClamp, texel / size, 0 ).r;
	return smoothstep( 0.32, 0.8, cover ) * OceanFogCalm; // a shot cell keeps a light veil (cover about 0.4) and most of its sea
}

float OceanHash( float2 p )
{
	uint2 q = uint2( int2( floor( p ) ) ) * uint2( 1597334673u, 3812015801u );
	uint n = (q.x ^ q.y) * 1597334673u;
	return float( n >> 8 ) * (1.0 / 16777216.0);
}

float OceanHash1( float i )
{
	return OceanHash( float2( i, i * 1.618 + 17.0 ) );
}

float OceanNoise( float2 p )
{
	float2 i = floor( p );
	float2 f = frac( p );
	f = f * f * (3 - 2 * f);
	float a = OceanHash( i );
	float b = OceanHash( i + float2( 1, 0 ) );
	float c = OceanHash( i + float2( 0, 1 ) );
	float d = OceanHash( i + float2( 1, 1 ) );
	return lerp( lerp( a, b, f.x ), lerp( c, d, f.x ), f.y );
}

float2 OceanWind()
{
	float a = radians( OceanWindAngle );
	return float2( cos( a ), sin( a ) );
}

// Large patches where the wind blows harder (cat's paws): 0.35..1.65 times the mean chop at full gustiness.
float OceanGustAt( float2 rest )
{
	float2 drift = OceanWind() * WaveTime * 60;
	float n = OceanNoise( (rest - drift) / 9000 ) * 0.65 + OceanNoise( (rest - drift * 1.6) / 3100 + 7.3 ) * 0.35;
	return lerp( 1, 0.35 + 1.3 * smoothstep( 0.2, 0.8, n ), saturate( OceanGust ) );
}

// Height gradient of the wind sea at a rest point, and the slope variance the pixel footprint filtered out of it.
float2 OceanWindSea( float2 rest, float footprint, float gust, out float variance )
{
	variance = 0;
	int bands = (int)clamp( OceanBands, 0, 32 );
	if ( !( OceanChop > 0 ) || bands <= 0 || WaveHeight <= 0 )
		return 0;

	// Each band carries about the same share of the mean-square slope (a band's slope k*a*cos has a variance of (k*a)^2 / 2);
	// the longest few ramp in, so no single long band reads as a regular stripe pattern. Wavelengths are jittered and
	// directions are random over a wide fan around the wind and the scales sit close, so the bands blend into texture.
	float bandSlope = sqrt( 2 * OceanChop / bands ) * gust;
	float wind = radians( OceanWindAngle );
	float k = 2 * OceanPi / (OceanWaveLength() * OceanShortestRatio) * OceanWindStart; // below the shortest sea component
	float2 slope = 0;

	[loop]
	for ( int i = 0; i < bands; i++ )
	{
		float t = (float)i / max( bands - 1, 1 );
		float spread = lerp( 0.9, 1.6, t ); // short waves spread wider around the wind
		float angle = wind + (OceanHash1( i + 1 ) * 2 - 1) * spread; // random over a wide fan: no two-direction weave
		float2 d = float2( cos( angle ), sin( angle ) );
		float kj = k * (0.9 + 0.2 * OceanHash1( i * 3 + 11 ));
		float ramp = saturate( 0.35 + i * 0.22 );
		// Drawn only where a band spans several pixels; farther out its slope goes into the roughness (Toksvig) as glitter.
		float resolved = 1 - smoothstep( OceanWindResolve.x, OceanWindResolve.y, footprint * kj );
		float phase = kj * dot( d, rest - OceanCurrent * WaveTime ) - sqrt( OceanGravity * kj ) * WaveTime + OceanHash1( i * 7 + 3 ) * 6.2831853;
		float s = bandSlope * ramp;
		slope += d * (s * resolved * cos( phase ));
		variance += s * s * 0.5 * (1 - resolved * resolved);
		k *= OceanWindStep; // close scales overlap into texture instead of separate stripe sets
	}

	return slope;
}

// Lacy foam structure, 0..1, anchored to the water (rest coordinates) and drifting with the wind. Ridged noise gives the
// network of lines broken foam forms; it fades to its mean where a pixel covers more than one cell.
float OceanFoamLace( float2 rest, float footprint )
{
	float2 p = rest - OceanCurrent * WaveTime + OceanWind() * WaveTime * 25;
	// Foam is torn into streaks along the wind: in the wind's frame the lace is stretched along the wind.
	float2 wind = OceanWind();
	p = float2( dot( p, wind ) * 0.45, dot( p, float2( -wind.y, wind.x ) ) );
	float lace = 0;
	float weight = 0;
	float scale = 260;
	float amplitude = 1;
	[unroll]
	for ( int octave = 0; octave < 3; octave++ )
	{
		float n = OceanNoise( p / scale + octave * 3.1 );
		float ridge = 1 - abs( n * 2 - 1 );
		float filtered = lerp( ridge, 0.5, saturate( footprint / scale * 2 ) );
		lace += filtered * amplitude;
		weight += amplitude;
		scale *= 0.42;
		amplitude *= 0.6;
		p = float2( p.x * 0.8 - p.y * 0.6, p.x * 0.6 + p.y * 0.8 );
	}

	return lace / weight;
}

// Schiffe: surf on the islands' shores (ShoreFoam.cs; the ground is read by OceanShoreGround above). Where the drawn water runs
// thin over the ground it is swash foam, which climbs the beach and drains with every wave; over the shallow ramp in front of the
// beach, lines of surf roll in towards the shore (lines of equal depth run along the coast), torn by the lace and brightest where a
// crest comes in.
// Foam cover 0..1 where the sea meets the shore, at a point of the surface (world), given how high the crest is there (about 1 on
// a big crest) and the water's lace.
float OceanShoreFoam( float3 world, float crest, float lace, float footprint )
{
	float ground = OceanShoreGround( world.xy );
	float depth = world.z - ground; // the water's thickness over the ground
	float near = smoothstep( -290, -170, ground ); // only over the slope: a deep trough in open water is no shore
	if ( depth > 220 || near <= 0 )
		return 0;

	// Swash: the thin sheet at the water's edge, frothy and broken at its back.
	float edge = 1 - smoothstep( 2, 34 + footprint * 0.05, depth );
	float swash = edge * saturate( 0.55 + lace * 0.8 );
	// Surf lines rolling in: the phase runs along the depth and with time, so a line moves to shallower water.
	float shallow = 1 - smoothstep( 20, 170, depth );
	float phase = depth / 60 + WaveTime * 0.32 + (lace - 0.5) * 0.9;
	float wave = frac( phase );
	float line = smoothstep( 0.7, 0.93, wave ) * (1 - smoothstep( 0.95, 1.0, wave ));
	line = lerp( line, 0.25, saturate( footprint / 120 ) ); // far away the lines blend to a light wash
	float rising = saturate( 0.45 + crest * 0.55 );
	float surf = shallow * line * saturate( lace * 1.6 - 0.25 ) * rising;
	// A faint churned haze over the shallowest ramp.
	float haze = shallow * shallow * 0.22 * saturate( lace * 1.5 - 0.3 );
	return saturate( max( swash, surf * 0.9 ) + haze ) * near;
}

// Schiffe: hull foam (ADR-0025), computed here per pixel instead of a painted decal. HullFoamBuffers sends every visible ship's
// pose, its real waterline (the model's half-beam at four heights, stern to bow) and a few seconds of history of the water
// working against the hull at stations along both sides. A pixel's distance to where the water actually meets the hull gives the
// time its foam left the hull (distance over spread speed); the history at that time and station, decayed, is the foam here.
Texture2D OceanHullPose < Attribute( "OceanHullPose" ); SrgbRead( false ); >;       // 4 texels per ship (row)
Texture2D OceanHullShape < Attribute( "OceanHullShape" ); SrgbRead( false ); >;     // 64 columns stern to bow per ship (row)
Texture2D OceanHullHistory < Attribute( "OceanHullHistory" ); SrgbRead( false ); >; // time ring (columns) x stations (rows)
int OceanHullCount < Attribute( "OceanHullCount" ); Default( 0 ); >;
float4 OceanHullClock < Attribute( "OceanHullClock" ); Default4( 0, 20, 256, 16 ); >;  // head column, samples per second, columns, stations
float4 OceanHullLevels < Attribute( "OceanHullLevels" ); Default4( -200, -70, 60, 190 ); >; // heights of the four half-beams
float OceanHullTime < Attribute( "OceanHullTime" ); Default( 0 ); >;                // seconds, for the outward-moving lace

// The hull's half-beam at fraction s of its length (stern 0, bow 1) and height z above its rest waterline.
float OceanHullHalfBeam( int ship, float s, float z )
{
	float c = saturate( s ) * 63;
	int c0 = min( (int)c, 62 );
	float4 a = lerp( OceanHullShape.Load( int3( c0, ship, 0 ) ), OceanHullShape.Load( int3( c0 + 1, ship, 0 ) ), saturate( c - c0 ) );
	float4 l = OceanHullLevels;
	if ( z <= l.y )
		return lerp( a.x, a.y, saturate( (z - l.x) / (l.y - l.x) ) );
	if ( z <= l.z )
		return lerp( a.y, a.z, (z - l.y) / (l.z - l.y) );
	return lerp( a.z, a.w, saturate( (z - l.z) / (l.w - l.z) ) );
}

float OceanHullHistoryAt( int row, float column )
{
	float columns = OceanHullClock.z;
	column -= columns * floor( column / columns );
	int c0 = (int)column;
	int c1 = (c0 + 1) % (int)columns;
	return lerp( OceanHullHistory.Load( int3( c0, row, 0 ) ).r, OceanHullHistory.Load( int3( c1, row, 0 ) ).r, column - c0 );
}

// Foam cover 0..1 around the hulls at a point on the surface (world), given the water's own foam lace there.
float OceanHullFoam( float3 world, float footprint, float lace )
{
	float cover = 0;
	[loop]
	for ( int ship = 0; ship < OceanHullCount; ship++ )
	{
		float4 p0 = OceanHullPose.Load( int3( 0, ship, 0 ) ); // centre, heading, reach
		float2 rel = world.xy - p0.xy;
		if ( dot( rel, rel ) > p0.w * p0.w )
			continue;

		float4 p1 = OceanHullPose.Load( int3( 1, ship, 0 ) ); // half length, waterline height, slope along, slope across
		float4 p2 = OceanHullPose.Load( int3( 2, ship, 0 ) ); // the ship's cells: centre and half size
		float4 p3 = OceanHullPose.Load( int3( 3, ship, 0 ) ); // flow along the hull, spread speed, lifetime, waterline froth
		float2 axis = float2( cos( p0.z ), sin( p0.z ) );
		float2 local = float2( dot( rel, axis ), dot( rel, float2( -axis.y, axis.x ) ) );
		float2 cell = world.xy - p2.xy;
		float2 edge = p2.zw - abs( float2( dot( cell, axis ), dot( cell, float2( -axis.y, axis.x ) ) ) );
		float room = min( edge.x, edge.y ); // the foam stays inside the ship's cells (PoC F17)
		if ( room <= 0 )
			continue;

		// Where the water meets the hull: the hull's side at the height the water stands at here, so the line follows the model as
		// the bow digs in, the ship rolls or a flared side comes out of the water.
		float hullLength = 2 * p1.x;
		float z = world.z - (p1.y + p1.z * local.x + p1.w * local.y);
		float s = local.x / hullLength + 0.5;
		float hw = OceanHullHalfBeam( ship, s, z );
		float ay = abs( local.y );
		float d;
		if ( s >= 0 && s <= 1 )
		{
			// Distance to a sloping side (the fine bow): the half-beam difference shrinks by the side's slope.
			float ds = s < 0.5 ? 0.01 : -0.01;
			float slope = (OceanHullHalfBeam( ship, s + ds, z ) - hw) / (ds * hullLength);
			d = (ay - hw) * rsqrt( 1 + slope * slope );
		}
		else
		{
			float2 beyond = float2( abs( s - saturate( s ) ) * hullLength, max( ay - hw, 0 ) );
			d = sqrt( dot( beyond, beyond ) );
		}
		if ( d < -40 )
			continue; // under the hull
		d = max( d, 0 );
		// Fade out over the room between the hull and the cell's edge, so the foam thins out instead of ending in a straight line.
		float clip = smoothstep( 0, 0.7, room / max( room + d, 1 ) );

		// When and where this foam left the hull: it spreads outward while the water streams past.
		float spread = max( p3.y, 1 );
		float life = max( p3.z, 0.1 );
		float tau = min( d / spread, (OceanHullClock.z - 2) / OceanHullClock.y );
		float source = s - p3.x * tau / hullLength;
		float station = clamp( saturate( source ) * OceanHullClock.w - 0.5, 0, OceanHullClock.w - 1 );
		int s0 = (int)station;
		int s1 = min( s0 + 1, (int)OceanHullClock.w - 1 );
		int row = (ship * 2 + (local.y >= 0 ? 0 : 1)) * (int)OceanHullClock.w;
		float column = OceanHullClock.x - tau * OceanHullClock.y;
		float made = lerp( OceanHullHistoryAt( row + s0, column ), OceanHullHistoryAt( row + s1, column ), station - s0 );
		float density = made * exp( -tau / life );

		// Foam keeps the pattern it had when it left the hull, so the pattern travels outward with it (a fixed pattern speed: the
		// real spread changes, and the pattern would swim). Noise in turned frames, like the whitecap lace, so no grid shows.
		float2 q = float2( source * hullLength, (OceanHullTime - tau) * 100 ) + ship * 517.3;
		float clump = 0;
		float ridge = 0;
		float scale = 170;
		float amplitude = 1;
		float weight = 0;
		[unroll]
		for ( int octave = 0; octave < 3; octave++ )
		{
			q = float2( q.x * 0.8 - q.y * 0.6, q.x * 0.6 + q.y * 0.8 );
			float n = lerp( OceanNoise( q / scale + octave * 5.3 ), 0.5, saturate( footprint / scale * 2 ) );
			clump += n * amplitude;
			ridge += (1 - abs( n * 2 - 1 )) * amplitude;
			weight += amplitude;
			scale *= 0.42;
			amplitude *= 0.55;
		}
		clump = clump / weight * 0.75 + lace * 0.25;
		ridge /= weight;

		// Thick foam lies in solid patches, thin foam breaks into strands, and a froth line hugs the hull where the water meets it.
		float thick = 1 - exp( -density * 0.8 );
		float patches = saturate( (thick - (1 - clump) * 1.1 + 0.05) * 3.5 ); // even dense foam has holes
		float strands = saturate( (ridge - 0.8 + thick * 0.3) * 5 ) * saturate( thick * 3 ) * 0.85;
		float line = p3.w * exp( -d / max( 30, footprint ) ) * (0.55 + 0.6 * clump);
		float here = max( max( patches, strands ), line );
		cover = max( cover, saturate( here ) * clip );
	}

	return cover;
}

// Whitecaps: x = breaking crests, where the swell compresses (the Jacobian determinant falls); y = old foam, scattered
// patches left behind and, in a gale, streaks along the wind. Both 0..1.
float2 OceanWhitecapCover( float2 rest, float3 jacobian, float height, float gust, float footprint )
{
	if ( !( OceanWhitecaps > 0 ) || WaveHeight <= 0 )
		return 0;

	float determinant = jacobian.x * jacobian.z - jacobian.y * jacobian.y;
	float compression = (1 - determinant) / max( 0.99 * saturate( WaveSteepness ), 0.05 ); // about 1 at the sharpest crest
	float amount = OceanWhitecaps * (0.5 + 0.5 * gust); // gusts gather whitecaps, but they break everywhere
	float threshold = 1.0 - 0.62 * saturate( amount * 0.5 ) - OceanBreak; // the confused sea compresses less than one long-crested train
	float crest = saturate( (compression - threshold) / 0.3 ) * saturate( height * 2 + 0.7 );
	// Where swells from different directions pile up, the peak gets too steep and breaks.
	crest = max( crest, saturate( (height - 0.55) * 3 ) * saturate( amount * 0.8 ) * 0.7 ); // lacy, not a solid cap

	// Old foam: patches that stay behind once a crest has broken, more of them in a gale.
	float2 p = rest - OceanCurrent * WaveTime + OceanWind() * WaveTime * 25;
	float patches = OceanNoise( p / 1400 + 11.7 ) * 0.6 + OceanNoise( p / 520 + 3.3 ) * 0.4;
	patches = lerp( patches, 0.5, saturate( footprint / 520 ) );
	float residual = smoothstep( 0.55, 0.85, patches ) * saturate( amount - 0.5 ) * 0.7;
	// Foam left behind a breaking crest: the swell has just compressed here (back slope of a crest) and the lace drifts off.
	residual = max( residual, saturate( (compression - threshold + 0.35) / 0.5 ) * saturate( -height + 0.9 ) * OceanFoamTrail * saturate( amount ) * smoothstep( 0.35, 0.75, patches ) );

	// Streaks along the wind in a gale (wind rows).
	float2 wind = OceanWind();
	float2 along = float2( dot( p, wind ), dot( p, float2( -wind.y, wind.x ) ) );
	float streak = OceanNoise( along / float2( 2600, 110 ) + 5.1 );
	streak = lerp( streak, 0.5, saturate( footprint / 110 ) );
	float streaks = smoothstep( 0.62, 0.92, streak ) * saturate( amount - 1.0 ) * 0.8;

	return float2( crest, saturate( residual + streaks ) );
}

float WaterFresnel( float cosine )
{
	float eta = 1 / 1.333;
	float sinTransmitted2 = eta * eta * (1 - cosine * cosine);
	float transmitted = sqrt( 1 - sinTransmitted2 );
	float rs = (eta * cosine - transmitted) / max( eta * cosine + transmitted, 0.0001 );
	float rp = (eta * transmitted - cosine) / max( eta * transmitted + cosine, 0.0001 );
	return saturate( (rs * rs + rp * rp) * 0.5 );
}

// Schiffe: where the tactical grid is read for a point of the drawn surface (surface space, z = height above the mean sea). The
// view ray is followed to a plane that keeps only a share of the wave's height, so the grid lies still on screen while the swell
// rolls through it. Seen from low down that shift would grow without bound: there the grid rides the waves again.
// OceanWaves.SteadySeat (the grid's floats) is the inverse: change them together.
float2 OceanSteadyPoint( float3 surface )
{
	float3 toSurface = surface - WaterLocal( g_vCameraPositionWs );
	float drop = -toSurface.z;
	if ( drop < 1 )
		return surface.xy;
	float steady = OceanGridSteady * smoothstep( 0.12, 0.3, drop / length( toSurface ) );
	return surface.xy + toSurface.xy * (steady * surface.z / drop);
}

// Schiffe: the engine's SampleWaterOverlays (sbox/water/overlays.slangh, engine 26.12.18), except that overlays marked with a hair of
// normal distortion (GridOverlay.SteadyMark: the grid and the cell highlights) are read at the steady point. Everything else
// (splash rings, slicks, shallows) belongs to the water and rides it.
float4 OceanSampleOverlays( float2 point, float2 steadyPoint, float3 normal, inout float roughness )
{
	float4 result = 0;
	float2 normalOffset = float2( dot( normal, AxisX ), dot( normal, AxisY ) );
	for ( int index = 0; index < WaterOverlayCount; index++ )
	{
		WaterOverlayData overlay = WaterOverlays[index];
		float2 at = overlay.Settings.z > 0 && overlay.Settings.z < 0.01 ? steadyPoint : point;
		float2 uv = float2( dot( overlay.U.xy, at ) + overlay.U.z, dot( overlay.V.xy, at ) + overlay.V.z );
		float2 offset = normalOffset * overlay.Settings.z;
		float2 warped = uv + float2( dot( overlay.U.xy, offset ), dot( overlay.V.xy, offset ) );
		// Derivatives must precede the divergent footprint rejection.
		float2 dx = ddx( warped );
		float2 dy = ddy( warped );
		if ( any( uv < 0 ) || any( uv > 1 ) || any( warped < 0 ) || any( warped > 1 ) )
			continue;

		float4 texel = Bindless::GetTexture2DSrgb( (int)overlay.Settings.x ).SampleGrad( OverlayFiltering, warped, dx, dy );
		float coverage = saturate( texel.a * overlay.Tint.a );
		float opacity = coverage * (1 - overlay.Settings.w);
		result.rgb = lerp( result.rgb, texel.rgb * overlay.Tint.rgb, opacity );
		result.a = opacity + result.a * (1 - opacity);
		roughness = lerp( roughness, overlay.Settings.y, coverage );
	}
	return result;
}

// Screen-space reflections read the normal and roughness from the water's own opaque pixels.
[shader( "pixel" )] ForwardOutput MainPs( PixelInput i )
{
	Material m = Material::Init( i );
	bool underwater = i.waterUnderside > 0.5;
	float2 point = i.waterPoint;
	float3 waveOffset;
	float2 gradient;
	float3 jacobian;
	float footprint = length( fwidth( i.waterRest ) );

	// Schiffe: the rest point is interpolated linearly across the clipmap triangles, but the real mapping from the surface point
	// back to its rest point is curved. With steep waves the error shows as facets and stripes along the mesh grid in the
	// glitter. Two Newton steps from the interpolated guess find this pixel's own rest point, so shading follows the true
	// surface instead of the triangles.
	float2 rest = i.waterRest;
	[unroll]
	for ( int refine = 0; refine < 2; refine++ )
	{
		WaterWaves( rest, footprint, WATER_PIXEL_FADE, waveOffset, gradient, jacobian );
		float2 error = rest + waveOffset.xy - point;
		float refineDet = max( jacobian.x * jacobian.z - jacobian.y * jacobian.y, 0.05 );
		rest -= float2( jacobian.z * error.x - jacobian.y * error.y, jacobian.x * error.y - jacobian.y * error.x ) / refineDet;
	}
	float swellVariance;
	float2 swellSlope;
	OceanSea( rest, footprint, WATER_PIXEL_FADE * OceanSwellResolve, waveOffset, gradient, jacobian, swellVariance, swellSlope );
	float steepness = length( gradient );
	// Schiffe: the sea calms over the islands' slopes and stays over the seabed, as in the vertex shader.
	waveOffset.z = OceanShoreCalm( WaterWorld( float3( point, 0 ) ).xy, waveOffset.z, gradient );
	swellSlope *= length( gradient ) / max( steepness, 0.0001 ); // calmer by the shore, as the drawn slope
	// Schiffe: under the sea fog only a hint of the swell is left, without ripples, glints or foam.
	float calm = underwater ? 0 : OceanFogCalmAt( WaterWorld( float3( point, 0 ) ).xy );
	float swell = 1 - 0.75 * calm;
	gradient *= swell;
	gradient += WaterBumpSlope( point ) * (1 - calm);

#if ( S_MODE_DEPTH )
	// Schiffe: the depth prepass only needs a plausible normal; skip the wind sea, cross seas and foam there.
	{
		float3 depthNormal = normalize( SurfaceNormal - AxisX * gradient.x - AxisY * gradient.y );
		return ForwardOut( DepthNormals::Output( underwater ? -depthNormal : depthNormal, max( 0.001, g_fRoughness ), 1 ), 0 );
	}
#endif

	// Schiffe: wind sea, filtered glints, whitecaps.
	float gust = OceanGustAt( rest );
	float windVariance;
	gradient += OceanWindSea( rest, footprint, gust, windVariance ) * (1 - calm);
	float lostVariance = windVariance + swellVariance;
	float crestHeight = WaveHeight > 0 ? waveOffset.z / (WaveHeight * 0.45) : 0; // about 1 on a big crest
	float2 whitecap = underwater ? 0 : OceanWhitecapCover( rest, jacobian, crestHeight, gust, footprint );
	float lace = OceanFoamLace( rest, footprint );
	// A breaking crest is white at its core and lacy at its edges; old foam is only the lace, a thin web on the water.
	float crestFoam = saturate( (whitecap.x + lace - 1.12) * 3.0 ) * saturate( whitecap.x * 3 );
	float oldFoam = saturate( (lace - 1 + whitecap.y * 0.5) * 5 ) * whitecap.y * 0.6;
	float foam = saturate( crestFoam + oldFoam ) * 0.92;
	// Schiffe: foam where the sea meets the hulls (ADR-0025).
	if ( !underwater && OceanHullCount > 0 )
		foam = max( foam, OceanHullFoam( WaterWorld( float3( point, waveOffset.z ) ), footprint, lace ) * 0.95 );
	// Schiffe: surf where the sea meets the islands (ShoreFoam.cs).
	float shoreFoam = !underwater && OceanShoreCount > 0 ? OceanShoreFoam( WaterWorld( float3( point, waveOffset.z ) ), crestHeight, lace, footprint ) : 0;
	shoreFoam *= 1 - calm;
	foam = max( foam * (1 - calm), shoreFoam );

	float3 normal = normalize( SurfaceNormal - AxisX * gradient.x - AxisY * gradient.y );
	// On the back of a steep crest seen at a grazing angle the normal can face away from the eye; its mirror ray then points
	// into the sea and reads as a black sliver. Bend such normals until they face the eye a little.
	if ( !underwater )
	{
		float3 eye = WaterSurfaceToEye( m.WorldPosition );
		float facingEye = dot( normal, eye );
		if ( facingEye < 0.08 )
			normal = normalize( normal + eye * (0.08 - facingEye) );
	}
	m.Normal = underwater ? -normal : normal;
	// GGX alpha squared grows by twice the slope variance the footprint averaged away (Toksvig).
	float baseRoughness = max( 0.001, g_fRoughness );
	float filteredRoughness = sqrt( sqrt( baseRoughness * baseRoughness * baseRoughness * baseRoughness + 2 * lostVariance ) );
	m.Roughness = lerp( min( filteredRoughness, OceanRoughCap ), 0.75, foam ); // above ~0.3 the sea turns dull and the engine's rough lighting blocky
	float2 steadyPoint = underwater ? point : OceanSteadyPoint( WaterLocal( m.WorldPosition ) );
	float4 overlay = OceanSampleOverlays( point, steadyPoint, normal, m.Roughness );
	// Whitecaps lie under the overlays (grid, hull foam), like an overlay of the lowest sort layer.
	float foamCover = foam * (1 - overlay.a);
	overlay.rgb += OceanFoamColor * foamCover;
	overlay.a += foamCover;
	// The surf lies over the shallows' tint (it is the water's own foam breaking on the beach).
	float shoreCover = shoreFoam * 0.9;
	overlay.rgb = lerp( overlay.rgb, OceanFoamColor, shoreCover );
	overlay.a = lerp( overlay.a, 1, shoreCover );

	// Keep colour-pass bindings out of the depth variant.
#if ( S_MODE_DEPTH )
	return ForwardOut( DepthNormals::Output( m.Normal, m.Roughness, 1 ), 0 );
#else
	// Screen-space reflections trace the mean plane, a mirror view the wave ray reads below
	uint normals = ForwardNormalsPack( underwater ? -SurfaceNormal : SurfaceNormal, max( 0.001, g_fRoughness ) );
	float3 view = WaterSurfaceToEye( m.WorldPosition );
	float2 distortion = Vector3WsToVs( normal - SurfaceNormal ).xy * float2( 0.1, -0.1 );

	float2 uv = CalculateViewportUv( i.vPositionSs.xy );
	float fresnel = !underwater && ReflectionEnabled ? WaterFresnel( saturate( dot( m.Normal, view ) ) ) : 0;
	fresnel *= 1 - foam * 0.85; // foam is rough and white: it hides the mirror
	float reflectedCoverage = fresnel;
	float transmission = HasRefractionTexture ? 1 - saturate( underwater ? UndersideOpacity : Opacity ) : 0;
	float3 refraction = 0;
	if ( HasRefractionTexture )
	{
		float2 refractUv = clamp( uv + distortion * RefractionStrength * (underwater ? 2.0 : 0.25), 0.001, 0.999 );
		refraction = RefractionTexture.SampleLevel( g_sBilinearClamp,
			RefractionViewport.xy + refractUv * RefractionViewport.zw, 0 ).rgb;
		// Schiffe: towards the horizon the capture finds no water fog, only the sky, and the sea turned grey behind a hard edge.
		// The open sea is fully fogged (WaterFogDepthRange), so far water takes the fog colour itself.
		if ( !underwater )
			refraction = lerp( refraction, WaterFogColor, smoothstep( 30000, 60000, distance( m.WorldPosition, g_vCameraPositionWs ) ) );
	}
	// Schiffe: the light coming up through the water is dimmer in the troughs (more water above the view ray) and brighter under
	// the thin crests: the swell reads even under a flat grey sky.
	if ( !underwater )
	{
		refraction *= lerp( 1, 0.45 + 1.1 * saturate( crestHeight * 0.55 + 0.5 ), OceanCrestContrast * swell );
		// Slopes facing the sun let more light into the water than the flat sea, slopes facing away less.
		float3 sunDir = normalize( OceanSunDirection );
		float tilt = dot( normal, sunDir ) - dot( SurfaceNormal, sunDir );
		// A soft limit (never black: the far side of a wave still glows a little). A hard clamp cut the chop's tilt into flat,
		// hard-edged patches that read as pixels from the tactical camera.
		float lift = OceanBodyLight * tilt * 2 / 0.6;
		refraction *= 1 + 0.6 * lift / (1 + abs( lift ));
		// Schiffe: form light (ADR-0030). Only the long swells, so the small waves can't draw dark patches, and softly limited.
		float form = OceanFormLight * dot( normalize( SurfaceNormal - AxisX * swellSlope.x - AxisY * swellSlope.y ), OceanFormDirection );
		form /= 1 + abs( form );
		refraction *= lerp( 1, form > 0 ? OceanFormLit : OceanFormShade, abs( form ) * swell );
		refraction = lerp( refraction, OceanFogTint.rgb, OceanFogTint.a * calm ); // milky under the fog; the markers lie above this
	}
	float3 coveredColor = (underwater ? UndersideColor : SurfaceColor) * (1 - transmission) * (1 - overlay.a) + overlay.rgb;
	transmission *= 1 - overlay.a;
	m.Albedo = coveredColor * (1 - reflectedCoverage);
	m.Metalness = 0;
	m.AmbientOcclusion = 1;
	float transmittedCoverage = transmission * (1 - reflectedCoverage);
	float3 transmitted = refraction * transmittedCoverage;

	Decals::Apply( m.WorldPosition, m );
	m.Roughness = max( 0.001, m.Roughness );

	// Schiffe: sunlight scattered through the thin water near the crests, strongest looking towards the sun. The colour comes
	// pre-lit from OceanSurface (sun colour, daylight), so it fades with clouds and dusk.
	if ( !underwater )
	{
		float thickness = saturate( crestHeight * 0.8 + 0.25 );
		thickness *= thickness;
		float3 towardsSun = normalize( OceanSunDirection );
		float backlit = pow( saturate( dot( view, -towardsSun ) * 0.5 + 0.5 ), 4 );
		float facing = saturate( 1 - dot( normal, SurfaceNormal ) ) * 6; // sloped faces let more light through
		m.Emission += OceanScatterColor * thickness * (0.35 + 1.6 * backlit) * (0.5 + facing) * (1 - fresnel) * (1 - foam) * (1 - overlay.a) * swell;
		// Wave peaks: where the swell squeezes together the water is thin and lit from inside (sub-surface colour on the peaks).
		float peakDet = jacobian.x * jacobian.z - jacobian.y * jacobian.y;
		float peakSqueeze = (1 - peakDet) / max( 0.99 * saturate( WaveSteepness ), 0.05 );
		float peak = smoothstep( OceanPeakRange.x, OceanPeakRange.y, peakSqueeze ) * lerp( 1, saturate( crestHeight * 0.7 + 0.5 ), OceanPeakHeight );
		m.Emission += OceanScatterColor * OceanPeakLight * peak * (0.5 + 1.5 * backlit) * (1 - foam) * (1 - overlay.a) * (1 - calm);
	}
	CombinerInput lightingInput = ShadingModelStandard::MaterialToCombinerInput( m );
	float3 capturedReflection = 0;
	float captureWeight = 0;
	float3 reflection = 0;
	// Schiffe: the filtered (Toksvig) roughness spreads the sun's highlight, but the engine's rough reflection lookups turn
	// blocky and woven at high roughness (low-resolution environment mips), so reflections get a capped roughness.
	float reflectionRoughness = min( saturate( m.Roughness ), 0.18 + 0.5 * foam );
	// Schiffe: the sea reflects only the sky (ADR-0026). The engine's planar and screen-space captures mirror the scene about
	// the mean plane, so on our swells the floats' mirror images sat above the beads and swelled and shrank with every wave.
	// capturedReflection and captureWeight stay zero, so OceanShade treats the whole reflection as environment.
	if ( !underwater && ReflectionEnabled )
		reflection = SampleWaterEnvironment( m, view, m.Normal, reflectionRoughness );
	return ForwardOut( OceanShade( m, lightingInput, reflection, capturedReflection, captureWeight, fresnel, transmitted, transmittedCoverage, underwater, 1 - calm ), normals );
#endif
}

