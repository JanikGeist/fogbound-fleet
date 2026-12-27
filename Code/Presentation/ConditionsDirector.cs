using Schiffe.Data;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// Applies a match's conditions (ADR-0009) to the battle scene at runtime: sun, sky, grade and fog from the
/// <see cref="TimeOfDayResource"/>, the ocean's wave settings, clouds, haze and foam from the <see cref="WeatherResource"/>.
/// One battle scene serves every combination, so networking only ever loads one scene (architecture §5.2). Presets blend
/// smoothly when the conditions change (<see cref="Blend"/>). Presentation only: Core never reads any of it.
/// </summary>
public sealed class ConditionsDirector : Component
{
	/// <summary>Seconds a change of conditions takes to blend.</summary>
	[Property, Range( 0, 30, false )] public float BlendSeconds { get; set; } = 6f;

	/// <summary>
	/// True for the stacked battlefield layout: the sun then uses the preset's stacked azimuth (≥ 35° off the camera axis, PoC F23).
	/// The layout setting sets it; it stays false until the stacked layout exists.
	/// </summary>
	[Property] public bool Stacked { get; set; }

	/// <summary>The preset applied (the target while blending).</summary>
	public TimeOfDayResource TimeOfDay { get; private set; }

	/// <summary>The weather applied (the target while blending).</summary>
	public WeatherResource Weather { get; private set; }

	/// <summary>Hull foam strength right now (blended), read by <see cref="HullFoam"/>.</summary>
	public float FoamAmount => _now.Foam;

	/// <summary>Wind strength right now (m/s).</summary>
	public float WindSpeed => _now.Wind;

	/// <summary>Wind heading right now (degrees, as the waves' direction), blended.</summary>
	public float WindDirection => _now.WindDirection;

	/// <summary>The ambience id of the weather (the audio spike wires it up; empty = default sea).</summary>
	public string AmbienceId => Snow && Weather?.AmbienceId == "sea_rain" ? "sea_overcast" : Weather?.AmbienceId ?? ""; // snow doesn't hiss on the water

	/// <summary>The current wave height (blended), for verification.</summary>
	public float WaveHeight => _now.WaveHeight;

	/// <summary>Rain strength right now (0 none, 1 downpour), blended; read by <see cref="WeatherFx"/>, the gulls and the ambience.</summary>
	public float Rain => _now.Rain;

	/// <summary>True where rain falls as snow: on the maps with icebergs.</summary>
	public bool Snow { get; private set; }

	/// <summary>How grey the light is right now (blended 0..1).</summary>
	public float Grey => _now.Grey;

	/// <summary>How dark the clouds are right now (blended 0..1).</summary>
	public float Gloom => _now.Gloom;

	/// <summary>Lightning strikes per minute right now (blended).</summary>
	public float LightningPerMinute => _now.Lightning;

	/// <summary>Cloud cover right now (blended 0..1): how much of the sea lies under a cloud shadow.</summary>
	public float CloudCover => _now.Cloud;

	/// <summary>How dark a cloud's shadow on the sea is right now (blended 0..1), read by <see cref="WeatherFx"/>.</summary>
	public float CloudShadow => _now.CloudShadow;

	/// <summary>How much low cloud drifts between the camera and the sea right now (blended 0..1), read by <see cref="WeatherFx"/>.</summary>
	public float LowCloud => _now.LowCloud;

	/// <summary>The distance haze's colour as applied (weathered, graded): the colour of low cloud and rain.</summary>
	public Color HazeColor { get; private set; } = new( 0.6f, 0.65f, 0.7f );

	/// <summary>The time of day's sun colour right now (blended, not weathered): the warmth of the sun breaks.</summary>
	public Color SunTint => _now.Sun;

	/// <summary>
	/// How bright the scene is right now, 0 (black) to 1 (a clear midday): the sun and sky light after grade, cloud, grey and gloom.
	/// The shallows sheet and the lighthouse lamp follow it. Lightning flashes are not part of it.
	/// </summary>
	public float Daylight { get; private set; } = 1f;

