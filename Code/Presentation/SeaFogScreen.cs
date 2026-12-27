using Sandbox.Rendering;

namespace Schiffe.Presentation;

/// <summary>
/// Draws the sea fog (<c>shaders/postprocess/sea_fog_volume.shader</c>, ADR-0033) as a full-screen pass on the camera: after the
/// translucent pass, where the scene's depth can be read, and before the weather, so rain falls in front of the fog.
/// <see cref="SeaFog"/> adds it to the camera and feeds it every frame. Presentation only.
/// </summary>
public sealed class SeaFogScreen : BasePostProcess<SeaFogScreen>
{
	private const string ShaderPath = "shaders/postprocess/sea_fog_volume.shader";
	private static Material _material;

	/// <summary>The values of the pass, by the shader's field names.</summary>
	public RenderAttributes Values { get; } = new();

	/// <summary>True once <see cref="SeaFog"/> has filled <see cref="Values"/>.</summary>
	public bool Draw { get; set; }

	public override void Render()
	{
		if ( !Draw )
		{
			return;
		}

		_material ??= Material.FromShader( ShaderPath );
		if ( _material?.Shader is not { IsValid: true } )
		{
			return; // no compiled shader: clear water, and no warning every frame
		}

		var blit = BlitMode.WithBackbuffer( _material, Stage.AfterTransparent, 40, false );
		blit.Attributes = Values;
		Blit( blit, "Schiffe sea fog" );
	}
}
