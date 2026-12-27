#nullable enable

using System;
using System.Globalization;

namespace Schiffe.Core.Settings;

/// <summary>A colour that carries information somewhere in the game (GDD §13). Each one changes with the colour-blind palette.</summary>
public enum PaletteRole
{
	/// <summary>Miss marker (ring) on the grid.</summary>
	Miss,

	/// <summary>Hit marker (cross) on the grid; also the cross of a sunk cell.</summary>
	Hit,

	/// <summary>Fill of a cell of a sunk ship (drawn with <see cref="PaletteColour.A"/> as opacity).</summary>
	SunkFill,

	/// <summary>Placement preview: the held ship fits here.</summary>
	PlacementValid,

	/// <summary>Placement preview: the held ship can't go here.</summary>
	PlacementInvalid,

	/// <summary>Aim highlight on a cell that can be fired at.</summary>
	Hover,

	/// <summary>Aim highlight on a cell that can't be fired at (already shot, land).</summary>
	HoverBlocked,

	/// <summary>A cell picked for the next salvo.</summary>
	Pick,

	/// <summary>HUD: good news (ship afloat, valid placement, victory).</summary>
	HudGood,

	/// <summary>HUD: bad news (ship lost, hit in the shot log, defeat, can't fire).</summary>
	HudBad,

	/// <summary>HUD: enemy turn and urgent timers.</summary>
	HudWarn,

	/// <summary>HUD accent of the player's own side (your turn, coordinates).</summary>
	OwnAccent,
}

/// <summary>An sRGB colour with 8-bit channels and an opacity.</summary>
/// <param name="R">Red, 0–255.</param>
/// <param name="G">Green, 0–255.</param>
/// <param name="B">Blue, 0–255.</param>
/// <param name="A">Opacity, 0–1.</param>
public readonly record struct PaletteColour( byte R, byte G, byte B, float A = 1f )
{
	/// <summary>CSS hex form without opacity, e.g. <c>#ffb000</c> (also what <c>theme.scss</c> uses).</summary>
	public string Hex => string.Create( CultureInfo.InvariantCulture, $"#{R:x2}{G:x2}{B:x2}" );

	/// <summary>Channels as 0–1 floats, for the engine's colour type.</summary>
	public (float R, float G, float B, float A) ToFloats() => (R / 255f, G / 255f, B / 255f, A);
}

/// <summary>
/// The colour-blind palettes (GDD §13). Markers already differ by shape (ring, cross, filled cross); the palette changes the
/// colours that reinforce them, the placement and aim highlights and the HUD's good/bad/warn colours. The CVD palettes keep
/// every pair that must be told apart on an axis the deficiency preserves and far apart in lightness:
/// <list type="bullet">
/// <item><b>Protanopia / Deuteranopia</b> (red-green): blue against orange/amber, from the Okabe-Ito and IBM colour-blind-safe sets.
/// Protanopia uses lighter, yellower oranges because reds look dark to protanopes.</item>
/// <item><b>Tritanopia</b> (blue-yellow): red against white/cyan; yellow is avoided because it reads as pink-white.</item>
/// </list>
/// <c>ColourPaletteTests</c> checks the pairs with a colour-vision simulation (Machado et al. 2009) and the contrast on the water.
/// </summary>
public static class ColourPalettes
{
	/// <summary>The colour of <paramref name="role"/> in <paramref name="palette"/>.</summary>
	public static PaletteColour Get( ColourBlindPalette palette, PaletteRole role ) => palette switch
	{
		ColourBlindPalette.Protanopia => Protanopia( role ),
		ColourBlindPalette.Deuteranopia => Deuteranopia( role ),
		ColourBlindPalette.Tritanopia => Tritanopia( role ),
		_ => Default( role ),
	};

	/// <summary>CSS class the UI root carries for <paramref name="palette"/>, e.g. <c>palette-deuteranopia</c> (see <c>theme.scss</c>).</summary>
	public static string CssClass( ColourBlindPalette palette ) => "palette-" + palette.ToString().ToLowerInvariant();

