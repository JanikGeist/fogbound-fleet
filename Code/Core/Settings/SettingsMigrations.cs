#nullable enable

using System;
using System.Text.Json.Nodes;

namespace Schiffe.Core.Settings;

/// <summary>
/// Forward migrations of the settings JSON. Step <c>n</c> turns a version-<c>n</c> object into version <c>n+1</c>; a load runs
/// every step from the stored version up to <see cref="GameSettings.CurrentSettingsVersion"/>. Steps only ever move forward:
/// a file from a newer build is read best-effort, with its unknown fields ignored.
/// </summary>
/// <remarks>
/// To add a layout: bump <see cref="GameSettings.CurrentSettingsVersion"/>, add a <c>case</c> in <see cref="Step"/>
/// for the old version, and a test in <c>SettingsMigrationTests</c>. Old files must keep loading.
/// </remarks>
internal static class SettingsMigrations
{
	/// <summary>Migrates <paramref name="root"/> from <paramref name="fromVersion"/> to the current version.</summary>
	public static JsonObject Migrate( JsonObject root, int fromVersion )
	{
		var version = Math.Max( 0, fromVersion );
		while ( version < GameSettings.CurrentSettingsVersion )
		{
			root = Step( version, root );
			version++;
			root[SettingsSerializer.VersionKey] = version;
		}

		return root;
	}

	private static JsonObject Step( int fromVersion, JsonObject root ) => fromVersion switch
	{
		0 => MigrateV0ToV1( root ),
		1 => MigrateV1ToV2( root ),
		_ => throw new InvalidOperationException( $"no settings migration from version {fromVersion}" ),
	};

	/// <summary>
	/// v0 was the prototype: volumes as whole percents under <c>master</c> and <c>music</c>, and <c>showSubtitles</c>.
	/// v1 stores volumes as 0–1 fractions under <c>masterVolume</c>/<c>musicVolume</c> and calls the flag <c>subtitles</c>.
	/// </summary>
	private static JsonObject MigrateV0ToV1( JsonObject root )
	{
		MovePercent( root, "master", "masterVolume" );
		MovePercent( root, "music", "musicVolume" );

		if ( root["showSubtitles"] is JsonValue v && v.TryGetValue( out bool subtitles ) )
		{
			root["subtitles"] = subtitles;
		}

		root.Remove( "showSubtitles" );
		return root;
	}

	/// <summary>
	/// v1 always wrote <c>language: "en"</c> although the player couldn't choose one yet. v2 has a language selector whose
	/// default is the system language, so the v1 value is dropped and the default applies.
	/// </summary>
	private static JsonObject MigrateV1ToV2( JsonObject root )
	{
		root.Remove( "language" );
		return root;
	}

	private static void MovePercent( JsonObject root, string oldKey, string newKey )
	{
		root.Remove( oldKey, out var node );
		if ( node is JsonValue v && v.TryGetValue( out double percent ) && double.IsFinite( percent ) )
		{
			root[newKey] = Math.Clamp( percent, 0d, 100d ) / 100d;
		}
	}
}
