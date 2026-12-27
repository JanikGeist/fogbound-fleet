#nullable enable

using System;
using Schiffe.Core.Match;

namespace Schiffe.Core.Settings;

/// <summary>The moments of the game that have music, or none.</summary>
public enum MusicCue
{
	/// <summary>No music: the sea, the guns and the radio.</summary>
	None = 0,

	/// <summary>Main menu, setup and lobby.</summary>
	Menu,

	/// <summary>Placing the fleet.</summary>
	Placement,

	/// <summary>A fleet is nearly gone.</summary>
	Tense,

	/// <summary>The player won.</summary>
	Victory,

	/// <summary>The player lost.</summary>
	Defeat,
}

/// <summary>Which music belongs to which moment. Engine-free so the rules are unit tested.</summary>
public static class MusicCues
{
	/// <summary>
	/// The music of a running match. <paramref name="ownAfloat"/> and <paramref name="enemyAfloat"/> are the ships left as shown on screen, so the
	/// music never knows more than the player. Of <paramref name="total"/> ships per side, the last 30 % (rounded up) are the tense part.
	/// </summary>
	public static MusicCue InMatch( MatchPhase phase, int ownAfloat, int enemyAfloat, int total )
	{
		if ( phase is MatchPhase.Setup or MatchPhase.Placement )
		{
			return MusicCue.Placement;
		}

		return Math.Min( ownAfloat, enemyAfloat ) <= ((total * 3) + 9) / 10 && Math.Min( ownAfloat, enemyAfloat ) < total ? MusicCue.Tense : MusicCue.None;
	}

	/// <summary>Whether the music takes breaks (<see cref="MusicPacing"/>). The result of a match always has its piece.</summary>
	public static bool Rests( MusicCue cue ) => cue is MusicCue.Menu or MusicCue.Placement or MusicCue.Tense;

	/// <summary>The sound event of a cue, or null for no music.</summary>
	public static string? Sound( MusicCue cue ) => cue == MusicCue.None ? null : $"sounds/music/{cue.ToString().ToLowerInvariant()}.sound";

	/// <summary>Seconds to fade over to a cue: slow between moods, quick for the result.</summary>
	public static float Fade( MusicCue cue ) => cue switch
	{
		MusicCue.Victory or MusicCue.Defeat => 0.8f,
		MusicCue.Tense => 5f,
		_ => 2.5f,
	};
}

/// <summary>
/// The breaks in the music, so that it doesn't wear out: it plays for a while, fades out, and comes back after a quiet stretch, each of a random
/// length. A cue starts with music, except that one placement in three starts quiet, because most are over before the first break.
/// </summary>
public sealed class MusicPacing
{
	/// <summary>Shortest and longest stretch with music, in seconds.</summary>
	public static readonly (float Min, float Max) Play = (75f, 140f);

	/// <summary>Shortest and longest break, in seconds.</summary>
	public static readonly (float Min, float Max) Rest = (45f, 100f);

	/// <summary>Seconds a break takes to fade in or out.</summary>
	public const float FadeSeconds = 6f;

	private readonly Func<float> _roll;
	private readonly bool _rests;
	private float _left;

	/// <summary>Starts the pacing of <paramref name="cue"/>; <paramref name="roll"/> gives random numbers from 0 to 1.</summary>
	public MusicPacing( MusicCue cue, Func<float> roll )
	{
		_roll = roll;
		_rests = MusicCues.Rests( cue );
		Playing = cue != MusicCue.Placement || roll() >= 1f / 3f;
		_left = Length();
	}

	/// <summary>Whether there is music now, or a break.</summary>
	public bool Playing { get; private set; }

	/// <summary>Moves on by <paramref name="dt"/> seconds.</summary>
	public void Advance( float dt )
	{
		if ( !_rests )
		{
			return;
		}

		_left -= dt;
		if ( _left <= 0f )
		{
			Playing = !Playing;
			_left = Length();
		}
	}

	private float Length()
	{
		var (min, max) = Playing ? Play : Rest;
		return min + ((max - min) * _roll());
	}
}
