using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// The effects of the weather (M6) that are not light or water: rain, drops on the lens, cloud shadows and low cloud over the
/// whole view, and lightning with thunder. Added next to the <see cref="ConditionsDirector"/> by the match director. The view effects
/// are two full-screen passes (<see cref="WeatherScreen"/>, added to the camera here and fed every frame): strengths come from the
/// blended conditions, drift and the rain's lean from the wind, the number of rain layers and running drops from the
/// graphics quality. Lightning strikes come from <see cref="LightningSchedule"/> (the match seed): each lifts the sky and ambient light
/// through <see cref="ConditionsDirector.Flash"/>, lights the low cloud and the rain, and rolls thunder after a delay by its distance.
/// <b>Reduce motion</b> turns the flash into one soft, dim swell (<see cref="WeatherMath.Flash"/>). Presentation only.
/// </summary>
public sealed class WeatherFx : Component
{
	private ConditionsDirector _conditions;
	private LightningSchedule _schedule;
	private ulong _seed = ulong.MaxValue;
	private WeatherScreen _screen;
	private Vector2 _cloudOffset;
	private Vector2 _lowCloudOffset;
	private float _rainFall;
	private Vector2 _curtainOffset;
	private Vector2 _gustOffset;
	private Vector2 _shear;
	private float _drops;
	private float _flashAge = 99f;
	private readonly List<(float At, float Volume)> _thunder = new();
	private float _clock;

	/// <summary>The scene's weather effects (verification), or null.</summary>
	public static WeatherFx Instance { get; private set; }

	/// <summary>Strikes so far in this match.</summary>
	public int Strikes => _schedule?.Strikes ?? 0;

	/// <summary>The flash brightness right now (0..1, already scaled for Reduce motion).</summary>
	public float FlashNow { get; private set; }

	/// <summary>Peak flash brightness seen since the match started (verification: Reduce motion must stay at 0.28 or below).</summary>
	public float PeakFlash { get; private set; }

	/// <summary>Thunder rolls played so far.</summary>
	public int ThunderPlayed { get; private set; }

	/// <summary>True while rain falls over the view.</summary>
	public bool RainActive => _screen.IsValid() && _screen.DrawWorld && (_conditions?.Rain ?? 0f) > 0.01f;

	/// <summary>How wet the lens is right now (0..1): drops gather while it rains and dry up after.</summary>
	public float LensDrops => _drops;

	protected override void OnEnabled() => Instance = this;

	protected override void OnDisabled()
	{
		if ( Instance == this )
		{
			Instance = null;
		}

		if ( _screen.IsValid() )
		{
			_screen.Destroy();
		}

		_screen = null;
		if ( _conditions.IsValid() )
		{
			_conditions.Flash = 0f;
		}
	}

	protected override void OnUpdate()
	{
		_conditions ??= Components.Get<ConditionsDirector>() ?? Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		if ( _conditions is null || _conditions.Weather is null )
		{
			return;
		}

		UpdateLightning();
		UpdateScreen();
	}

	/// <summary>Strikes lightning now (verification and the review): flash and thunder as for a scheduled strike.</summary>
	public void StrikeNow( float distance01 = 0.3f )
	{
		_flashAge = 0f;
		_thunder.Add( (_clock + WeatherMath.ThunderDelay( distance01 ), WeatherMath.ThunderVolume( distance01 )) );
	}

	/// <summary>Holds the flash at its first peak (the review frames the worst moment): pass a negative number to release.</summary>
	public void HoldFlashAt( float age ) => _hold = age;

	private float _hold = -1f;

