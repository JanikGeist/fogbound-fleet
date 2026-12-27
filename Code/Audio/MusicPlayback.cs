using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>
/// Plays the music of the current moment (<see cref="MusicCues"/>) through the engine's <c>Game.Music</c>: one track at a time, crossfaded, on
/// the Music mixer, and across scene changes. Now and then it takes a break (<see cref="MusicPacing"/>): the track runs on silently, so it comes
/// back at another part. The files are levelled by <c>tools/music.py</c>, so they play at full volume.
/// </summary>
public static class MusicPlayback
{
	private static MusicPacing _pacing;
	private static bool _started;
	private static bool _missing;
	private static float _level = 1f;

	/// <summary>The cue asked for last.</summary>
	public static MusicCue Cue { get; private set; }

	/// <summary>False during a break (verification).</summary>
	public static bool Audible => _started && _level > 0f;

	/// <summary>Fades over to the music of <paramref name="cue"/> and keeps its breaks. Call it every frame.</summary>
	public static void Set( MusicCue cue )
	{
		// The track is checked too: in the editor the last session's cue outlives its music.
		if ( cue != Cue || (cue != MusicCue.None && _pacing is null) || (_started && Sandbox.Game.Music.Track is null) )
		{
			Change( cue );
		}

		if ( cue == MusicCue.None || _missing )
		{
			return;
		}

		var dt = MathF.Min( RealTime.Delta, 0.1f );
		_pacing.Advance( dt );
		if ( !_started )
		{
			if ( _pacing.Playing )
			{
				Start( MusicPacing.FadeSeconds );
			}

			return;
		}

		var target = _pacing.Playing ? 1f : 0f;
		if ( _level != target )
		{
			_level = _level.Approach( target, dt / MusicPacing.FadeSeconds );
			Sandbox.Game.Music.Volume = _level;
		}
	}

	private static void Change( MusicCue cue )
	{
		// A track in a break must not come up again while it fades out for good.
		Sandbox.Game.Music.Stop( _level < 0.5f ? 0f : 3f );
		Cue = cue;
		_started = false;
		_missing = false;
		_pacing = cue == MusicCue.None ? null : new MusicPacing( cue, () => Sandbox.Game.Random.Float( 0f, 1f ) );
		if ( _pacing is { Playing: true } )
		{
			Start( MusicCues.Fade( cue ) );
		}
	}

	private static void Start( float fade )
	{
		AudioMixers.Ensure();
		_started = true;
		_level = 1f;
		Sandbox.Game.Music.Volume = 1f;
		if ( ResourceLibrary.Get<SoundEvent>( MusicCues.Sound( Cue ) )?.Sounds?.FirstOrDefault() is { } track )
		{
			Sandbox.Game.Music.Play( track, 1f, true, fade );
		}
		else
		{
			_started = false;
			_missing = true; // once is enough
			Log.Warning( $"No music for {Cue}" );
		}
	}
}
