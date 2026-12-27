using System.Text.Json.Nodes;
using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

[TestClass]
public class SettingsSerializerTests
{
	private static GameSettings NonDefault() => new()
	{
		MasterVolume = 0.5f,
		MusicVolume = 0.1f,
		VoiceVolume = 0.2f,
		EffectsVolume = 0.3f,
		UiVolume = 0.4f,
		MonoAudio = true,
		DynamicRange = DynamicRange.Reduced,
		Cinematics = CinematicsLevel.Off,
		LaunchCamera = false,
		BattlefieldLayout = BattlefieldLayout.Stacked,
		HighContrastGrid = true,
		FogDensity = FogDensity.Light,
		GraphicsQuality = GraphicsQuality.Low,
		ReduceMotion = true,
		ColourBlindPalette = ColourBlindPalette.Tritanopia,
		UiScale = 1.25f,
		ChallengesMinimized = true,
		Subtitles = false,
		Captions = true,
		Language = "de",
	};

	private static void AssertSameAsNonDefault( GameSettings s )
	{
		Assert.AreEqual( 0.5f, s.MasterVolume );
		Assert.AreEqual( 0.1f, s.MusicVolume, 1e-6f );
		Assert.AreEqual( 0.2f, s.VoiceVolume, 1e-6f );
		Assert.AreEqual( 0.3f, s.EffectsVolume, 1e-6f );
		Assert.AreEqual( 0.4f, s.UiVolume, 1e-6f );
		Assert.IsTrue( s.MonoAudio );
		Assert.AreEqual( DynamicRange.Reduced, s.DynamicRange );
		Assert.AreEqual( CinematicsLevel.Off, s.Cinematics );
		Assert.IsFalse( s.LaunchCamera );
		Assert.AreEqual( BattlefieldLayout.Stacked, s.BattlefieldLayout );
		Assert.IsTrue( s.HighContrastGrid );
		Assert.AreEqual( FogDensity.Light, s.FogDensity );
		Assert.IsTrue( s.ReduceMotion );
		Assert.AreEqual( ColourBlindPalette.Tritanopia, s.ColourBlindPalette );
		Assert.AreEqual( 1.25f, s.UiScale );
		Assert.IsTrue( s.ChallengesMinimized );
		Assert.IsFalse( s.Subtitles );
		Assert.IsTrue( s.Captions );
		Assert.AreEqual( "de", s.Language );
	}

	[TestMethod]
	public void RoundTripKeepsEverySetting()
	{
		var json = SettingsSerializer.Serialize( NonDefault() );

		AssertSameAsNonDefault( SettingsSerializer.Deserialize( json ) );
	}

	[TestMethod]
	public void SerializeWritesTheVersionAndNamedEnums()
	{
		var json = SettingsSerializer.Serialize( NonDefault() );
		var root = JsonNode.Parse( json )!.AsObject();

		Assert.AreEqual( GameSettings.CurrentSettingsVersion, (int)root["settingsVersion"]! );
		Assert.AreEqual( "Stacked", (string)root["battlefieldLayout"]! );
		Assert.AreEqual( "Tritanopia", (string)root["colourBlindPalette"]! );
		Assert.IsTrue( json.Contains( '\n' ), "indented, so the file can be read and edited by hand" );
	}