	private void UpdateScreen()
	{
		var cam = Scene.Camera;
		if ( cam is null )
		{
			return;
		}

		if ( !_screen.IsValid() || _screen.GameObject != cam.GameObject )
		{
			if ( _screen.IsValid() )
			{
				_screen.Destroy();
			}

			_screen = cam.GameObject.Components.GetOrCreate<WeatherScreen>();
			_screen.Flags |= ComponentFlags.NotSaved;
		}

		var c = _conditions;
		var dt = Time.Delta;
		var rain = c.Rain;
		var flash = FlashNow;

		// The wind, as a heading on the sea and as it crosses the screen (camera right).
		var heading = c.WindDirection.DegreeToRadian();
		var wind = new Vector2( MathF.Cos( heading ), MathF.Sin( heading ) );
		var speed = c.WindSpeed;
		var drift = speed * WeatherMath.InchesPerMetre;
		// The shader adds these two to the place it samples, so the pattern moves against them: subtract to drift with the wind.
		_cloudOffset -= wind * (drift * dt / CloudScale);
		_lowCloudOffset -= wind * (drift * 1.5f * dt / (CloudScale * 0.42f));
		_curtainOffset += wind * (drift * 0.8f * dt / 26000f);
		// Gusts outrun the showers; Reduce motion keeps the lean almost steady.
		var gust = SettingsStore.Current.ReduceMotion ? 0.12f : 0.8f;
		_gustOffset += wind * (drift * 2.5f * dt / 11000f);
		_shear = Vector2.Lerp( _shear, LeanAcrossView( wind, cam.WorldRotation ) * WeatherMath.RainLean( speed ), 1f - MathF.Exp( -dt * 0.5f ) );
		_rainFall += dt;
		_drops = WeatherMath.LensWetness( _drops, rain, dt );

		var water = Scene.GetAllComponents<WaterBody>().FirstOrDefault();
		var haze = c.HazeColor;
		var sun = c.SunTint;
		var sunLum = MathF.Max( 0.05f, (0.3f * sun.r) + (0.59f * sun.g) + (0.11f * sun.b) );
		var lowQuality = Vfx.ParticleScale < 0.6f;

		var seaLevel = water.IsValid() ? water.WorldPosition.z : 0f;
		var layout = WeatherMath.RainLayout( cam.WorldPosition.z - seaLevel, cam.FieldOfView );

		var w = _screen.World;
		w.Set( "SeaLevel", seaLevel );
		w.Set( "Flash", flash );
		w.Set( "CloudOffset", _cloudOffset );
		w.Set( "CloudScale", CloudScale );
		w.Set( "CloudCover", c.CloudCover );
		w.Set( "CloudShadow", c.CloudShadow );
		w.Set( "SunBreakTint", new Vector3( 1f + (0.25f * sun.r / sunLum), 1f + (0.25f * sun.g / sunLum), 1f + (0.25f * sun.b / sunLum) ) * 0.95f );
		w.Set( "LowCloud", c.LowCloud );
		w.Set( "LowCloudHeight", LowCloudHeight );
		w.Set( "LowCloudOffset", _lowCloudOffset );
		w.Set( "LowCloudColor", new Vector3( haze.r, haze.g, haze.b ) * 0.9f );
		w.Set( "Rain", rain );
		w.Set( "RainFall", _rainFall );
		w.Set( "Snow", c.Snow ? 1f : 0f );
		w.Set( "RainShear", c.Snow ? _shear * SnowLean : _shear );
		w.Set( "CurtainOffset", _curtainOffset );
		w.Set( "GustOffset", _gustOffset );
		w.Set( "RainGust", gust );
		w.Set( "RainScale", layout.Scale );
		w.Set( "RainScaleNext", layout.Next );
		w.Set( "RainBlend", layout.Blend );
		w.Set( "RainTop", RainTop );
		w.Set( "RainColor", new Vector3( haze.r, haze.g, haze.b ) * 1.05f );
		w.Set( "RainSlabs", lowQuality ? 6f : 14f );
		w.Set( "RainPerCell", Vfx.ParticleScale >= 0.95f ? 2f : 1f );
		w.Set( "Cheap", lowQuality ? 1f : 0f );
		w.Set( "SplashTime", _rainFall );
		_screen.DrawWorld = rain > 0.001f || c.CloudShadow > 0.001f || c.LowCloud > 0.001f;

		var l = _screen.Lens;
		l.Set( "Drops", _drops );
		l.Set( "DropTime", _rainFall );
		l.Set( "Snow", c.Snow ? 1f : 0f );
		l.Set( "Sliders", lowQuality || c.Snow ? 0f : 1f );
		_screen.DrawLens = _drops > 0.002f;
	}

