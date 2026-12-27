using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>
/// The ocean's material (ADR-0023): the project's water shader (<c>shaders/water.shader_ocean.shader</c>, the engine's water shader plus
/// a wind sea, filtered glints, whitecaps and crest light) with the stock blue water's look as its base. <see cref="BattlefieldView"/>
/// creates it; <see cref="ConditionsDirector"/> drives it from the weather and the sun through <see cref="Apply"/>.
/// If the shader can't be loaded the ocean keeps the engine's stock material, so the game still runs (with the old flat look).
/// </summary>
public static class OceanSurface
{
	/// <summary>The shader. WaterBody only draws materials whose shader path starts with "shaders/water.shader".</summary>
	public const string ShaderPath = "shaders/water.shader_ocean.shader";

	/// <summary>Base roughness of clear water: a touch above a mirror so the sun is a disc, not a pinpoint.</summary>
	public const float BaseRoughness = 0.05f;

	/// <summary>
	/// Strength of the wind sea relative to Cox and Munk's open-ocean slope. Above one: from the tactical camera the wind sea is the
	/// texture that keeps the water from reading as a smooth, low-resolution mass.
	/// </summary>
	public const float ChopScale = 1.25f;

	/// <summary>Strength of the sub-surface glow on the wave peaks in clear weather (Sea of Thieves-style peak colour).</summary>
	public const float PeakLight = 2f;

	/// <summary>Smallest angle (degrees) between the view axis (world +X in both layouts) and the light that shapes the swells: from straight ahead, both flanks of a wave look alike.</summary>
	public const float FormLightAngle = 50f;

	/// <summary>The surface current's angle off the wind, degrees: currents follow the wind loosely, so foam and ripples drift across the swell.</summary>
	public const float CurrentVeer = 25f;

	/// <summary>
	/// How far the tactical grid ignores the swell on screen (ADR-0034): 0 = it rides the waves, 1 = it lies as still as on a flat sea.
	/// Slightly below one, a hint of sway keeps it afloat. The waves themselves do not change.
	/// </summary>
	public const float GridSteadiness = 0.85f;

	private static readonly Vector3 DeepColour = new( 0.008f, 0.102f, 0.263f );
	private static readonly Vector3 StormColour = new( 0.03f, 0.085f, 0.1f );
	private static readonly Vector3 ScatterTint = new( 0.07f, 0.5f, 0.42f );

	/// <summary>What the weather and the light give the ocean.</summary>
	public struct Conditions
	{
		/// <summary>Wind speed (m/s).</summary>
		public float WindSpeed;

		/// <summary>Wind heading (degrees, as <c>WaveDirection</c>).</summary>
		public float WindDirection;

		/// <summary>The weather's foam amount (1 = typical).</summary>
		public float FoamAmount;

		/// <summary>How much less the crests break than the wind says (0..1).</summary>
		public float CrestFoamCut;

		/// <summary>How grey the weather is (0..1): storm water turns slate.</summary>
		public float Grey;

		/// <summary>Direction towards the sun (world).</summary>
		public Vector3 TowardsSun;

		/// <summary>The sun's light as it reaches the sea (colour × intensity after clouds).</summary>
		public Color SunLight;

		/// <summary>Height of the cross seas relative to the swell (0 = none).</summary>
		public float CrossSea;

		/// <summary>The sky's light (ambient), which also shines through the crests under a cloud deck.</summary>
		public Color SkyLight;

		/// <summary>The weather's wave height (inches), which may exceed what <see cref="WaterBody.WaveHeight"/> accepts.</summary>
		public float WaveHeight;
	}

