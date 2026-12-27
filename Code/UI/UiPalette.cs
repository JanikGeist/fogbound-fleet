using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.UI;

/// <summary>
/// The colour-blind palette for the HUD (GDD §13): panel roots add <see cref="Css"/> to their classes and their stylesheets
/// swap the informative colours (good/bad/warn/accent, <c>theme.scss</c>). Put <see cref="Css"/> in a panel's BuildHash.
/// </summary>
public static class UiPalette
{
	/// <summary>Class of the current palette, e.g. <c>palette-deuteranopia</c>.</summary>
	public static string Css => ColourPalettes.CssClass( SettingsStore.Current.ColourBlindPalette );
}