	/// <summary>
	/// The direction the rain leans for a wind, seen from the camera. Rain blown away from the camera falls along the line of sight: its
	/// streaks shrink to dots and leave a hole in the picture. That part of the wind turns sideways, at the same strength.
	/// </summary>
	private static Vector2 LeanAcrossView( Vector2 wind, Rotation view )
	{
		var right = new Vector2( view.Right.x, view.Right.y ).Normal;
		var ahead = new Vector2( -right.y, right.x );
		var away = Vector2.Dot( wind, ahead );
		if ( away <= 0f )
		{
			return wind;
		}

		return right * (Vector2.Dot( wind, right ) < 0f ? -1f : 1f);
	}

	/// <summary>Height above the sea the rain layers are laid out from at scale 1 (fixed, so the drops stay put in the world as the camera moves).</summary>
	private const float RainTop = 30000f;

	/// <summary>How much more than rain snow leans with the wind: it falls slowly.</summary>
	private const float SnowLean = 2f;

	/// <summary>World units across one cell of the cloud-shadow noise.</summary>
	private const float CloudScale = 20000f;

	/// <summary>Height of the lower low-cloud layer (the upper one is 45 % higher); the tactical camera is at about 29,000.</summary>
	private const float LowCloudHeight = 9000f;

	private void UpdateLightning()
	{
		_clock += Time.Delta;
		if ( _schedule is null || _seed != _conditions.Seed )
		{
			_seed = _conditions.Seed;
			_schedule = new LightningSchedule( _seed );
		}

		var reduce = SettingsStore.Current.ReduceMotion;
		if ( _schedule.Advance( Time.Delta, _conditions.LightningPerMinute, out var distance ) )
		{
			StrikeNow( distance );
		}

		if ( _hold >= 0f )
		{
			_flashAge = _hold;
		}
		else if ( _flashAge < 90f )
		{
			_flashAge += Time.Delta;
			if ( WeatherMath.FlashOver( _flashAge, reduce ) )
			{
				_flashAge = 99f;
			}
		}

		FlashNow = WeatherMath.Flash( _flashAge, reduce );
		PeakFlash = Math.Max( PeakFlash, FlashNow );
		_conditions.Flash = FlashNow;

		for ( var i = _thunder.Count - 1; i >= 0; i-- )
		{
			if ( _clock >= _thunder[i].At )
			{
				PlayThunder( _thunder[i].Volume );
				_thunder.RemoveAt( i );
			}
		}
	}

	// The sourced thunder strikes (sounds/world, CREDITS.md), taken in turn by the strike count.
	private static readonly string[] ThunderFiles =
	{
		"sounds/world/thunder_01.vsnd", "sounds/world/thunder_02.vsnd", "sounds/world/thunder_03.vsnd", "sounds/world/thunder_04.vsnd",
	};

	private void PlayThunder( float volume )
	{
		AudioMixers.Ensure();
		CaptionBus.Show( Schiffe.Core.Settings.CaptionKind.Thunder );
		var file = ThunderFiles[ThunderPlayed % ThunderFiles.Length];
		var handle = Sound.Play( new SoundEvent { Sounds = new List<SoundFile> { SoundFile.Load( file ) }, UI = true } );
		if ( handle.IsValid() )
		{
			handle.TargetMixer = AudioMixers.World;
			handle.Volume = 0.8f * volume;
			ThunderPlayed++;
		}
	}
}
