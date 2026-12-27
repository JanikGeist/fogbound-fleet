namespace Schiffe.Presentation;

/// <summary>
/// The stings of the weather on the World mixer (audio direction §3.1): wave crashes and wind gusts at random intervals, around the
/// zones, more often and louder as the blended wave height and wind of the <see cref="ConditionsDirector"/> rise (<see cref="AmbienceMix"/>).
/// Thunder is not here: <see cref="WeatherFx"/> times it to the lightning flashes. At most two stings play at once so the World bus's
/// voice share (14) stays free for the beds and the fleet. Created by <see cref="BattleAudio"/>.
/// </summary>
public sealed class WeatherStings : Component
{
	private const int MaxAtOnce = 2;
	private const float Spread = 2600f;

	private readonly List<SoundHandle> _playing = new();
	private float _crashIn = -1f;
	private float _gustIn = -1f;

	/// <summary>Wave crashes played (verification).</summary>
	public int Crashes { get; private set; }

	/// <summary>Wind gusts played (verification).</summary>
	public int Gusts { get; private set; }

	protected override void OnUpdate()
	{
		var audio = BattleAudio.Current;
		var conditions = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		if ( audio is null || conditions is null )
		{
			return;
		}

		_playing.RemoveAll( h => !h.IsValid() || h.IsStopped );
		_crashIn = Tick( _crashIn, AmbienceMix.CrashInterval( conditions.WaveHeight ) );
		_gustIn = Tick( _gustIn, AmbienceMix.GustInterval( conditions.WindSpeed ) );

		if ( _crashIn <= 0f && _crashIn > -1f && _playing.Count < MaxAtOnce )
		{
			_crashIn = -1f;
			Play( audio, "wave crash", SoundIds.WaveCrash, AmbienceMix.CrashVolume( conditions.WaveHeight ) );
			Crashes++;
		}

		if ( _gustIn <= 0f && _gustIn > -1f && _playing.Count < MaxAtOnce )
		{
			_gustIn = -1f;
			Play( audio, "wind gust", SoundIds.WindGust, AmbienceMix.GustVolume( conditions.WindSpeed ) );
			Gusts++;
		}
	}

	// A countdown that is drawn from the interval when it is idle (-1) and runs while the weather has stings; a weather without any parks it.
	private static float Tick( float left, (float Min, float Max) interval )
	{
		if ( interval.Max <= 0f )
		{
			return -1f;
		}

		return left <= -1f ? Sandbox.Game.Random.Float( interval.Min * 0.4f, interval.Max ) : left - Time.Delta;
	}

	private void Play( BattleAudio audio, string role, string id, float volume )
	{
		var centre = Vector3.Zero;
		var view = Scene.GetAllComponents<BattlefieldView>().FirstOrDefault();
		if ( view?.OwnZone is not null )
		{
			centre = view.OwnZone.WorldPosition;
		}

		var at = centre + new Vector3( Sandbox.Game.Random.Float( -Spread, Spread ), Sandbox.Game.Random.Float( -Spread, Spread ), 0f );
		var handle = audio.Play( role, id, at, AudioMixers.World, volume );
		if ( handle.IsValid() )
		{
			_playing.Add( handle );
		}
	}
}