	/// <summary>Creates the ocean material, or null when the shader is missing (the caller keeps the stock water).</summary>
	public static Material Create()
	{
		var m = Material.Create( "schiffe_ocean", ShaderPath );
		if ( m?.Shader is null || !m.Shader.IsValid )
		{
			Log.Warning( $"Ocean shader '{ShaderPath}' not found: the sea falls back to the engine's stock water" );
			return null;
		}

		// The stock look (materials/water/blue.water.vmat, engine 26.12.18): nearly clear water over a deep blue fog.
		m.Set( "SurfaceColor", new Vector3( 0.008f, 0.263f, 0.047f ) );
		m.Set( "Opacity", 0.018f );
		m.Set( "UndersideColor", new Vector3( 0.012f, 0.173f, 0.263f ) );
		m.Set( "UndersideOpacity", 0f );
		m.Set( "WaterFogColor", DeepColour );
		// The water is nearly clear and takes its colour from the scene behind it (refraction), so anything under the surface or
		// beside it showed through as a ghost: floats and buoys got a blurred, wave-shifted copy that read as a misplaced
		// reflection (ADR-0026). The deep fog closes within a few inches and the lookup is not offset by the waves; the open sea
		// is fully fogged either way, so its colour does not change.
		m.Set( "WaterFogDepthRange", new Vector2( 0f, 4f ) );
		m.Set( "WaterFogDepthCurve", 0.623f );
		m.Set( "RefractionStrength", 0f );
		m.Set( "g_fRoughness", BaseRoughness );
		m.Set( "DetailScale", 512f );
		m.Set( "DetailSpeed", 1f );
		m.Set( "DetailStrength", 0.35f ); // the wind-sea bands carry most of the small-scale slope now
		if ( Texture.Load( "textures/water/water_normal.jpg" ) is { } normal )
		{
			m.Set( "g_tDetailNormal", normal );
		}

		m.Set( "OceanGridSteady", GridSteadiness );
		m.Set( "OceanFoamColor", new Vector3( 0.86f, 0.89f, 0.9f ) );
		m.Set( "OceanBands", (float)GraphicsProfile.For( Schiffe.Game.SettingsStore.Current.GraphicsQuality ).OceanBands );
		return m;
	}

	/// <summary>True when <paramref name="water"/> draws with the project's ocean shader.</summary>
	public static bool Uses( WaterBody water ) =>
		water?.Material?.Shader is { } shader && shader.ResourcePath == ShaderPath;

	/// <summary>Drives the wind sea, whitecaps and crest light from the conditions.</summary>
	public static void Apply( WaterBody water, in Conditions c )
	{
		if ( !Uses( water ) )
		{
			return;
		}

		var m = water.Material;
		OceanWaves.CrossAmount = c.CrossSea;
		OceanWaves.CrossAngleA = c.WindDirection + 105f;
		OceanWaves.CrossAngleB = c.WindDirection - 70f;
		OceanWaves.WindAngle = c.WindDirection;
		OceanWaves.HeightScale = OceanMath.HeightScale( c.WaveHeight, water.WaveHeight );
		m.Set( "OceanHeightScale", OceanWaves.HeightScale );
		m.Set( "OceanCross", OceanWaves.CrossAmount );
		m.Set( "OceanCrossAngleA", OceanWaves.CrossAngleA );
		m.Set( "OceanCrossAngleB", OceanWaves.CrossAngleB );
		m.Set( "OceanChop", OceanMath.MeanSquareSlope( c.WindSpeed ) * ChopScale );
		m.Set( "OceanWindAngle", c.WindDirection );
		m.Set( "OceanCurrent", Current( c.WindDirection, c.WindSpeed ) );
		m.Set( "OceanGust", OceanMath.Gustiness( c.WindSpeed ) );
		var whitecaps = OceanMath.Whitecaps( c.WindSpeed, c.FoamAmount );
		m.Set( "OceanWhitecaps", whitecaps );
		// How readily crests break (higher = more): a fresh breeze needs a generous allowance to break at all on a confused sea; in
		// a gale the whitecap amount already lowers the bar, so the allowance shrinks or the sea turns white all over.
		m.Set( "OceanBreak", 0.79f - (0.32f * Math.Clamp( (whitecaps - 0.7f) / 1.8f, 0f, 1f )) - (0.2f * Math.Clamp( c.CrestFoamCut, 0f, 1f )) );
		m.Set( "OceanSunDirection", c.TowardsSun.Normal );
		var sun = new Vector3( c.SunLight.r, c.SunLight.g, c.SunLight.b );
		var sky = new Vector3( c.SkyLight.r, c.SkyLight.g, c.SkyLight.b );
		m.Set( "OceanScatterColor", ScatterTint * ((sun * 0.25f) + (sky * 0.9f)) );
		var g = Math.Clamp( c.Grey, 0f, 1f ) * 0.7f;
		m.Set( "WaterFogColor", DeepColour + ((StormColour - DeepColour) * g) );
		ApplyVolume( water, c, 1f );
	}

