using System.Text.Json.Nodes;
using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

[TestClass]
public class SettingsMigrationTests
{
	[TestMethod]
	public void V0FileIsMigratedToV1()
	{
		// v0: volumes as whole percents under master/music, and showSubtitles.
		var json = "{\"master\":80,\"music\":50,\"showSubtitles\":false,\"uiScale\":1.1}";

		var s = SettingsSerializer.Deserialize( json );

		Assert.AreEqual( 0.8f, s.MasterVolume, 1e-6f );
		Assert.AreEqual( 0.5f, s.MusicVolume, 1e-6f );
		Assert.IsFalse( s.Subtitles );
		Assert.AreEqual( 1.1f, s.UiScale, 1e-6f, "fields that did not change carry over" );
	}

	[TestMethod]
	public void V0PercentsAreClampedWhenMigrated()
	{
		var s = SettingsSerializer.Deserialize( "{\"master\":250,\"music\":-5}" );

		Assert.AreEqual( 1f, s.MasterVolume );
		Assert.AreEqual( 0f, s.MusicVolume );
	}

	[TestMethod]
	public void V0FieldOfTheWrongTypeIsDroppedAndTheDefaultKept()
	{
		var s = SettingsSerializer.Deserialize( "{\"master\":\"loud\",\"showSubtitles\":\"yes\"}" );

		Assert.AreEqual( 1f, s.MasterVolume );
		Assert.IsTrue( s.Subtitles );
	}

	[TestMethod]
	public void MigrationRunsEveryStepUpToTheCurrentVersion()
	{
		var root = JsonNode.Parse( "{\"master\":40}" )!.AsObject();

		var migrated = SettingsMigrations.Migrate( root, 0 );

		Assert.AreEqual( GameSettings.CurrentSettingsVersion, (int)migrated["settingsVersion"]! );
		Assert.AreEqual( 0.4f, (double)migrated["masterVolume"]!, 1e-6 );
		Assert.IsNull( migrated["master"] );
	}

	[TestMethod]
	public void V1LanguageIsDroppedSoTheSystemLanguageApplies()
	{
		// v1 always wrote "en" (there was no selector yet), so it says nothing about the player's choice.
		var json = "{\"settingsVersion\":1,\"language\":\"en\",\"uiScale\":1.25}";

		var german = SettingsSerializer.Deserialize( json, "de-DE" );
		var english = SettingsSerializer.Deserialize( json, "fr" );

		Assert.AreEqual( "de", german.Language );
		Assert.AreEqual( "en", english.Language );
		Assert.AreEqual( 1.25f, german.UiScale, 1e-6f );
	}

	[TestMethod]
	public void V2LanguageIsThePlayersChoiceAndBeatsTheSystemLanguage()
	{
		var s = SettingsSerializer.Deserialize( "{\"settingsVersion\":2,\"language\":\"en\"}", "de" );

		Assert.AreEqual( "en", s.Language );
	}

	[TestMethod]
	public void CurrentAndNewerVersionsAreNotMigrated()
	{
		var current = JsonNode.Parse( "{\"settingsVersion\":1,\"master\":40}" )!.AsObject();
		var untouched = SettingsMigrations.Migrate( current, GameSettings.CurrentSettingsVersion );
		Assert.AreEqual( 40, (int)untouched["master"]! );

		var newer = JsonNode.Parse( "{\"settingsVersion\":5,\"master\":40}" )!.AsObject();
		Assert.AreEqual( 40, (int)SettingsMigrations.Migrate( newer, 5 )["master"]! );
	}

	[TestMethod]
	public void NegativeVersionMigratesFromTheOldestLayout()
	{
		var root = JsonNode.Parse( "{\"music\":20}" )!.AsObject();

		var migrated = SettingsMigrations.Migrate( root, -3 );

		Assert.AreEqual( 0.2f, (double)migrated["musicVolume"]!, 1e-6 );
	}
}
