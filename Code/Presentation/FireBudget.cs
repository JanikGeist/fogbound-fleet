#nullable enable

using System;
using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>How much of a persistent fire a hit cell gets.</summary>
public enum FireDetail
{
	/// <summary>Flames and smoke (two emitters).</summary>
	Full,

	/// <summary>Smoke only (one emitter): the fallback once the zone's emitter budget is nearly used up.</summary>
	SmokeOnly,

	/// <summary>No particles: the budget is spent. The grid's red cross still shows the hit.</summary>
	None,
}

/// <summary>
/// The persistent-emitter budget of a zone (art direction §6: at most 20 active emitters per zone; hits beyond the cap fall back
/// to smoke only). Engine-free so the policy is unit tested. A zone's fires are added in the order the hits happen, so the first
/// ones burn fully and later ones degrade.
/// </summary>
public static class FireBudget
{
	/// <summary>Persistent emitters allowed per zone at most (High quality; art direction §6).</summary>
	public const int EmittersPerZone = 20;

	/// <summary>Emitters a fire of this detail uses.</summary>
	public static int Cost( FireDetail detail ) => detail switch
	{
		FireDetail.Full => 2,
		FireDetail.SmokeOnly => 1,
		_ => 0,
	};

	/// <summary>The zone's emitter cap for a graphics quality: Low 10, Medium 16, High 20 (never above <see cref="EmittersPerZone"/>).</summary>
	public static int CapFor( GraphicsQuality quality ) => quality switch
	{
		GraphicsQuality.Low => 10,
		GraphicsQuality.High => EmittersPerZone,
		_ => 16,
	};

	/// <summary>Emitters that may go to flames: the first 70 % of the cap (rounded down to whole fires), the rest is smoke only.</summary>
	public static int FlameLimit( int cap ) => Math.Max( 0, cap * 7 / 10 / Cost( FireDetail.Full ) * Cost( FireDetail.Full ) );

	/// <summary>The detail of the next fire at the High cap (see <see cref="Next(int, int)"/>).</summary>
	public static FireDetail Next( int used ) => Next( used, EmittersPerZone );

	/// <summary>
	/// The detail the next fire gets when <paramref name="used"/> emitters already burn in a zone with <paramref name="cap"/> emitters:
	/// flames and smoke while the flame share of the cap lasts, then smoke only (one emitter) up to the cap, then none. A zone's fires are
	/// added in the order the hits happen, so the first ones burn fully and later ones degrade; a sunk ship's fires give theirs back.
	/// </summary>
	public static FireDetail Next( int used, int cap )
	{
		used = Math.Max( 0, used );
		cap = Math.Clamp( cap, 0, EmittersPerZone );
		if ( used + Cost( FireDetail.Full ) <= FlameLimit( cap ) )
		{
			return FireDetail.Full;
		}

		return used + Cost( FireDetail.SmokeOnly ) <= cap ? FireDetail.SmokeOnly : FireDetail.None;
	}
}

/// <summary>
/// Engine-free numbers of the shot effects (M6 VFX pass), unit tested: how a muzzle flash grows with the gun, how smoke is toned
/// against the weather so it still reads, and what Reduce motion takes out of the lights.
/// </summary>
public static class VfxMath
{
	/// <summary>Size factor of a muzzle flash and its smoke by gun voice.</summary>
	public static float MuzzleSize( GunSize gun ) => gun switch
	{
		GunSize.Small => 0.8f,
		GunSize.Large => 1.4f,
		GunSize.AntiAir => 0.65f,
		_ => 1f,
	};

	/// <summary>Strength of the flashing lights (muzzle, explosions, fire flicker): 1, or a gentle share with Reduce motion.</summary>
	public static float LightStrength( bool reduceMotion ) => reduceMotion ? 0.45f : 1f;

	/// <summary>How deep a fire's light flickers (0 to 1): none with Reduce motion, so it glows steadily.</summary>
	public static float FlickerDepth( bool reduceMotion ) => reduceMotion ? 0f : 1f;

	/// <summary>
	/// Brightness added to a smoke colour so it still reads against dark water: up to 0.17 under a gloomy sky (rain, storm).
	/// </summary>
	public static float SmokeLift( float gloom ) => 0.17f * Math.Clamp( gloom, 0f, 1f );

	/// <summary>
	/// Factor on a smoke colour in mist: dawn mist and haze make the sea pale, so dark smoke has to stay dark (down to 0.7) to stand out.
	/// </summary>
	public static float SmokeMistFactor( float mist ) => 1f - (0.3f * Math.Clamp( mist, 0f, 1f ));

	/// <summary>The tone of one smoke colour channel under the weather.</summary>
	public static float SmokeTone( float channel, float gloom, float mist ) => Math.Clamp( (channel + SmokeLift( gloom )) * SmokeMistFactor( mist ), 0f, 1f );
}
