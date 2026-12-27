using System.Text.RegularExpressions;
using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

/// <summary>
/// The colour-blind palettes (GDD §13): every pair of colours that tells two states apart must stay clearly different for a
/// viewer with that colour-vision deficiency, and the markers must stand out on the water. Uses the Machado, Oliveira and
/// Fernandes (2009) simulation matrices at full severity on linear RGB, and CIE76 ΔE in CIELAB as the distance.
/// </summary>
[TestClass]
public class ColourPaletteTests
{
	// Open water next to the grid, sampled from an in-engine screenshot (open_sea, midday, calm; see the settings feature note).
	private static readonly PaletteColour Water = new( 11, 56, 86 );

	private static readonly ColourBlindPalette[] CvdPalettes = { ColourBlindPalette.Protanopia, ColourBlindPalette.Deuteranopia, ColourBlindPalette.Tritanopia };

	// State pairs that must look different: (a, b, minimum ΔE under the simulated deficiency).
	private static readonly (PaletteRole A, PaletteRole B, double MinDeltaE)[] Pairs =
	{
		(PaletteRole.PlacementValid, PaletteRole.PlacementInvalid, 25),
		(PaletteRole.Hover, PaletteRole.HoverBlocked, 25),
		(PaletteRole.HudGood, PaletteRole.HudBad, 25),
		(PaletteRole.Hit, PaletteRole.Miss, 25),
		(PaletteRole.OwnAccent, PaletteRole.HudWarn, 20),
	};

