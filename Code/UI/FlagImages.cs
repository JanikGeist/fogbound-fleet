using Sandbox.UI;
using Schiffe.Core.Flags;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>A flat picture of a flag, 3:2; it takes no room for a player without one. A new design appears within a few frames, because only one flag is drawn per frame.</summary>
public sealed class FlagImage : Panel
{
	/// <summary>The flag, or null for none. Can change every frame.</summary>
	public FlagDesign Design { get; set; }

	private FlagDesign _shown;

	/// <inheritdoc />
	public override void Tick()
	{
		base.Tick();
		Style.Display = Design is { IsNone: true } ? DisplayMode.None : DisplayMode.Flex;
		if ( Design is { IsNone: false } && Design != _shown && FlagArt.TryTexture( Design, out var texture ) )
		{
			_shown = Design;
			Style.SetBackgroundImage( texture );
		}
	}
}

/// <summary>A picture of one emblem.</summary>
public sealed class EmblemImage : Panel
{
	private static readonly Color Cream = Color.Parse( FlagDesign.Colour( "cream" ).Hex ) ?? Color.White;

	/// <summary>Short id of the emblem, or null.</summary>
	public string Emblem { get; set; }

	private string _shown;

	/// <inheritdoc />
	public override void Tick()
	{
		base.Tick();
		if ( Emblem is not null && Emblem != _shown && FlagArt.TryEmblem( Emblem, Cream, out var texture ) )
		{
			_shown = Emblem;
			Style.SetBackgroundImage( texture );
		}
	}
}
