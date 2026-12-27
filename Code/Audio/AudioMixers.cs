using Sandbox.Audio;
using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>
/// The game's mixer tree (audio direction §4): <c>Master → Music, Voice, Effects → Battle, World, UI</c>, built once
/// per session on top of the engine's mixers and driven by <see cref="GameSettings"/> volumes. The open sea has no
/// rooms, so occlusion, reverb and Doppler are off on every mixer; music and UI are 2D.
/// </summary>
public static class AudioMixers
{
	/// <summary>Voice budget of the whole mix (audio direction §4).</summary>
	public const int MaxVoices = 32;

	private static GameSettings _settings = new();

	/// <summary>Music bus (<see cref="MusicPlayback"/>).</summary>
	public static Mixer Music { get; private set; }

	/// <summary>Voice bus (radio callouts).</summary>
	public static Mixer Voice { get; private set; }

	/// <summary>Effects bus, parent of Battle, World and UI.</summary>
	public static Mixer Effects { get; private set; }

	/// <summary>Fire, flight, impacts and sinking.</summary>
	public static Mixer Battle { get; private set; }

	/// <summary>Ocean bed, stings, ships, fire loops.</summary>
	public static Mixer World { get; private set; }

	/// <summary>Menu and placement sounds.</summary>
	public static Mixer UI { get; private set; }

	/// <summary>The settings the bus volumes follow (defaults until the settings screen exists).</summary>
	public static GameSettings Settings
	{
		get => _settings;
		set
		{
			_settings = value ?? new GameSettings();
			ApplyVolumes();
		}
	}

	/// <summary>Builds the tree if it is not there yet (idempotent) and applies the volumes.</summary>
	public static void Ensure()
	{
		var master = Mixer.Master;

		// The engine's default tree is Master → Music, Game, UI, Voice. "Game" (the default mixer) becomes Effects;
		// a top-level "UI" is replaced by one below Effects.
		Music = Child( master, "Music", null );
		Voice = Child( master, "Voice", null );
		Effects = Child( master, "Effects", "Game" );

		Mixer.Default = Effects;
		foreach ( var stray in master.GetChildren().Where( c => c.Name == "UI" ).ToArray() )
		{
			stray.Destroy();
		}

		Battle = Child( Effects, "Battle", null );
		World = Child( Effects, "World", null );
		UI = Child( Effects, "UI", null );

		master.MaxVoices = MaxVoices;
		foreach ( var m in new[] { master, Music, Voice, Effects, Battle, World, UI } )
		{
			m.Occlusion = 0f;
			m.Reverb = 0f;
			m.Doppler = 0f;
		}

		Music.Spatializing = 0f;
		UI.Spatializing = 0f;

		// The master's 32 voices are shared out so no bus can starve the others: 12 + 14 + 4 + 2 = 32 (audio direction §4, §7).
		Battle.MaxVoices = 12;
		World.MaxVoices = 14;
		UI.MaxVoices = 4;
		Voice.MaxVoices = 2;
		ApplyVolumes();
	}

	/// <summary>Pushes the settings' bus volumes into the mixers.</summary>
	public static void ApplyVolumes()
	{
		if ( Music is null )
		{
			return;
		}

		Mixer.Master.Volume = _settings.MasterVolume;
		Music.Volume = _settings.MusicVolume;
		Voice.Volume = _settings.VoiceVolume;
		Effects.Volume = _settings.EffectsVolume;
		UI.Volume = _settings.UiVolume;
		Battle.Volume = 1f;
		World.Volume = 1f;
		ApplyAccessibility();
	}

	/// <summary>
	/// Applies the accessibility settings: the Reduced dynamic range adds a <see cref="NightCompressor"/> to the master bus;
	/// Mono audio turns spatialising off on every bus, so each sound comes out of all speakers alike (the engine has no
	/// downmix hook: its processors see one channel at a time). Idempotent; called whenever the settings change.
	/// </summary>
	public static void ApplyAccessibility()
	{
		var master = Mixer.Master;
		if ( master is null || Music is null )
		{
			return;
		}

		Toggle<NightCompressor>( master, _settings.DynamicRange == DynamicRange.Reduced );
		var spatial = _settings.MonoAudio ? 0f : 1f;
		foreach ( var m in new[] { Effects, Battle, World, Voice } )
		{
			m.Spatializing = spatial;
		}
	}

	private static void Toggle<T>( Mixer mixer, bool on ) where T : AudioProcessor, new()
	{
		var existing = mixer.GetProcessor<T>();
		if ( on && existing is null )
		{
			mixer.AddProcessor( new T() );
		}
		else if ( !on && existing is not null )
		{
			mixer.RemoveProcessor( existing );
		}
	}

	/// <summary>The tree as indented text (name and volume), for logs and tests.</summary>
	public static string Describe()
	{
		var sb = new System.Text.StringBuilder();
		Dump( Mixer.Master, 0, sb );
		return sb.ToString();
	}

	private static void Dump( Mixer m, int depth, System.Text.StringBuilder sb )
	{
		sb.AppendLine( $"{new string( ' ', depth * 2 )}{m.Name} vol={m.Volume:0.##}" );
		foreach ( var c in m.GetChildren() )
		{
			Dump( c, depth + 1, sb );
		}
	}

	private static Mixer Child( Mixer parent, string name, string renameFrom )
	{
		var existing = parent.GetChildren().FirstOrDefault( c => c.Name == name );
		if ( existing is not null )
		{
			return existing;
		}

		var legacy = renameFrom is null ? null : parent.GetChildren().FirstOrDefault( c => c.Name == renameFrom );
		if ( legacy is not null )
		{
			legacy.Name = name;
			return legacy;
		}

		var created = parent.AddChild();
		created.Name = name;
		return created;
	}
}