	[TestMethod]
	public void EveryPaletteDefinesEveryRole()
	{
		foreach ( var palette in Enum.GetValues<ColourBlindPalette>() )
		{
			foreach ( var role in Enum.GetValues<PaletteRole>() )
			{
				var c = ColourPalettes.Get( palette, role );
				Assert.IsTrue( c.A is > 0f and <= 1f, $"{palette}.{role} opacity" );
			}
		}

		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => ColourPalettes.Get( ColourBlindPalette.Off, (PaletteRole)99 ) );
		foreach ( var palette in CvdPalettes )
		{
			Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => ColourPalettes.Get( palette, (PaletteRole)99 ) );
		}
	}

	[TestMethod]
	public void CvdPalettesKeepStatesApartForTheirDeficiency()
	{
		foreach ( var palette in CvdPalettes )
		{
			foreach ( var (a, b, min) in Pairs )
			{
				var d = DeltaE( Simulate( ColourPalettes.Get( palette, a ), palette ), Simulate( ColourPalettes.Get( palette, b ), palette ) );
				Assert.IsTrue( d >= min, $"{palette}: {a} vs {b} ΔE {d:0.0} < {min}" );
			}
		}
	}

	[TestMethod]
	public void CvdPalettesBeatTheDefaultWhereItFails()
	{
		// The default's green/red placement colours are the reason the palettes exist: for red-green deficiencies they collapse.
		foreach ( var palette in new[] { ColourBlindPalette.Protanopia, ColourBlindPalette.Deuteranopia } )
		{
			var off = DeltaE( Simulate( ColourPalettes.Get( ColourBlindPalette.Off, PaletteRole.PlacementValid ), palette ),
				Simulate( ColourPalettes.Get( ColourBlindPalette.Off, PaletteRole.PlacementInvalid ), palette ) );
			var own = DeltaE( Simulate( ColourPalettes.Get( palette, PaletteRole.PlacementValid ), palette ),
				Simulate( ColourPalettes.Get( palette, PaletteRole.PlacementInvalid ), palette ) );
			Assert.IsTrue( own > off * 1.5, $"{palette}: own ΔE {own:0.0} vs default {off:0.0}" );
		}
	}

	[TestMethod]
	public void MarkersStandOutOnTheWater()
	{
		foreach ( var palette in Enum.GetValues<ColourBlindPalette>() )
		{
			foreach ( var role in new[] { PaletteRole.Miss, PaletteRole.Hit, PaletteRole.PlacementValid, PaletteRole.PlacementInvalid, PaletteRole.Hover, PaletteRole.Pick } )
			{
				var ratio = Contrast( Over( ColourPalettes.Get( palette, role ), Water ), Lin( Water ) );
				Assert.IsTrue( ratio >= 3.0, $"{palette}.{role} contrast on water {ratio:0.00} < 3" );
			}
		}
	}

	[TestMethod]
	public void CssClassAndHexAreStable()
	{
		Assert.AreEqual( "palette-off", ColourPalettes.CssClass( ColourBlindPalette.Off ) );
		Assert.AreEqual( "palette-tritanopia", ColourPalettes.CssClass( ColourBlindPalette.Tritanopia ) );
		Assert.AreEqual( "#ff4d1a", ColourPalettes.Get( ColourBlindPalette.Off, PaletteRole.Hit ).Hex );
		var (r, g, b, a) = new PaletteColour( 255, 0, 51, 0.5f ).ToFloats();
		Assert.AreEqual( (1f, 0f, 0.2f, 0.5f), (r, g, b, a) );
	}

	[TestMethod]
	public void ThemeScssMatchesTheHudColours()
	{
		// theme.scss holds the HUD colours per palette as $<palette>-<role> variables; they must equal the Core palette.
		var scss = File.ReadAllText( Path.Combine( LocalizationParityTests.RepoRootPath(), "Code", "UI", "Styles", "theme.scss" ) );
		var roles = new[] { (PaletteRole.HudGood, "good"), (PaletteRole.HudBad, "bad"), (PaletteRole.HudWarn, "warn"), (PaletteRole.OwnAccent, "accent") };
		foreach ( var palette in Enum.GetValues<ColourBlindPalette>() )
		{
			foreach ( var (role, name) in roles )
			{
				var variable = palette == ColourBlindPalette.Off ? $"${name}" : $"${palette.ToString().ToLowerInvariant()}-{name}";
				var m = Regex.Match( scss, Regex.Escape( variable ) + @":\s*(#[0-9a-fA-F]{6})\s*;" );
				Assert.IsTrue( m.Success, $"{variable} missing in theme.scss" );
				Assert.AreEqual( ColourPalettes.Get( palette, role ).Hex, m.Groups[1].Value.ToLowerInvariant(), variable );
			}
		}
	}

	// --- colour science helpers -------------------------------------------------------------------------------------------

	private static double ToLinear( double c ) => c <= 0.04045 ? c / 12.92 : Math.Pow( (c + 0.055) / 1.055, 2.4 );

	private static (double R, double G, double B) Lin( PaletteColour c ) => (ToLinear( c.R / 255.0 ), ToLinear( c.G / 255.0 ), ToLinear( c.B / 255.0 ));

	// A translucent colour composited over the water (the overlays draw with their opacity).
	private static (double R, double G, double B) Over( PaletteColour c, PaletteColour under )
	{
		var (r, g, b) = Lin( c );
		var (ur, ug, ub) = Lin( under );
		return ((r * c.A) + (ur * (1 - c.A)), (g * c.A) + (ug * (1 - c.A)), (b * c.A) + (ub * (1 - c.A)));
	}

	private static (double R, double G, double B) Simulate( PaletteColour c, ColourBlindPalette deficiency )
	{
		var m = deficiency switch
		{
			ColourBlindPalette.Protanopia => new[,] { { 0.152286, 1.052583, -0.204868 }, { 0.114503, 0.786281, 0.099216 }, { -0.003882, -0.048116, 1.051998 } },
			ColourBlindPalette.Deuteranopia => new[,] { { 0.367322, 0.860646, -0.227968 }, { 0.280085, 0.672501, 0.047413 }, { -0.011820, 0.042940, 0.968881 } },
			ColourBlindPalette.Tritanopia => new[,] { { 1.255528, -0.076749, -0.178779 }, { -0.078411, 0.930809, 0.147602 }, { 0.004733, 0.691367, 0.303900 } },
			_ => new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } },
		};
		var (r, g, b) = Over( c, Water );
		static double Clamp( double v ) => Math.Clamp( v, 0, 1 );
		return (Clamp( (m[0, 0] * r) + (m[0, 1] * g) + (m[0, 2] * b) ),
			Clamp( (m[1, 0] * r) + (m[1, 1] * g) + (m[1, 2] * b) ),
			Clamp( (m[2, 0] * r) + (m[2, 1] * g) + (m[2, 2] * b) ));
	}

	private static double Luminance( (double R, double G, double B) c ) => (0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B);

	private static double Contrast( (double R, double G, double B) a, (double R, double G, double B) b )
	{
		var la = Luminance( a ) + 0.05;
		var lb = Luminance( b ) + 0.05;
		return Math.Max( la, lb ) / Math.Min( la, lb );
	}

	private static (double L, double A, double B) Lab( (double R, double G, double B) c )
	{
		var x = ((0.4124 * c.R) + (0.3576 * c.G) + (0.1805 * c.B)) / 0.95047;
		var y = (0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B);
		var z = ((0.0193 * c.R) + (0.1192 * c.G) + (0.9505 * c.B)) / 1.08883;
		static double F( double t ) => t > 0.008856 ? Math.Cbrt( t ) : (7.787 * t) + (16.0 / 116);
		return ((116 * F( y )) - 16, 500 * (F( x ) - F( y )), 200 * (F( y ) - F( z )));
	}

	private static double DeltaE( (double R, double G, double B) a, (double R, double G, double B) b )
	{
		var la = Lab( a );
		var lb = Lab( b );
		return Math.Sqrt( Math.Pow( la.L - lb.L, 2 ) + Math.Pow( la.A - lb.A, 2 ) + Math.Pow( la.B - lb.B, 2 ) );
	}
}
