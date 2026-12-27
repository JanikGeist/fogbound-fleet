namespace Schiffe.Presentation;

/// <summary>Menu, placement and log sounds on the UI mixer (<see cref="SoundIds"/>).</summary>
public static class UiSounds
{
	/// <summary>Button press.</summary>
	public static void Click() => Play( SoundIds.UiClick );

	/// <summary>Pointer over a button.</summary>
	public static void Hover() => Play( SoundIds.UiHover, 0.8f );

	/// <summary>A disabled or rejected action (low buzzer).</summary>
	public static void Deny() => Play( SoundIds.Invalid );

	/// <summary>Placement: a ship lifted.</summary>
	public static void Pickup() => Play( SoundIds.Pickup );

	/// <summary>Placement: a ship put down.</summary>
	public static void Drop() => Play( SoundIds.Drop );

	/// <summary>Placement: a ship turned.</summary>
	public static void Rotate() => Play( SoundIds.Rotate );

	/// <summary>Fleet locked in: engine-order telegraph.</summary>
	public static void Telegraph() => Play( SoundIds.ReadyTelegraph );

	/// <summary>A line is added to the shot log.</summary>
	public static void LogTick() => Play( SoundIds.LogTick, 0.8f );

	/// <summary>Number of UI sounds played this session (verification).</summary>
	public static int Played { get; private set; }

	/// <summary>The id of the last UI sound started (verification).</summary>
	public static string LastId { get; private set; }

	private static void Play( string id, float volume = 1f )
	{
		AudioMixers.Ensure();
		var handle = Sound.Play( id );
		if ( handle.IsValid() )
		{
			handle.TargetMixer = AudioMixers.UI;
			handle.Volume = volume;
		}

		Played++;
		LastId = id;
	}
}

/// <summary>A presentation step that only plays a cue when it is reached, so the sound follows the shots shown before it.</summary>
public sealed class CueStep : IPresentationStep
{
	private readonly Action _cue;
	private bool _done;

	/// <summary>Creates a step that runs <paramref name="cue"/> once.</summary>
	public CueStep( Action cue ) => _cue = cue;

	/// <inheritdoc/>
	public float Timeout => 0.5f;

	/// <inheritdoc/>
	public bool Update( float dt )
	{
		if ( !_done )
		{
			_done = true;
			_cue();
		}

		return true;
	}

	/// <inheritdoc/>
	public void Complete() => _done = true; // a flushed step (scene change, rebuild) stays silent
}