	[TestMethod]
	public void SerializeRefusesNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>( () => SettingsSerializer.Serialize( null! ) );
	}

	[TestMethod]
	public void MissingOrEmptyInputGivesTheDefaults()
	{
		foreach ( var input in new string?[] { null, "", "   " } )
		{
			var s = SettingsSerializer.Deserialize( input );
			Assert.AreEqual( 0.8f, s.MusicVolume, 1e-6f );
			Assert.AreEqual( "en", s.Language );
		}
	}

	[TestMethod]
	public void CorruptJsonGivesTheDefaults()
	{
		foreach ( var input in new[] { "{not json", "{\"masterVolume\": 0.2", "garbage", "[1,2,3]", "42", "\"text\"", "null" } )
		{
			var s = SettingsSerializer.Deserialize( input );
			Assert.AreEqual( 1f, s.MasterVolume, input );
			Assert.AreEqual( CinematicsLevel.Full, s.Cinematics, input );
		}
	}

	[TestMethod]
	public void UnknownFieldsAreIgnored()
	{
		var json = "{\"settingsVersion\":1,\"futureThing\":{\"deep\":[1,2]},\"uiScale\":1.2,\"masterVolume\":0.4}";

		var s = SettingsSerializer.Deserialize( json );

		Assert.AreEqual( 1.2f, s.UiScale, 1e-6f );
		Assert.AreEqual( 0.4f, s.MasterVolume, 1e-6f );
		Assert.IsFalse( SettingsSerializer.Serialize( s ).Contains( "futureThing" ) );
	}

	[TestMethod]
	public void WrongTypedFieldKeepsItsDefaultAndTheRestStillLoads()
	{
		var json = """
			{
				"settingsVersion": 1,
				"masterVolume": "loud",
				"musicVolume": true,
				"monoAudio": "yes",
				"cinematics": 7,
				"fogDensity": "Nope",
				"colourBlindPalette": null,
				"language": 3,
				"subtitles": false,
				"uiScale": 1.1
			}
			""";

		var s = SettingsSerializer.Deserialize( json );

		Assert.AreEqual( 1f, s.MasterVolume );
		Assert.AreEqual( 0.8f, s.MusicVolume, 1e-6f );
		Assert.IsFalse( s.MonoAudio );
		Assert.AreEqual( CinematicsLevel.Full, s.Cinematics );
		Assert.AreEqual( FogDensity.Full, s.FogDensity );
		Assert.AreEqual( ColourBlindPalette.Off, s.ColourBlindPalette );
		Assert.AreEqual( "en", s.Language );
		Assert.IsFalse( s.Subtitles );
		Assert.AreEqual( 1.1f, s.UiScale, 1e-6f );
	}

	[TestMethod]
	public void EnumsAreReadByNameOnly()
	{
		var s = SettingsSerializer.Deserialize( "{\"settingsVersion\":1,\"cinematics\":\"Short\",\"battlefieldLayout\":\"Stacked\",\"dynamicRange\":\"Reduced\"}" );
		Assert.AreEqual( CinematicsLevel.Short, s.Cinematics );
		Assert.AreEqual( BattlefieldLayout.Stacked, s.BattlefieldLayout );
		Assert.AreEqual( DynamicRange.Reduced, s.DynamicRange );

		var numeric = SettingsSerializer.Deserialize( "{\"settingsVersion\":1,\"cinematics\":\"5\",\"battlefieldLayout\":\"1\"}" );
		Assert.AreEqual( CinematicsLevel.Full, numeric.Cinematics );
		Assert.AreEqual( BattlefieldLayout.SideBySide, numeric.BattlefieldLayout );
	}

	[TestMethod]
	public void OutOfRangeValuesInTheFileAreClamped()
	{
		var json = "{\"settingsVersion\":1,\"masterVolume\":5,\"musicVolume\":-2,\"uiScale\":0.1,\"language\":\"fr\"}";

		var s = SettingsSerializer.Deserialize( json );

		Assert.AreEqual( 1f, s.MasterVolume );
		Assert.AreEqual( 0f, s.MusicVolume );
		Assert.AreEqual( GameSettings.MinUiScale, s.UiScale );
		Assert.AreEqual( "en", s.Language );
	}

	[TestMethod]
	public void InfiniteNumbersInTheFileKeepTheDefault()
	{
		var s = SettingsSerializer.Deserialize( "{\"settingsVersion\":1,\"uiScale\":1e400,\"masterVolume\":-1e400}" );

		Assert.AreEqual( 1f, s.UiScale );
		Assert.AreEqual( 1f, s.MasterVolume );
	}

	[TestMethod]
	public void FileWithoutAVersionIsReadAsTheOldestLayout()
	{
		var s = SettingsSerializer.Deserialize( "{\"uiScale\":1.25,\"subtitles\":false}" );

		Assert.AreEqual( 1.25f, s.UiScale, 1e-6f );
		Assert.IsFalse( s.Subtitles );
	}

	[TestMethod]
	public void FileFromANewerBuildIsReadBestEffort()
	{
		var s = SettingsSerializer.Deserialize( "{\"settingsVersion\":9,\"uiScale\":1.2,\"someNewThing\":true}" );

		Assert.AreEqual( 1.2f, s.UiScale, 1e-6f );
		Assert.AreEqual( GameSettings.CurrentSettingsVersion, SettingsSerializer.Deserialize( "{\"settingsVersion\":9}" ).SettingsVersion );
	}

	[TestMethod]
	public void UnreadableVersionIsTreatedAsTheOldestLayout()
	{
		var s = SettingsSerializer.Deserialize( "{\"settingsVersion\":\"two\",\"uiScale\":1.1}" );

		Assert.AreEqual( 1.1f, s.UiScale, 1e-6f );
	}
}
