using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

[TestClass]
public class GameSettingsTests
{
	[TestMethod]
	public void DefaultsMatchTheDesign()
	{
		var s = new GameSettings();

		Assert.AreEqual( GameSettings.CurrentSettingsVersion, s.SettingsVersion );
		Assert.AreEqual( 1f, s.MasterVolume );
		Assert.AreEqual( 0.8f, s.MusicVolume, 1e-6f );
		Assert.AreEqual( 0.8f, s.VoiceVolume, 1e-6f );
		Assert.AreEqual( 0.8f, s.EffectsVolume, 1e-6f );
		Assert.AreEqual( 0.8f, s.UiVolume, 1e-6f );
		Assert.IsFalse( s.MonoAudio );
		Assert.AreEqual( DynamicRange.Full, s.DynamicRange );
		Assert.AreEqual( CinematicsLevel.Full, s.Cinematics );
		Assert.IsTrue( s.LaunchCamera );
		Assert.AreEqual( BattlefieldLayout.SideBySide, s.BattlefieldLayout );
		Assert.IsFalse( s.HighContrastGrid );
		Assert.AreEqual( FogDensity.Full, s.FogDensity );
		Assert.AreEqual( GraphicsQuality.Medium, s.GraphicsQuality );
		Assert.IsFalse( s.ReduceMotion );
		Assert.AreEqual( ColourBlindPalette.Off, s.ColourBlindPalette );
		Assert.AreEqual( 1f, s.UiScale );
		Assert.IsTrue( s.Subtitles );
		Assert.IsFalse( s.Captions );
		Assert.AreEqual( "en", s.Language );
	}

	[TestMethod]
	[DataRow( "de", "de" )]
	[DataRow( "de-DE", "de" )]
	[DataRow( "DE_at", "de" )]
	[DataRow( " en-GB ", "en" )]
	[DataRow( "fr", "en" )]
	[DataRow( "", "en" )]
	[DataRow( null, "en" )]
	[DataRow( "-de", "en" )]
	public void LanguageForMapsSystemCodesToSupportedLanguages( string? system, string expected )
	{
		Assert.AreEqual( expected, GameSettings.LanguageFor( system ) );
	}

	[TestMethod]
	public void SystemLanguageIsTheDefaultOfAFreshFile()
	{
		Assert.AreEqual( "de", SettingsSerializer.Deserialize( null, "de" ).Language );
		Assert.AreEqual( "de", SettingsSerializer.Deserialize( "not json", "de" ).Language );
		Assert.AreEqual( "en", SettingsSerializer.Deserialize( "{}", "es" ).Language );
	}

	[TestMethod]
	public void VolumesAreClampedToZeroAndOne()
	{
		var s = new GameSettings
		{
			MasterVolume = -1f,
			MusicVolume = 2f,
			VoiceVolume = 0.25f,
			EffectsVolume = float.PositiveInfinity,
			UiVolume = float.NegativeInfinity,
		};

		Assert.AreEqual( 0f, s.MasterVolume );
		Assert.AreEqual( 1f, s.MusicVolume );
		Assert.AreEqual( 0.25f, s.VoiceVolume );
		Assert.AreEqual( 1f, s.EffectsVolume );
		Assert.AreEqual( 0f, s.UiVolume );
	}

	[TestMethod]
	public void NotANumberFallsBackToTheDefaultVolume()
	{
		var s = new GameSettings { MasterVolume = 0.3f, MusicVolume = 0.3f, UiScale = 1.3f };

		s.MasterVolume = float.NaN;
		s.MusicVolume = float.NaN;
		s.UiScale = float.NaN;

		Assert.AreEqual( 1f, s.MasterVolume );
		Assert.AreEqual( 0.8f, s.MusicVolume, 1e-6f );
		Assert.AreEqual( 1f, s.UiScale );
	}

	[TestMethod]
	public void UiScaleIsClampedToItsRange()
	{
		var s = new GameSettings();

		s.UiScale = 0.1f;
		Assert.AreEqual( GameSettings.MinUiScale, s.UiScale );

		s.UiScale = 5f;
		Assert.AreEqual( GameSettings.MaxUiScale, s.UiScale );

		s.UiScale = 1.25f;
		Assert.AreEqual( 1.25f, s.UiScale );
	}

	[TestMethod]
	public void LanguageAcceptsSupportedCodesOnly()
	{
		var s = new GameSettings();
		CollectionAssert.AreEqual( new[] { "en", "de" }, GameSettings.SupportedLanguages.ToArray() );

		s.Language = "de";
		Assert.AreEqual( "de", s.Language );

		s.Language = "DE";
		Assert.AreEqual( "de", s.Language, "codes are matched ignoring case and stored in their canonical form" );

		s.Language = "fr";
		Assert.AreEqual( "en", s.Language );

		s.Language = null!;
		Assert.AreEqual( "en", s.Language );
	}
}
