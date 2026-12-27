namespace Schiffe.Data;

/// <summary>
/// A time of day as a data asset (<c>.tod</c>, ADR-0009): where the sun stands relative to the tactical camera, its colour,
/// the sky tint, the colour grade and the fog tints. Presentation only; Core never reads it. A new preset is a new asset.
/// </summary>
[AssetType( Name = "Time of Day", Extension = "tod", Category = "Schiffe", Flags = AssetTypeFlags.NoEmbedding )]
public sealed class TimeOfDayResource : GameResource
{
	/// <summary>The sun must stay at least this far off the camera axis in the stacked layout (PoC F23).</summary>
	public const float MinStackedAzimuth = 35f;

	/// <summary>Stable id, e.g. "golden_hour".</summary>
	[Property]
	public string Id { get; set; } = "";

	/// <summary>Localization token of the display name, e.g. <c>menu.time.golden_hour</c>.</summary>
	[Property]
	public string NameToken { get; set; } = "";

	/// <summary>Sun height above the horizon in degrees. Low (10 to 15°) keeps the glare beyond the zones (PoC F4).</summary>
	[Property, Range( 3, 85, false )]
	public float SunElevation { get; set; } = 15f;

	/// <summary>
	/// Where the sun stands off the tactical camera's axis in the side-by-side layout, in degrees: 0 is straight ahead,
	/// positive towards the camera's left.
	/// </summary>
	[Property, Range( -180, 180, false )]
	public float SunAzimuth { get; set; }

	/// <summary>Same for the stacked layout; its far zone lies on the camera axis, so the sun is at least <see cref="MinStackedAzimuth"/>° off it (F23).</summary>
	[Property, Range( -180, 180, false )]
	public float SunAzimuthStacked { get; set; } = -40f;

	/// <summary>Sun colour (before intensity).</summary>
	[Property]
	public Color SunColor { get; set; } = new( 1f, 0.96f, 0.9f );

	/// <summary>Sun brightness.</summary>
	[Property, Range( 0, 5, false )]
	public float SunIntensity { get; set; } = 2f;

	/// <summary>Light the sky adds to everything in shadow.</summary>
	[Property]
	public Color AmbientColor { get; set; } = new( 0.32f, 0.38f, 0.45f );

	/// <summary>Tint of the sky material.</summary>
	[Property]
	public Color SkyTint { get; set; } = Color.White;

	/// <summary>Colour grade: multiplied into sun, ambient and sky, so a preset can be warmed or cooled in one place.</summary>
	[Property]
	public Color Grade { get; set; } = Color.White;

	/// <summary>Colour of the distance fog.</summary>
	[Property]
	public Color FogTint { get; set; } = new( 0.70f, 0.80f, 0.90f );

	/// <summary>Low mist on the water, 0 to 1 (M6, Dawn): closes the gap between the weather's haze and a full fog by this share.</summary>
	[Property, Range( 0, 1, false )]
	public float Mist { get; set; }

	/// <summary>Colour of the sea fog over enemy waters (used from M3 part B).</summary>
	[Property]
	public Color SeaFogTint { get; set; } = new( 0.86f, 0.91f, 0.95f );

	/// <summary>Colour temperature of the screen grade in Kelvin as the engine reads it: 6500 is neutral, higher is warmer (golden hour), lower cooler. Contrast above 1 crushes the dark sea, keep it at 1.</summary>
	[Property, Range( 2500, 10000, false )]
	public float GradeTemperature { get; set; } = 6500f;

	/// <summary>Saturation of the screen grade (1 = unchanged).</summary>
	[Property, Range( 0, 2, false )]
	public float GradeSaturation { get; set; } = 1f;

	/// <summary>Contrast of the screen grade (1 = unchanged).</summary>
	[Property, Range( 0.5f, 1.5f, false )]
	public float GradeContrast { get; set; } = 1f;

	/// <summary>Darkening of the screen corners, 0 (none) to 1: it pulls the eye to the grid in the middle.</summary>
	[Property, Range( 0, 1, false )]
	public float GradeVignette { get; set; }

	/// <summary>Bloom strength relative to the scene's own (1 = unchanged): the low sun's glitter on the water.</summary>
	[Property, Range( 0, 2, false )]
	public float GradeBloom { get; set; } = 1f;

	/// <summary>The yaw of the light's travel direction for an azimuth: the light flows away from the sun.</summary>
	public static float LightYaw( float azimuth ) => 180f + azimuth;
}