	// The look before palettes existed (PoC v0.3 markers, art direction §8 HUD colours).
	private static PaletteColour Default( PaletteRole role ) => role switch
	{
		PaletteRole.Miss => new( 255, 255, 255, 0.95f ),
		PaletteRole.Hit => new( 255, 77, 26 ),
		PaletteRole.SunkFill => new( 115, 13, 10, 0.55f ),
		PaletteRole.PlacementValid => new( 140, 242, 179, 0.9f ),
		PaletteRole.PlacementInvalid => new( 255, 102, 89, 0.95f ),
		PaletteRole.Hover => new( 166, 242, 255, 0.9f ),
		PaletteRole.HoverBlocked => new( 230, 115, 102, 0.6f ),
		PaletteRole.Pick => new( 255, 217, 77, 0.95f ),
		PaletteRole.HudGood => new( 127, 214, 160 ),
		PaletteRole.HudBad => new( 255, 122, 107 ),
		PaletteRole.HudWarn => new( 255, 209, 102 ),
		PaletteRole.OwnAccent => new( 111, 227, 255 ),
		_ => throw new ArgumentOutOfRangeException( nameof( role ) ),
	};

	private static PaletteColour Protanopia( PaletteRole role ) => role switch
	{
		PaletteRole.Miss => new( 255, 255, 255, 0.95f ),
		PaletteRole.Hit => new( 255, 190, 30 ),
		PaletteRole.SunkFill => new( 10, 8, 30, 0.6f ),
		PaletteRole.PlacementValid => new( 86, 180, 233, 0.9f ),
		PaletteRole.PlacementInvalid => new( 255, 176, 0, 0.95f ),
		PaletteRole.Hover => new( 166, 242, 255, 0.9f ),
		PaletteRole.HoverBlocked => new( 255, 176, 0, 0.6f ),
		PaletteRole.Pick => new( 255, 255, 255, 0.95f ),
		PaletteRole.HudGood => new( 86, 180, 233 ),
		PaletteRole.HudBad => new( 255, 176, 0 ),
		PaletteRole.HudWarn => new( 240, 228, 66 ),
		PaletteRole.OwnAccent => new( 111, 227, 255 ),
		_ => throw new ArgumentOutOfRangeException( nameof( role ) ),
	};

	private static PaletteColour Deuteranopia( PaletteRole role ) => role switch
	{
		PaletteRole.Miss => new( 255, 255, 255, 0.95f ),
		PaletteRole.Hit => new( 255, 140, 26 ),
		PaletteRole.SunkFill => new( 10, 8, 30, 0.6f ),
		PaletteRole.PlacementValid => new( 86, 180, 233, 0.9f ),
		PaletteRole.PlacementInvalid => new( 230, 159, 0, 0.95f ),
		PaletteRole.Hover => new( 166, 242, 255, 0.9f ),
		PaletteRole.HoverBlocked => new( 230, 159, 0, 0.6f ),
		PaletteRole.Pick => new( 255, 255, 255, 0.95f ),
		PaletteRole.HudGood => new( 86, 180, 233 ),
		PaletteRole.HudBad => new( 255, 140, 26 ),
		PaletteRole.HudWarn => new( 240, 228, 66 ),
		PaletteRole.OwnAccent => new( 111, 227, 255 ),
		_ => throw new ArgumentOutOfRangeException( nameof( role ) ),
	};

	private static PaletteColour Tritanopia( PaletteRole role ) => role switch
	{
		PaletteRole.Miss => new( 255, 255, 255, 0.95f ),
		PaletteRole.Hit => new( 255, 64, 64 ),
		PaletteRole.SunkFill => new( 60, 0, 10, 0.6f ),
		PaletteRole.PlacementValid => new( 210, 255, 255, 0.9f ),
		PaletteRole.PlacementInvalid => new( 255, 64, 64, 0.95f ),
		PaletteRole.Hover => new( 210, 255, 255, 0.9f ),
		PaletteRole.HoverBlocked => new( 255, 64, 64, 0.6f ),
		PaletteRole.Pick => new( 255, 140, 220, 0.95f ),
		PaletteRole.HudGood => new( 0, 200, 200 ),
		PaletteRole.HudBad => new( 255, 90, 90 ),
		PaletteRole.HudWarn => new( 255, 150, 210 ),
		PaletteRole.OwnAccent => new( 111, 227, 255 ),
		_ => throw new ArgumentOutOfRangeException( nameof( role ) ),
	};
}