	/// <summary>
	/// How much help the battlefield grid needs to stay readable right now, 0 (clear midday over a sea without whitecaps: subtle) to 1 (storm, thick rain, deep dusk), blended.
	/// <see cref="GridOverlay"/> and <see cref="FloatGrid"/> raise their brightness and outline with it.
	/// </summary>
	public float GridBoost => Math.Clamp( MathF.Max( MathF.Max( 0.9f * _now.Gloom, 0.75f * _now.Rain ), MathF.Max( 0.55f * _now.Grey, MathF.Max( MathF.Max( 0.5f * _now.LowCloud, 0.4f * Math.Clamp( (_now.SeaWind - 9f) / 15f, 0f, 1f ) ), (1f - Daylight) * 1.4f ) ) ), 0f, 1f ); // SeaWind: lines must read over whitecaps too

	/// <summary>The sea-fog veil's colour right now (the time of day's tint, greyed by the weather), blended.</summary>
	public Color SeaFogTint => Weathered( _now.SeaFog, _now.Grey, _now.Gloom ) * 0.82f;

	/// <summary>What the ocean was last given.</summary>
	public OceanSurface.Conditions SeaConditions { get; private set; }

	/// <summary>The match seed the conditions were applied with (the lightning draws from it).</summary>
	public ulong Seed { get; private set; }

	/// <summary>
	/// Degrees the whole sea (waves and wind) is turned for this match, from the seed: the presets hold one heading each, so
	/// without it every match's waves would come from the same corner of the screen.
	/// </summary>
	public float SeaHeading { get; set; }

	/// <summary>
	/// A lightning flash on top of the look, 0..1, set by <see cref="WeatherFx"/> every frame: it lifts the sky and the ambient
	/// light for a moment. Already scaled for Reduce motion by the caller.
	/// </summary>
	public float Flash
	{
		get => _flash;
		set
		{
			if ( MathF.Abs( value - _flash ) > 0.0005f )
			{
				_flash = value;
				_pending = true;
			}
		}
	}

	private float _flash;

	/// <summary>True while a blend is running.</summary>
	public bool IsBlending => _t < 1f;

	/// <summary>One blendable snapshot of everything the presets drive.</summary>
	private struct Look
	{
		public float Elevation, Azimuth, SunIntensity, Cloud, Haze, Foam, Wind, SeaWind, CrestFoamCut, Grey, Gloom, Rain, Lightning, CloudShadow, LowCloud;
		public float WaveHeight, WaveLength, WaveWidth, WaveSteepness, WaveDirection, WaveSpeed, WindDirection, CrossSea;
		public Color Sun, Ambient, Sky, Grade, Fog, SeaFog;

		public static Look Lerp( Look a, Look b, float t ) => new()
		{
			Elevation = a.Elevation.LerpTo( b.Elevation, t ),
			Azimuth = a.Azimuth + (MathX.DeltaDegrees( a.Azimuth, b.Azimuth ) * t),
			SunIntensity = a.SunIntensity.LerpTo( b.SunIntensity, t ),
			Cloud = a.Cloud.LerpTo( b.Cloud, t ),
			Haze = a.Haze.LerpTo( b.Haze, t ),
			Foam = a.Foam.LerpTo( b.Foam, t ),
			Wind = a.Wind.LerpTo( b.Wind, t ),
			SeaWind = a.SeaWind.LerpTo( b.SeaWind, t ),
			CrestFoamCut = a.CrestFoamCut.LerpTo( b.CrestFoamCut, t ),
			Grey = a.Grey.LerpTo( b.Grey, t ),
			Gloom = a.Gloom.LerpTo( b.Gloom, t ),
			Rain = a.Rain.LerpTo( b.Rain, t ),
			Lightning = a.Lightning.LerpTo( b.Lightning, t ),
			CloudShadow = a.CloudShadow.LerpTo( b.CloudShadow, t ),
			LowCloud = a.LowCloud.LerpTo( b.LowCloud, t ),
			WaveHeight = a.WaveHeight.LerpTo( b.WaveHeight, t ),
			WaveLength = a.WaveLength.LerpTo( b.WaveLength, t ),
			WaveWidth = a.WaveWidth.LerpTo( b.WaveWidth, t ),
			WaveSteepness = a.WaveSteepness.LerpTo( b.WaveSteepness, t ),
			WaveDirection = a.WaveDirection + (MathX.DeltaDegrees( a.WaveDirection, b.WaveDirection ) * t),
			WaveSpeed = a.WaveSpeed.LerpTo( b.WaveSpeed, t ),
			WindDirection = a.WindDirection + (MathX.DeltaDegrees( a.WindDirection, b.WindDirection ) * t),
			CrossSea = a.CrossSea.LerpTo( b.CrossSea, t ),
			Sun = Color.Lerp( a.Sun, b.Sun, t ),
			Ambient = Color.Lerp( a.Ambient, b.Ambient, t ),
			Sky = Color.Lerp( a.Sky, b.Sky, t ),
			Grade = Color.Lerp( a.Grade, b.Grade, t ),
			Fog = Color.Lerp( a.Fog, b.Fog, t ),
			SeaFog = Color.Lerp( a.SeaFog, b.SeaFog, t ),
		};
	}

