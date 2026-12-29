#nullable enable

using System;

namespace Schiffe.Core.Settings;

/// <summary>The non-voice sounds that get an on-screen caption when the Captions setting is on (GDD §11, audio direction §4).</summary>
public enum CaptionKind
{
	/// <summary>An enemy shell is on its way.</summary>
	IncomingShell = 0,

	/// <summary>An enemy shell hit one of the player's ships.</summary>
	HitOnOwnShip = 1,

	/// <summary>A ship went down.</summary>
	ShipSunk = 2,

	/// <summary>A thunder roll.</summary>
	Thunder = 3,

	/// <summary>An anti-air battery opens fire.</summary>
	AntiAir = 4,

	/// <summary>A torpedo goes off in a net.</summary>
	TorpedoNet = 5,

	/// <summary>A listening post hears an order.</summary>
	ListeningPost = 6,

	/// <summary>A sea mine goes off.</summary>
	Mine = 7,

	/// <summary>A jamming station drowns out an order.</summary>
	JammingStation = 8,

	/// <summary>The siren of a coastal battery.</summary>
	CoastalBattery = 9,

	/// <summary>A decoy hulk breaks up.</summary>
	DecoyHulk = 10,

	/// <summary>A frigate sends a sonar pulse.</summary>
	Sonar = 11,

	/// <summary>The pulse comes back from a ship.</summary>
	SonarEcho = 12,
}

/// <summary>Token and display time of captions. Engine-free so the rules are unit tested.</summary>
public static class Captions
{
	/// <summary>The localization token of a caption, e.g. "[incoming shell]".</summary>
	public static string Token( CaptionKind kind ) => kind switch
	{
		CaptionKind.IncomingShell => "audio.caption.incoming_shell",
		CaptionKind.HitOnOwnShip => "audio.caption.hit_own_ship",
		CaptionKind.ShipSunk => "audio.caption.ship_sunk",
		CaptionKind.AntiAir => "audio.caption.anti_air",
		CaptionKind.TorpedoNet => "audio.caption.torpedo_net",
		CaptionKind.ListeningPost => "audio.caption.listening_post",
		CaptionKind.Mine => "audio.caption.mine",
		CaptionKind.JammingStation => "audio.caption.jamming_station",
		CaptionKind.CoastalBattery => "audio.caption.coastal_battery",
		CaptionKind.DecoyHulk => "audio.caption.decoy_hulk",
		CaptionKind.Sonar => "audio.caption.sonar",
		CaptionKind.SonarEcho => "audio.caption.sonar_echo",
		_ => "audio.caption.thunder",
	};

	/// <summary>Seconds the caption stays up.</summary>
	public static float Seconds( CaptionKind kind ) => kind == CaptionKind.Thunder ? 2.5f : 2f;
}

/// <summary>
/// Stops a caption from repeating while it is still up: a kind is allowed again once its time has run out. Instance
/// state, owned by the presentation side.
/// </summary>
public sealed class CaptionGate
{
	private readonly float[] _until = new float[Enum.GetValues<CaptionKind>().Length];

	/// <summary>True (and the kind is marked shown from <paramref name="now"/>) if the kind is not already on screen.</summary>
	public bool TryShow( CaptionKind kind, float now )
	{
		var i = (int)kind;
		if ( now < _until[i] )
		{
			return false;
		}

		_until[i] = now + Captions.Seconds( kind );
		return true;
	}

	/// <summary>Forgets everything shown (new scene).</summary>
	public void Reset() => Array.Clear( _until );
}

/// <summary>
/// The maths of the audio accessibility settings. The engine has no compressor, so the Reduced dynamic range is a small
/// downward compressor with make-up gain applied on the master bus (see <c>AudioProcessors</c> in the engine code).
/// </summary>
public static class AudioAccessibility
{
	/// <summary>Level (linear peak) above which the compressor works, about −9 dB.</summary>
	public const float Threshold = 0.35f;

	/// <summary>Compression ratio above the threshold.</summary>
	public const float Ratio = 3f;

	/// <summary>Make-up gain that lifts the quiet parts.</summary>
	public const float MakeUp = 1.6f;

	/// <summary>
	/// The gain for a signal whose short-term peak is <paramref name="peak"/> (0 to 1). Full range is unity. Reduced
	/// compresses what is above <see cref="Threshold"/> and applies <see cref="MakeUp"/>, so loud events come out
	/// lower than they went in and quiet ones higher; the output never exceeds 1.
	/// </summary>
	public static float CompressorGain( DynamicRange range, float peak )
	{
		if ( range == DynamicRange.Full || float.IsNaN( peak ) )
		{
			return 1f;
		}

		peak = Math.Clamp( peak, 0f, 1f );
		if ( peak <= 1e-4f )
		{
			return MakeUp;
		}

		var outPeak = peak <= Threshold ? peak : Threshold + (peak - Threshold) / Ratio;
		outPeak = Math.Min( outPeak * MakeUp, 1f );
		return outPeak / peak;
	}

	/// <summary>Moves <paramref name="current"/> towards <paramref name="target"/>: fast when the gain must fall (attack), slow when it recovers (release).</summary>
	public static float Smooth( float current, float target, float seconds, float attack = 0.005f, float release = 0.25f )
	{
		var time = target < current ? attack : release;
		var k = 1f - MathF.Exp( -Math.Max( seconds, 0f ) / Math.Max( time, 1e-4f ) );
		return current + (target - current) * k;
	}

	/// <summary>Mono downmix of one sample across the channels: their average.</summary>
	public static float Downmix( ReadOnlySpan<float> channels )
	{
		if ( channels.Length == 0 )
		{
			return 0f;
		}

		var sum = 0f;
		foreach ( var c in channels )
		{
			sum += c;
		}

		return sum / channels.Length;
	}
}
