using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>
/// Turns the player's <see cref="GraphicsQuality"/> into engine settings (ADR-0015): the ocean's quality, the camera's
/// anti-aliasing, the sun's shadows, the sea fog's detail and the particle density. It only uses what a game may set per
/// component; the player's own engine video settings (resolution, upscaling, SSR quality) stay theirs.
/// Cheap and idempotent: call it whenever the setting or the scene changes.
/// </summary>
public static class GraphicsApplier
{
	/// <summary>Applies <paramref name="quality"/> to the scene's ocean, camera, sun and particles.</summary>
	public static void Apply( Scene scene, GraphicsQuality quality )
	{
		var p = GraphicsProfile.For( quality );
		Vfx.ParticleScale = p.ParticleScale;
		foreach ( var water in scene.GetAllComponents<WaterBody>() )
		{
			water.Reflections = WaterBody.ReflectionType.ScreenSpace; // the ocean shader reflects only the sky (ADR-0026): no planar view
			OceanSurface.ApplyQuality( water, quality );
		}

		if ( scene.Camera is { } camera )
		{
			camera.DisableAntiAliasing = !p.AntiAliasing;
		}

		foreach ( var sun in scene.GetAllComponents<DirectionalLight>() )
		{
			sun.Shadows = p.SunShadows;
		}

		foreach ( var fog in scene.GetAllComponents<SeaFog>() )
		{
			fog.Detail = p.FogDetail;
		}
	}
}
