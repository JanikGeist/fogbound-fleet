using Sandbox.Rendering;

namespace Schiffe.Presentation;

/// <summary>
/// The weather over the whole view (docs/tech/features/weather-screen.md): two full-screen passes on the camera. The world pass
/// (<c>shaders/postprocess/weather_world.shader</c>, after the translucent pass, so the grade still applies) draws drifting cloud
/// shadows with sun breaks, low cloud between camera and sea, slanted rain streaks in sweeping sheets and splashes on the sea.
/// The lens pass (<c>weather_lens.shader</c>, after the post-process stack, under the UI) draws water drops on the screen. Its
/// values are set every frame by <see cref="WeatherFx"/>, which adds it to the camera; it only draws. Presentation only.
/// </summary>
public sealed class WeatherScreen : BasePostProcess<WeatherScreen>
{
	private static Material _world;
	private static Material _lens;

	/// <summary>The values of the world pass, by the shader's field names.</summary>
	public RenderAttributes World { get; } = new();

	/// <summary>The values of the lens pass, by the shader's field names.</summary>
	public RenderAttributes Lens { get; } = new();

	/// <summary>True when the world pass has something to draw this frame.</summary>
	public bool DrawWorld { get; set; }

	/// <summary>True when the lens pass has something to draw this frame.</summary>
	public bool DrawLens { get; set; }

	public override void Render()
	{
		if ( DrawWorld )
		{
			_world ??= Material.FromShader( "shaders/postprocess/weather_world.shader" );
			var blit = BlitMode.WithBackbuffer( _world, Stage.AfterTransparent, 50, false );
			blit.Attributes = World;
			Blit( blit, "Schiffe weather" );
		}

		if ( DrawLens )
		{
			_lens ??= Material.FromShader( "shaders/postprocess/weather_lens.shader" );
			var blit = BlitMode.WithBackbuffer( _lens, Stage.AfterPostProcess, 50, false );
			blit.Attributes = Lens;
			Blit( blit, "Schiffe lens drops" );
		}
	}
}
