using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// The colour-blind palette (GDD §13, <see cref="ColourPalettes"/>) as engine colours. Everything in the 3D view that carries
/// information by colour (grid markers, placement and aim highlights) reads its colour here, so one setting changes all of it.
/// </summary>
public static class PaletteColors
{
	/// <summary>The palette chosen in the settings.</summary>
	public static ColourBlindPalette Current => SettingsStore.Current.ColourBlindPalette;

	/// <summary>The colour of <paramref name="role"/> in the current palette.</summary>
	public static Color Of( PaletteRole role ) => Of( Current, role );

	/// <summary>The colour of <paramref name="role"/> in <paramref name="palette"/>.</summary>
	public static Color Of( ColourBlindPalette palette, PaletteRole role )
	{
		var (r, g, b, a) = ColourPalettes.Get( palette, role ).ToFloats();
		return new Color( r, g, b, a );
	}

	/// <summary>Opaque, slightly darker tint for the lifted placement ghost (a ship model, so no translucency).</summary>
	public static Color Ghost( bool valid )
	{
		var c = Of( valid ? PaletteRole.PlacementValid : PaletteRole.PlacementInvalid );
		return new Color( c.r * 0.85f, c.g * 0.85f, c.b * 0.85f, 1f );
	}
}
