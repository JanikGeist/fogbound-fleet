namespace Schiffe.Data;

/// <summary>
/// A weather preset as a data asset (<c>.weather</c>, ADR-0009): the sea state (wave settings of the engine ocean), clouds and
/// haze, wind, foam and the ambience id. Presentation only; Core never reads it. A new preset is a new asset.
/// </summary>
[AssetType( Name = "Weather", Extension = "weather", Category = "Schiffe", Flags = AssetTypeFlags.NoEmbedding )]
public sealed class WeatherResource : GameResource
{
	/// <summary>Stable id, e.g. "clear".</summary>
	[Property]
	public string Id { get; set; } = "";

	/// <summary>Localization token of the display name, e.g. <c>menu.weather.clear</c>.</summary>
	[Property]
	public string NameToken { get; set; } = "";

	/// <summary>Wave height in world units (inches): calm 18, a fresh breeze 150, a storm 380 (ADR-0023 retune).</summary>
	[Property, Range( 0, 500, false )]
	public float WaveHeight { get; set; } = 60f;

	/// <summary>Distance between wave crests.</summary>
	[Property, Range( 500, 12000, false )]
	public float WaveLength { get; set; } = 4200f;

	/// <summary>Width of the wave fronts.</summary>
	[Property, Range( 500, 12000, false )]
	public float WaveWidth { get; set; } = 3200f;

	/// <summary>Wave steepness, 0 (smooth) to 1.</summary>
	[Property, Range( 0, 1, false )]
	public float WaveSteepness { get; set; } = 0.45f;

	/// <summary>Direction the swell travels, in degrees.</summary>
	[Property]
	public float WaveDirection { get; set; } = 30f;

	/// <summary>Swell speed multiplier (1 = real deep-water speed for the wave length).</summary>
	[Property, Range( 0, 4, false )]
	public float WaveSpeed { get; set; } = 1f;

	/// <summary>
	/// Height of the cross seas relative to the swell, 0 (one swell direction) to 1: wave trains from two other headings that drift
	/// through and meet the swell now and then (ADR-0023).
	/// </summary>
	[Property, Range( 0, 1.5f, false )]
	public float CrossSea { get; set; } = 0.45f;

	/// <summary>Cloud cover 0 (clear) to 1 (overcast): dims sun and sky.</summary>
	[Property, Range( 0, 1, false )]
	public float CloudCover { get; set; }

	/// <summary>Distance haze 0 (none) to 1 (thick).</summary>
	[Property, Range( 0, 1, false )]
	public float Haze { get; set; } = 0.3f;

	/// <summary>Wind direction in degrees (drives spray and later rain and flags).</summary>
	[Property]
	public float WindDirection { get; set; } = 30f;

	/// <summary>Wind strength in metres per second.</summary>
	[Property, Range( 0, 40, false )]
	public float WindSpeed { get; set; } = 5f;

	/// <summary>
	/// Wind (m/s) the open sea looks blown by: whitecaps, foam streaks, chop and drift. 0 = <see cref="WindSpeed"/>. Every weather has the
	/// Storm's sea (ADR-0031), while <see cref="WindSpeed"/> still sets the rain's lean, the spray and the sound of the wind.
	/// </summary>
	[Property, Range( 0, 40, false )]
	public float SeaWind { get; set; }

	/// <summary>
	/// Less foam on the wave crests, 0 (as <see cref="SeaWind"/> gives) to 1 (hardly any crest breaks). Lowering the sea wind does not do
	/// this: crests break more readily in a lighter wind (<c>OceanSurface</c>), so the caps grow at first.
	/// </summary>
	[Property, Range( 0, 1 )]
	public float CrestFoamCut { get; set; }

	/// <summary>How strong the hull foam is, 0.4 (thin collar) to 1.4 (broken spray); PoC F16.</summary>
	[Property, Range( 0, 1.5f, false )]
	public float FoamAmount { get; set; } = 0.9f;

	/// <summary>Rain strength 0 (dry) to 1 (downpour): rain over the whole view, drops on the lens and the rain ambience bed (M6).</summary>
	[Property, Range( 0, 1, false )]
	public float RainAmount { get; set; }

	/// <summary>Lightning strikes per minute (0 = none): a flash of the sky with a thunder roll after a delay (M6). Reduce motion tames the flash.</summary>
	[Property, Range( 0, 8, false )]
	public float LightningPerMinute { get; set; }

	/// <summary>How much the light, sky and fog colours are pulled towards grey, 0 (the time of day's own colours) to 1 (monochrome): Overcast and Storm (M6).</summary>
	[Property, Range( 0, 1, false )]
	public float Grey { get; set; }

	/// <summary>Extra darkening of sun, sky and fog, 0 to 1: the dark clouds of Rain and Storm (M6).</summary>
	[Property, Range( 0, 1, false )]
	public float Gloom { get; set; }

	/// <summary>
	/// How dark the shadow of a cloud on the sea is, 0 (none) to 1: soft shadows drift with the wind over the whole view, their share of the
	/// sea set by <see cref="CloudCover"/>; under a nearly closed deck the gaps read as sun breaking through (weather screen pass).
	/// </summary>
	[Property, Range( 0, 1, false )]
	public float CloudShadow { get; set; }

	/// <summary>Low cloud (scud) drifting between the camera and the sea, 0 (none) to 1 (torn banks over much of the view).</summary>
	[Property, Range( 0, 1, false )]
	public float LowCloud { get; set; }

	/// <summary>Id of the ambience bed (audio spike, M3); empty uses the default sea ambience.</summary>
	[Property]
	public string AmbienceId { get; set; } = "";
}
