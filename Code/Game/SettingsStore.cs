using Schiffe.Core.Settings;
using Schiffe.Presentation;

namespace Schiffe.Game;

/// <summary>
/// The user's settings at runtime: loaded once from the engine's per-game data folder (<c>FileSystem.Data</c>,
/// <c>settings.json</c>, written with <see cref="SettingsSerializer"/>), edited by the settings screen, saved on change.
/// Everything that depends on a setting listens to <see cref="Changed"/> or reads <see cref="Current"/>; the settings are
/// local to the player and never part of a match (GDD §9: layout is a client-side setting).
/// </summary>
public static class SettingsStore
{
	/// <summary>File name inside <c>FileSystem.Data</c>.</summary>
	public const string FileName = "settings.json";

	private static GameSettings _current;

	/// <summary>The settings in use. Loaded on first access; a missing or unreadable file gives the defaults.</summary>
	public static GameSettings Current
	{
		get
		{
			if ( _current is null )
			{
				_current = Load();
				AudioMixers.Settings = _current;
			}

			return _current;
		}
	}

	/// <summary>Raised after settings were changed through <see cref="Commit"/>.</summary>
	public static event System.Action Changed;

	/// <summary>Reads the file, or returns defaults (never throws).</summary>
	public static GameSettings Load()
	{
		try
		{
			if ( FileSystem.Data.FileExists( FileName ) )
			{
				return SettingsSerializer.Deserialize( FileSystem.Data.ReadAllText( FileName ), SystemLanguage );
			}
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Settings could not be read, using defaults: {e.Message}" );
		}

		return Defaults();
	}

	/// <summary>
	/// The player's s&amp;box/system language code: the language default until the player picks one in the settings
	/// (<see cref="GameSettings.LanguageFor"/> maps it to a supported language, else English).
	/// </summary>
	public static string SystemLanguage => Sandbox.Language.SelectedCode;

	/// <summary>Fresh defaults, with the language from <see cref="SystemLanguage"/>.</summary>
	public static GameSettings Defaults() => new() { Language = GameSettings.LanguageFor( SystemLanguage ) };

	/// <summary>Writes the current settings to disk.</summary>
	public static void Save()
	{
		try
		{
			FileSystem.Data.WriteAllText( FileName, SettingsSerializer.Serialize( Current ) );
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Settings could not be saved: {e.Message}" );
		}
	}

	/// <summary>Applies the current values (mixer volumes, listeners) and saves them. Call after every edit.</summary>
	public static void Commit()
	{
		AudioMixers.Settings = Current;
		Save();
		Changed?.Invoke();
	}

	/// <summary>Back to the defaults (the settings screen's reset button).</summary>
	public static void Reset()
	{
		_current = Defaults();
		Commit();
	}

	/// <summary>Forgets the loaded settings so the next access reads the file again (verification of persistence).</summary>
	public static void Unload() => _current = null;

	/// <summary>
	/// CSS class for a root whose fullest state only fits a UI scale of 100 %: above that the screen has less room (864 instead of
	/// 1080 units in height at 125 %), and the stylesheet drops what can be spared.
	/// </summary>
	public static string LargeUiCss => Current.UiScale > 1.01f ? "large-ui" : "";

	/// <summary>Applies the UI scale setting to the screen panel next to <paramref name="owner"/> (cheap, call every frame).</summary>
	public static void ApplyUiScale( Component owner )
	{
		var panel = owner.Components.Get<ScreenPanel>();
		if ( panel is not null && panel.Scale != Current.UiScale )
		{
			panel.Scale = Current.UiScale;
		}
	}

	/// <summary>The cinematics level as the match setup's mode.</summary>
	public static CinematicsMode CinematicsMode => Current.Cinematics switch
	{
		CinematicsLevel.Short => CinematicsMode.Short,
		CinematicsLevel.Off => CinematicsMode.Off,
		_ => CinematicsMode.Full,
	};

	/// <summary>The cinematics a shot is shown with: reduce motion shortens Full to Short (no shot-cam flight).</summary>
	public static CinematicsMode EffectiveCinematics( CinematicsMode mode )
	{
		return Current.ReduceMotion && mode == CinematicsMode.Full ? CinematicsMode.Short : mode;
	}
}
