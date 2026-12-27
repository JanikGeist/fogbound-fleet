using Sandbox.Audio;
using Schiffe.Core.Fleets;
using Schiffe.Core.Orders;
using Schiffe.Core.Settings;
using Schiffe.UI;

namespace Schiffe.Presentation;

/// <summary>The line shown as a subtitle, and until when (scene time).</summary>
public static class SubtitleBus
{
	/// <summary>The text shown now, or empty.</summary>
	public static string Text { get; private set; } = "";

	/// <summary>Who speaks: true for the player's own side, false for the enemy-fire reports.</summary>
	public static bool Own { get; private set; } = true;

	private static float _until;

	/// <summary>Shows a line for <paramref name="seconds"/>.</summary>
	public static void Show( string text, bool own, float seconds )
	{
		Text = text;
		Own = own;
		_until = Time.Now + seconds;
	}

	/// <summary>Drops the line. For a new scene: its time starts over, so a line left from the last match would stay up.</summary>
	public static void Clear() => Text = "";

	/// <summary>Clears the line once its time is up (called by the panel every frame).</summary>
	public static string Current()
	{
		if ( Text.Length > 0 && Time.Now >= _until )
		{
			Text = "";
		}

		return Text;
	}
}

/// <summary>
/// The caption shown for a non-voice sound ("[incoming shell]"), when the Captions setting is on (GDD §11). Rendered by
/// <see cref="Schiffe.UI.SubtitlePanel"/> above the subtitle line; <see cref="CaptionGate"/> keeps a kind from repeating while it is up.
/// </summary>
public static class CaptionBus
{
	private static readonly CaptionGate Gate = new();
	private static float _until;
	private static float _last;

	/// <summary>The caption shown now, or empty.</summary>
	public static string Text { get; private set; } = "";

	/// <summary>Captions shown since the game began (verification).</summary>
	public static int Shown { get; private set; }

	/// <summary>Shows the caption of <paramref name="kind"/> if the setting is on and it is not already up.</summary>
	public static void Show( CaptionKind kind )
	{
		if ( Time.Now < _last )
		{
			Gate.Reset(); // scene time restarted (a new match)
		}

		_last = Time.Now;
		if ( !AudioMixers.Settings.Captions || !Gate.TryShow( kind, Time.Now ) )
		{
			return;
		}

		Text = Loc.T( Captions.Token( kind ) );
		_until = Time.Now + Captions.Seconds( kind );
		Shown++;
	}

	/// <summary>Drops the caption (see <see cref="SubtitleBus.Clear"/>).</summary>
	public static void Clear() => Text = "";

	/// <summary>Clears the caption once its time is up (called by the panel every frame).</summary>
	public static string Current()
	{
		if ( Text.Length > 0 && Time.Now >= _until )
		{
			Text = "";
		}

		return Text;
	}
}

/// <summary>
/// The radio callouts (audio direction §3.4). Each line is a recording per language (<c>Assets/sounds/voice/&lt;lang&gt;/</c>, made by
/// <c>tools/voice-lines.py</c>; overdrive, static and key clicks come from <c>tools/voice_radio.py</c>), said on the
/// <see cref="AudioMixers.Voice"/> mixer, which only trims the band (high-pass 300 Hz, low-pass 3 kHz). An officer gives our own reports, a lookout those of
/// enemy fire. Every line has a subtitle from an EN/DE token, shown through <see cref="SubtitleBus"/> when the setting is on. One line is
/// said at a time (<see cref="Callouts.Speaks"/>). Callouts duck the World mixer through <see cref="BattleAudio"/>.
/// </summary>
public sealed class RadioCallouts : Component
{
	/// <summary>The callouts of the running scene, or null.</summary>
	public static RadioCallouts Current { get; private set; }

	/// <summary>Callouts said since the scene began.</summary>
	public int Said { get; private set; }

	/// <summary>The last subtitle text said (verification).</summary>
	public string LastLine { get; private set; } = "";

	/// <summary>Seconds a subtitle stays up.</summary>
	[Property] public float SubtitleSeconds { get; set; } = 1.8f;

	/// <summary>The sound event of the last line said (verification).</summary>
	public string LastSound { get; private set; } = "";

	private SoundHandle _voice;
	private CalloutKind _speaking;
	private readonly CalloutPacing _pacing = new();

	/// <summary>
	/// Says a line, unless a line that matters as much is still being spoken or it is a routine line on its cooldown
	/// (<see cref="CalloutPacing"/>). <paramref name="role"/> picks the voice and the wording.
	/// </summary>
	public void Say( CalloutKind kind, ShotRole role, ShipClassId? ship = null, OrderKind order = default )
	{
		var talking = _voice.IsValid() && _voice.IsPlaying;
		var own = role == ShotRole.Outgoing;
		if ( !Callouts.Speaks( kind, talking ? _speaking : null ) || !_pacing.Due( kind, own, Time.Now ) )
		{
			return;
		}

		var shipName = ship is { } id ? Loc.Ship( id ) : Loc.T( "audio.callout.ship" );
		LastLine = Loc.T( Callouts.Token( kind, own, order ), "ship", shipName );
		LastSound = Callouts.Sound( kind, own, ship?.Value, Loc.LanguageCode, order );
		Said++;

		if ( talking )
		{
			_voice.Stop( 0.05f );
		}

		_speaking = kind;
		_voice = Sound.Play( LastSound );
		if ( _voice.IsValid() )
		{
			_voice.TargetMixer = AudioMixers.Voice;
		}
		else
		{
			Log.Warning( $"No recording for the callout {LastSound}" );
		}

		BattleAudio.Current?.Duck( 0.5f, 1.2f );
		BattleAudio.Current?.DuckMusic( 1.8f );
		if ( AudioMixers.Settings.Subtitles )
		{
			SubtitleBus.Show( LastLine, own, SubtitleSeconds );
		}
	}

	protected override void OnEnabled()
	{
		Current = this;
		SubtitleBus.Clear();
		CaptionBus.Clear();
		AudioMixers.Ensure();
		EnsureRadioFilter();
		EnsureSubtitleUi();
	}

	protected override void OnDisabled()
	{
		if ( Current == this )
		{
			Current = null;
		}
	}

	/// <summary>The radio chain on the voice mixer: high-pass then low-pass, idempotent.</summary>
	public static void EnsureRadioFilter()
	{
		var voice = AudioMixers.Voice;
		if ( voice is null )
		{
			return;
		}

		if ( voice.GetProcessor<HighPassProcessor>() is null )
		{
			voice.AddProcessor( new HighPassProcessor { Frequency = 300f } );
		}

		if ( voice.GetProcessor<LowPassProcessor>() is null )
		{
			voice.AddProcessor( new LowPassProcessor { Frequency = 3000f } );
		}
	}

	private void EnsureSubtitleUi()
	{
		var screen = Scene.GetAllComponents<ScreenPanel>().FirstOrDefault();
		if ( screen is null || screen.GameObject.Children.Any( c => c.Components.Get<Schiffe.UI.SubtitlePanel>() is not null ) )
		{
			return;
		}

		var go = new GameObject( true, "Subtitles" ) { Parent = screen.GameObject };
		go.AddComponent<Schiffe.UI.SubtitlePanel>();
	}
}