	private Look _from;
	private Look _now;
	private Look _to;
	private float _t = 1f;
	private float _clockOffset;
	private bool _hasLook;
	private bool _pending;
	private Fog _fog;

	/// <summary>
	/// Resolves a match's conditions (map defaults, random from the seed) against the shipped presets and applies them.
	/// <paramref name="instant"/> skips the blend (match start).
	/// </summary>
	public void Apply( MatchSetup settings, bool instant = true )
	{
		var map = ContentCatalog.FindMap( settings.MapId );
		var times = ContentCatalog.TimesOfDay();
		var weathers = ContentCatalog.Weathers();
		var (timeId, weatherId) = settings.Conditions.Resolve( map?.DefaultTimeOfDay ?? "midday", map?.DefaultWeather ?? "clear",
			times.Select( t => t.Id ).ToList(), weathers.Select( w => w.Id ).ToList(), settings.Seed );

		var tod = times.FirstOrDefault( t => t.Id == timeId );
		var weather = weathers.FirstOrDefault( w => w.Id == weatherId );
		if ( tod is null || weather is null )
		{
			Log.Warning( $"Conditions '{timeId}' / '{weatherId}' not found in the data assets, using the defaults" );
		}

		// Shared wave clock: the offset derives from the match seed, so both peers (and late joiners) see the same swell phase.
		_clockOffset = (settings.Seed % 997UL) * 3.7f;
		Seed = settings.Seed;
		Snow = map?.IslandStyle == IslandStyle.Ice;
		SeaHeading = OceanMath.SeaHeading( settings.Seed );
		Set( tod ?? new TimeOfDayResource { Id = "default" }, weather ?? new WeatherResource { Id = "default" }, instant );
	}

	/// <summary>Applies a preset pair, blending from the current look unless <paramref name="instant"/>.</summary>
	public void Set( TimeOfDayResource tod, WeatherResource weather, bool instant )
	{
		TimeOfDay = tod;
		Weather = weather;
		if ( tod.SunAzimuthStacked is > -TimeOfDayResource.MinStackedAzimuth and < TimeOfDayResource.MinStackedAzimuth )
		{
			Log.Warning( $"Time of day '{tod.Id}': stacked sun azimuth {tod.SunAzimuthStacked}° is closer than {TimeOfDayResource.MinStackedAzimuth}° to the camera axis, glare will drown the far zone" );
		}

		_to = LookOf( tod, weather );
		_to.WaveDirection += SeaHeading;
		_to.WindDirection += SeaHeading;
		if ( instant || !_hasLook )
		{
			_from = _now = _to;
			_t = 1f;
		}
		else
		{
			_from = _now;
			_t = 0f;
		}

		_hasLook = true;
		_pending = true;
		Push( true );
	}

	/// <summary>Blends to another pair of presets by id (verification and the future changing-conditions option).</summary>
	public bool Blend( string timeOfDayId, string weatherId )
	{
		var tod = ContentCatalog.FindTimeOfDay( timeOfDayId );
		var weather = ContentCatalog.FindWeather( weatherId );
		if ( tod is null || weather is null )
		{
			return false;
		}

		Set( tod, weather, false );
		return true;
	}