	/// <summary>
	/// The part of the look that gives the waves volume (ADR-0030): the form light on the swells, the crest contrast, the peak glow and
	/// the foam trails. <paramref name="amount"/> 1 = the game's look, 0 = the flat look before it (the ocean preview compares them).
	/// </summary>
	public static void ApplyVolume( WaterBody water, in Conditions c, float amount )
	{
		if ( !Uses( water ) )
		{
			return;
		}

		var m = water.Material;
		var grey = Math.Clamp( c.Grey, 0f, 1f );
		var clear = amount * (1f - grey); // clear weather has few whitecaps, so it needs the colour range most
		m.Set( "OceanFormLight", 5f * amount * (1f - (0.4f * grey)) );
		m.Set( "OceanFormDirection", FormLight( c.TowardsSun ) );
		m.Set( "OceanFormLit", Vector3.Lerp( new Vector3( 3.2f, 2.3f, 1.5f ), new Vector3( 1.7f, 1.7f, 1.7f ), grey ) );
		m.Set( "OceanFormShade", Vector3.Lerp( new Vector3( 0.3f, 0.3f, 0.45f ), new Vector3( 0.45f, 0.45f, 0.5f ), grey ) );
		m.Set( "OceanCrestContrast", 0.4f + (0.3f * clear) );
		m.Set( "OceanFoamTrail", 1.2f + (0.4f * clear) );
		m.Set( "OceanPeakRange", new Vector2( 0.2f + (0.12f * clear), 0.7f + (0.08f * clear) ) );
		// Under a grey sky the peaks glow less; on a gentle swell too, or its round tops glow like blobs.
		var gentle = Math.Clamp( (water.WaveSteepness - 0.15f) / 0.55f, 0.25f, 1f );
		m.Set( "OceanPeakLight", (PeakLight + (0.5f * clear)) * gentle * (1f - (0.55f * grey)) );
	}

	/// <summary>Where the form light comes from: the sun's side of the view axis, at least <see cref="FormLightAngle"/> off it (horizontal unit vector).</summary>
	private static Vector3 FormLight( Vector3 towardsSun )
	{
		var a = MathF.Atan2( towardsSun.y, towardsSun.x ) * (180f / MathF.PI);
		var side = a < -0.01f ? -1f : 1f;
		a = side * Math.Clamp( MathF.Abs( a ), FormLightAngle, 180f - FormLightAngle ) * (MathF.PI / 180f);
		return new Vector3( MathF.Cos( a ), MathF.Sin( a ), 0f );
	}

	/// <summary>The surface current (inches per second, in the water's plane) that carries foam and the wind sea.</summary>
	public static Vector2 Current( float windDirection, float windSpeed )
	{
		var a = (windDirection + CurrentVeer) * (MathF.PI / 180f);
		var speed = 30f + (4f * Math.Max( windSpeed, 0f ));
		return new Vector2( MathF.Cos( a ), MathF.Sin( a ) ) * speed;
	}

	/// <summary>Applies a graphics preset (wave band count).</summary>
	public static void ApplyQuality( WaterBody water, GraphicsQuality quality )
	{
		if ( Uses( water ) )
		{
			water.Material.Set( "OceanBands", (float)GraphicsProfile.For( quality ).OceanBands );
		}
	}
}
