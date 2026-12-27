#nullable enable

using System;

namespace Schiffe.Core.Settings;

/// <summary>Graphics quality preset (GDD §13, ADR-0015). Medium is the default and the minimum-spec target.</summary>
public enum GraphicsQuality
{
	/// <summary>Cheapest look: no anti-aliasing, no shadows, coarse fog, half the particles.</summary>
	Low = 0,

	/// <summary>Default: finer fog, three quarters of the particles.</summary>
	Medium = 1,

	/// <summary>Anti-aliasing, shadows, the finest fog, all particles.</summary>
	High = 2,
}

/// <summary>
/// What a <see cref="GraphicsQuality"/> preset switches. Plain data so the mapping is unit tested; the engine side
/// (<c>GraphicsApplier</c>) turns it into component settings.
/// </summary>
/// <param name="AntiAliasing">Camera anti-aliasing.</param>
/// <param name="SunShadows">The sun casts shadows.</param>
/// <param name="FogDetail">Detail of the sea fog (1 to 3): how finely its shader steps through the banks; the thickness stays the same.</param>
/// <param name="ParticleScale">Multiplier on particle bursts and rates (0 to 1).</param>
/// <param name="OceanBands">Wind-sea wave bands the ocean shader adds per pixel (ADR-0023); fewer is cheaper and smoother.</param>
/// <param name="HullFoamRate">Hull-foam history samples per second (water against the hull at stations along both sides, ADR-0025).</param>
public sealed record GraphicsProfile( bool AntiAliasing, bool SunShadows, int FogDetail, float ParticleScale,
	int OceanBands, float HullFoamRate )
{
	/// <summary>The profile of a preset. An unknown value counts as <see cref="GraphicsQuality.Medium"/>.</summary>
	public static GraphicsProfile For( GraphicsQuality quality ) => quality switch
	{
		GraphicsQuality.Low => new GraphicsProfile( false, false, 1, 0.5f, 8, 15f ),
		GraphicsQuality.High => new GraphicsProfile( true, true, 3, 1f, 16, 25f ),
		_ => new GraphicsProfile( true, true, 2, 0.75f, 14, 20f ),
	};
}