	/// <summary>Seconds per weather while <c>schiffe_weather_cycle</c> runs (0 = off). For judging the sea in a running battle.</summary>
	public static float CycleSeconds { get; set; }

	private float _cycleTimer;
	private int _cycleIndex;

	protected override void OnUpdate()
	{
		if ( !_hasLook )
		{
			return;
		}

		if ( CycleSeconds > 0f && (_cycleTimer += Time.Delta) >= CycleSeconds )
		{
			_cycleTimer = 0f;
			var weathers = ContentCatalog.Weathers();
			_cycleIndex = (_cycleIndex + 1) % weathers.Count;
			Log.Info( $"schiffe_weather_cycle: {weathers[_cycleIndex].Id}" );
			Blend( TimeOfDay?.Id ?? "midday", weathers[_cycleIndex].Id );
		}

		if ( _t < 1f )
		{
			_t = BlendSeconds <= 0f ? 1f : MathF.Min( 1f, _t + (Time.Delta / BlendSeconds) );
			var e = _t * _t * (3f - (2f * _t));
			_now = Look.Lerp( _from, _to, e );
			_pending = true;
		}

		// The battlefield rebuilds its ocean on every match start; re-apply to a water body that was created after the last push.
		Push( false );
	}

	private Look LookOf( TimeOfDayResource tod, WeatherResource w ) => new()
	{
		Elevation = tod.SunElevation,
		Azimuth = Stacked ? tod.SunAzimuthStacked : tod.SunAzimuth,
		SunIntensity = tod.SunIntensity,
		Cloud = w.CloudCover,
		Haze = w.Haze + (tod.Mist * (1f - w.Haze)), // dawn mist thickens any weather's haze
		Foam = w.FoamAmount,
		Wind = w.WindSpeed,
		SeaWind = w.SeaWind > 0f ? w.SeaWind : w.WindSpeed,
		CrestFoamCut = w.CrestFoamCut,
		Grey = w.Grey,
		Gloom = w.Gloom,
		Rain = w.RainAmount,
		Lightning = w.LightningPerMinute,
		CloudShadow = w.CloudShadow,
		LowCloud = w.LowCloud,
		WaveHeight = w.WaveHeight,
		WaveLength = w.WaveLength,
		WaveWidth = w.WaveWidth,
		WaveSteepness = w.WaveSteepness,
		WaveDirection = w.WaveDirection,
		WaveSpeed = w.WaveSpeed,
		WindDirection = w.WindDirection,
		CrossSea = w.CrossSea,
		Sun = tod.SunColor,
		Ambient = tod.AmbientColor,
		Sky = tod.SkyTint,
		Grade = tod.Grade,
		Fog = tod.FogTint,
		SeaFog = tod.SeaFogTint,
	};

	private static Color Mul( Color a, Color b ) => new( a.r * b.r, a.g * b.g, a.b * b.b, 1f );

	/// <summary>A colour as the weather sees it: pulled towards its own grey by <paramref name="grey"/> and darkened by <paramref name="gloom"/>.</summary>
	public static Color Weathered( Color c, float grey, float gloom )
	{
		var lum = (0.3f * c.r) + (0.59f * c.g) + (0.11f * c.b);
		var k = 1f - (0.6f * gloom);
		return new Color( c.r.LerpTo( lum, grey ) * k, c.g.LerpTo( lum, grey ) * k, c.b.LerpTo( lum, grey ) * k, 1f );
	}

	private static Color Mul( Color a, float k ) => new( a.r * k, a.g * k, a.b * k, 1f );

