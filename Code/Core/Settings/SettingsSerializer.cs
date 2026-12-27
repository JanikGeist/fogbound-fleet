#nullable enable

using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Schiffe.Core.Settings;

/// <summary>
/// Reads and writes <see cref="GameSettings"/> as versioned JSON, using <see cref="JsonNode"/> so nothing relies on reflection.
/// Reading never throws: corrupt JSON gives the defaults, a wrong-typed field gives its default, unknown fields are ignored,
/// and older layouts are migrated forward (see <see cref="SettingsMigrations"/>). Storage (the file) belongs to the Game layer.
/// </summary>
public static class SettingsSerializer
{
	/// <summary>Key holding the layout version.</summary>
	public const string VersionKey = "settingsVersion";

	/// <summary>Writes the settings as indented JSON.</summary>
	public static string Serialize( GameSettings settings )
	{
		ArgumentNullException.ThrowIfNull( settings );
		var o = new JsonObject
		{
			[VersionKey] = GameSettings.CurrentSettingsVersion,
			["masterVolume"] = JsonValue.Create( settings.MasterVolume ),
			["musicVolume"] = JsonValue.Create( settings.MusicVolume ),
			["voiceVolume"] = JsonValue.Create( settings.VoiceVolume ),
			["effectsVolume"] = JsonValue.Create( settings.EffectsVolume ),
			["uiVolume"] = JsonValue.Create( settings.UiVolume ),
			["monoAudio"] = settings.MonoAudio,
			["dynamicRange"] = settings.DynamicRange.ToString(),
			["cinematics"] = settings.Cinematics.ToString(),
			["launchCamera"] = settings.LaunchCamera,
			["battlefieldLayout"] = settings.BattlefieldLayout.ToString(),
			["highContrastGrid"] = settings.HighContrastGrid,
			["fogDensity"] = settings.FogDensity.ToString(),
			["graphicsQuality"] = settings.GraphicsQuality.ToString(),
			["reduceMotion"] = settings.ReduceMotion,
			["colourBlindPalette"] = settings.ColourBlindPalette.ToString(),
			["uiScale"] = JsonValue.Create( settings.UiScale ),
			["challengesMinimized"] = settings.ChallengesMinimized,
			["subtitles"] = settings.Subtitles,
			["captions"] = settings.Captions,
			["language"] = settings.Language,
		};
		return o.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
	}

	/// <summary>Reads settings from JSON. Never throws; falls back field by field to the defaults.</summary>
	/// <param name="json">The stored file, or null.</param>
	/// <param name="systemLanguage">The system/s&amp;box language code, the default when the file has no language (see <see cref="GameSettings.LanguageFor"/>).</param>
	public static GameSettings Deserialize( string? json, string? systemLanguage = null )
	{
		var settings = new GameSettings { Language = GameSettings.LanguageFor( systemLanguage ) };
		if ( string.IsNullOrWhiteSpace( json ) )
		{
			return settings;
		}

		JsonObject root;
		try
		{
			if ( JsonNode.Parse( json ) is not JsonObject o )
			{
				return settings;
			}

			root = o;
		}
		catch ( JsonException )
		{
			return settings;
		}

		// A missing or unreadable version means the oldest layout (v0).
		var version = root[VersionKey] is JsonValue v && v.TryGetValue( out int n ) ? n : 0;
		root = SettingsMigrations.Migrate( root, version );

		// Each field is read on its own: a value of the wrong type keeps the default, an out-of-range one is clamped by the setter.
		ReadFloat( root, "masterVolume", x => settings.MasterVolume = x );
		ReadFloat( root, "musicVolume", x => settings.MusicVolume = x );
		ReadFloat( root, "voiceVolume", x => settings.VoiceVolume = x );
		ReadFloat( root, "effectsVolume", x => settings.EffectsVolume = x );
		ReadFloat( root, "uiVolume", x => settings.UiVolume = x );
		ReadBool( root, "monoAudio", x => settings.MonoAudio = x );
		ReadEnum<DynamicRange>( root, "dynamicRange", x => settings.DynamicRange = x );
		ReadEnum<CinematicsLevel>( root, "cinematics", x => settings.Cinematics = x );
		ReadBool( root, "launchCamera", x => settings.LaunchCamera = x );
		ReadEnum<BattlefieldLayout>( root, "battlefieldLayout", x => settings.BattlefieldLayout = x );
		ReadBool( root, "highContrastGrid", x => settings.HighContrastGrid = x );
		ReadEnum<FogDensity>( root, "fogDensity", x => settings.FogDensity = x );
		ReadEnum<GraphicsQuality>( root, "graphicsQuality", x => settings.GraphicsQuality = x );
		ReadBool( root, "reduceMotion", x => settings.ReduceMotion = x );
		ReadEnum<ColourBlindPalette>( root, "colourBlindPalette", x => settings.ColourBlindPalette = x );
		ReadFloat( root, "uiScale", x => settings.UiScale = x );
		ReadBool( root, "challengesMinimized", x => settings.ChallengesMinimized = x );
		ReadBool( root, "subtitles", x => settings.Subtitles = x );
		ReadBool( root, "captions", x => settings.Captions = x );
		ReadString( root, "language", x => settings.Language = x );
		return settings;
	}

	private static void ReadFloat( JsonObject root, string key, Action<float> set )
	{
		// JSON has no NaN or Infinity, but a huge literal parses to infinity, which is not a usable value.
		if ( root[key] is JsonValue v && v.TryGetValue( out double d ) && double.IsFinite( d ) )
		{
			set( (float)d );
		}
	}

	private static void ReadBool( JsonObject root, string key, Action<bool> set )
	{
		if ( root[key] is JsonValue v && v.TryGetValue( out bool b ) )
		{
			set( b );
		}
	}

	private static void ReadString( JsonObject root, string key, Action<string> set )
	{
		if ( root[key] is JsonValue v && v.TryGetValue( out string? s ) && s is not null )
		{
			set( s );
		}
	}

	// Enums are stored by exact name. A number (also as a string, which Enum.TryParse would accept) or an unknown name is ignored.
	private static void ReadEnum<T>( JsonObject root, string key, Action<T> set ) where T : struct, Enum
	{
		if ( root[key] is not JsonValue v || !v.TryGetValue( out string? name ) || name is null )
		{
			return;
		}

		foreach ( var known in Enum.GetNames<T>() )
		{
			if ( known == name )
			{
				set( Enum.Parse<T>( name ) );
				return;
			}
		}
	}
}