	private void Push( bool force )
	{
		var water = Scene.GetAllComponents<WaterBody>().FirstOrDefault();
		if ( !_pending && !force && (water is null || _lastWater == water) )
		{
			return;
		}

		var firstWater = water is not null && water != _lastWater;
		_lastWater = water;
		_pending = false;
		var l = _now;
		Vfx.Gloom = l.Gloom;
		Vfx.Mist = l.Haze;

		// Under a closed cloud deck the sun is veiled: its direct light (and the glitter it throws on the swell) drops, and the sky
		// light carries more of the scene, so Rain and Storm read as diffuse grey light rather than as a dimmed sunny day.
		var cloudDim = 1f - (0.55f * l.Cloud);
		var veil = Math.Clamp( 1f - (1.1f * l.Gloom) - (0.3f * l.Grey * l.Cloud), 0.15f, 1f );
		var sunLight = Mul( Mul( Weathered( l.Sun, l.Grey, l.Gloom ), l.Grade ), l.SunIntensity * cloudDim * veil );
		var ambient = Mul( Mul( Weathered( l.Ambient, l.Grey * 0.7f, l.Gloom * 0.5f ), l.Grade ), 1f + (0.5f * (1f - veil)) );
		Daylight = Math.Clamp( ((0.45f * ((0.3f * sunLight.r) + (0.59f * sunLight.g) + (0.11f * sunLight.b))) + ((0.3f * ambient.r) + (0.59f * ambient.g) + (0.11f * ambient.b))) / 1.2f, 0f, 1f );

		// A lightning flash lifts the sky and the ambient light towards a cold white for a moment (scaled by the caller for Reduce motion).
		var flash = new Color( 0.62f, 0.68f, 0.9f ) * (_flash * 1.2f);
		var sunRotation = Rotation.From( l.Elevation, TimeOfDayResource.LightYaw( l.Azimuth ), 0 );
		var sunDirection = sunRotation.Backward;
		if ( Scene.GetAllComponents<DirectionalLight>().FirstOrDefault() is { } sun )
		{
			sun.WorldRotation = sunRotation;
			sun.LightColor = sunLight;
			sun.SkyColor = new Color( ambient.r + flash.r, ambient.g + flash.g, ambient.b + flash.b, 1f );
		}

		if ( Scene.GetAllComponents<SkyBox2D>().FirstOrDefault() is { } sky )
		{
			var tint = Mul( Mul( Weathered( l.Sky, l.Grey, l.Gloom ), l.Grade ), 1f - (0.3f * l.Cloud) );
			sky.Tint = new Color( tint.r + (flash.r * 1.4f), tint.g + (flash.g * 1.4f), tint.b + (flash.b * 1.4f), 1f );
		}

		_fog = _fog.IsValid() ? _fog : Scene.GetAllComponents<Fog>().FirstOrDefault();
		if ( _fog is null )
		{
			var go = new GameObject( true, "Conditions Fog" ) { Parent = GameObject };
			_fog = go.AddComponent<Fog>();
		}

		_fog.Color = Mul( Weathered( l.Fog, l.Grey, l.Gloom * 0.8f ), l.Grade );
		HazeColor = _fog.Color;
		_fog.StartDistance = 40000f - (33000f * l.Haze);
		_fog.AttenuationDistance = 220000f - (200000f * l.Haze);
		_fog.MaximumOpacity = MathF.Min( 0.95f, 0.5f + (0.85f * l.Haze) );

		if ( water is not null )
		{
			water.Waves = l.WaveHeight > 0.5f;
			water.WaveHeight = l.WaveHeight;
			water.WaveLength = l.WaveLength;
			water.WaveWidth = l.WaveWidth;
			water.WaveSteepness = l.WaveSteepness;
			water.WaveDirection = l.WaveDirection;
			water.WaveSpeed = l.WaveSpeed;
			if ( firstWater )
			{
				water.WaveTimeOffset = _clockOffset;
			}

			SeaConditions = new OceanSurface.Conditions
			{
				WindSpeed = l.SeaWind,
				WindDirection = l.WindDirection,
				FoamAmount = l.Foam,
				CrestFoamCut = l.CrestFoamCut,
				Grey = l.Grey,
				TowardsSun = sunDirection,
				SunLight = sunLight,
				CrossSea = l.CrossSea,
				SkyLight = ambient,
				WaveHeight = l.WaveHeight,
			};
			OceanSurface.Apply( water, SeaConditions );
		}
	}

	private WaterBody _lastWater;
}
