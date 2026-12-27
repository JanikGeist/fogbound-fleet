#nullable enable

using System;
using System.Collections.Generic;

namespace Schiffe.Core.Settings;

/// <summary>How much of the shot cinematic plays (GDD §6.2).</summary>
public enum CinematicsLevel
{
	/// <summary>The full shot beats, slow-motion sinking.</summary>
	Full = 0,

	/// <summary>Feedback within the 2.5 s budget.</summary>
	Short = 1,

	/// <summary>Markers only.</summary>
	Off = 2,
}

/// <summary>Where the two zones sit (GDD §9). Local to each player.</summary>
public enum BattlefieldLayout
{
	/// <summary>Own fleet left, enemy waters right.</summary>
	SideBySide = 0,

	/// <summary>Enemy waters beyond your fleet, toward the horizon.</summary>
	Stacked = 1,
}

/// <summary>Sea fog strength (GDD §13). The fog never carries information on its own.</summary>
public enum FogDensity
{
	/// <summary>Full sea fog.</summary>
	Full = 0,

	/// <summary>Light fog.</summary>
	Light = 1,
}

/// <summary>Colour-blind palette for hit, miss and sunk markers (GDD §13).</summary>
public enum ColourBlindPalette
{
	/// <summary>Default palette.</summary>
	Off = 0,

	/// <summary>Red-green, reduced red sensitivity.</summary>
	Protanopia = 1,

	/// <summary>Red-green, reduced green sensitivity.</summary>
	Deuteranopia = 2,

	/// <summary>Blue-yellow.</summary>
	Tritanopia = 3,
}

/// <summary>Dynamic range of the mix (GDD §13).</summary>
public enum DynamicRange
{
	/// <summary>Full range.</summary>
	Full = 0,

	/// <summary>Quieter peaks, for loud environments.</summary>
	Reduced = 1,
}

/// <summary>
/// The user's settings (GDD §9, §11, §13; architecture §8). A plain POCO: it stores what the user chose and holds
/// every value inside its documented range. Out-of-range input is clamped on assignment, a NaN falls back to the
/// default. The JSON layout lives in <see cref="SettingsSerializer"/>.
/// </summary>
public sealed class GameSettings
{
	/// <summary>Layout version this class represents. Files with an older version are migrated on load.</summary>
	public const int CurrentSettingsVersion = 2;

	/// <summary>Lowest accepted UI scale.</summary>
	public const float MinUiScale = 0.75f;

	/// <summary>Highest accepted UI scale.</summary>
	public const float MaxUiScale = 1.25f;

	/// <summary>Languages shipped at launch (GDD §14). Anything else falls back to <see cref="DefaultLanguage"/>.</summary>
	public static IReadOnlyList<string> SupportedLanguages { get; } = new[] { "en", "de" };

	/// <summary>Language used when the stored one is missing or unsupported.</summary>
	public const string DefaultLanguage = "en";

	private const float DefaultVolume = 0.8f;
	private float _masterVolume = 1f;
	private float _musicVolume = DefaultVolume;
	private float _voiceVolume = DefaultVolume;
	private float _effectsVolume = DefaultVolume;
	private float _uiVolume = DefaultVolume;
	private float _uiScale = 1f;
	private string _language = DefaultLanguage;

	/// <summary>Always <see cref="CurrentSettingsVersion"/>: the value written to disk.</summary>
	public int SettingsVersion { get; } = CurrentSettingsVersion;

	/// <summary>Master bus volume, 0 to 1.</summary>
	public float MasterVolume { get => _masterVolume; set => _masterVolume = ClampVolume( value, 1f ); }

	/// <summary>Music bus volume, 0 to 1.</summary>
	public float MusicVolume { get => _musicVolume; set => _musicVolume = ClampVolume( value, DefaultVolume ); }

	/// <summary>Voice bus volume (radio callouts), 0 to 1.</summary>
	public float VoiceVolume { get => _voiceVolume; set => _voiceVolume = ClampVolume( value, DefaultVolume ); }

	/// <summary>Effects bus volume (shots, impacts, the world), 0 to 1.</summary>
	public float EffectsVolume { get => _effectsVolume; set => _effectsVolume = ClampVolume( value, DefaultVolume ); }

	/// <summary>UI bus volume (placement and menu sounds), 0 to 1.</summary>
	public float UiVolume { get => _uiVolume; set => _uiVolume = ClampVolume( value, DefaultVolume ); }

	/// <summary>Mono output for single-speaker or single-sided headsets.</summary>
	public bool MonoAudio { get; set; }

	/// <summary>Dynamic range of the mix.</summary>
	public DynamicRange DynamicRange { get; set; } = DynamicRange.Full;

	/// <summary>Cinematics level.</summary>
	public CinematicsLevel Cinematics { get; set; } = CinematicsLevel.Full;

	/// <summary>The camera follows the player's own aircraft as they take off (Full cinematics only).</summary>
	public bool LaunchCamera { get; set; } = true;

	/// <summary>Battlefield layout.</summary>
	public BattlefieldLayout BattlefieldLayout { get; set; } = BattlefieldLayout.SideBySide;

	/// <summary>Luminous grid lines instead of the natural float lines.</summary>
	public bool HighContrastGrid { get; set; }

	/// <summary>Sea fog density.</summary>
	public FogDensity FogDensity { get; set; } = FogDensity.Full;

	/// <summary>Graphics quality preset (water reflections, anti-aliasing, shadows, fog sheets, particles).</summary>
	public GraphicsQuality GraphicsQuality { get; set; } = GraphicsQuality.Medium;

	/// <summary>No camera shake, shorter cinematics.</summary>
	public bool ReduceMotion { get; set; }

	/// <summary>Colour-blind palette.</summary>
	public ColourBlindPalette ColourBlindPalette { get; set; } = ColourBlindPalette.Off;

	/// <summary>UI scale, <see cref="MinUiScale"/> to <see cref="MaxUiScale"/>.</summary>
	public float UiScale { get => _uiScale; set => _uiScale = ClampScale( value ); }

	/// <summary>The daily challenges in the main menu show only their headline.</summary>
	public bool ChallengesMinimized { get; set; }

	/// <summary>Subtitles for all voice lines.</summary>
	public bool Subtitles { get; set; } = true;

	/// <summary>Captions for key sounds.</summary>
	public bool Captions { get; set; }

	/// <summary>Language code, one of <see cref="SupportedLanguages"/>.</summary>
	public string Language
	{
		get => _language;
		set => _language = ResolveLanguage( value );
	}

	/// <summary>
	/// The supported language for a system or s&amp;box language code (<c>de</c>, <c>de-DE</c>, <c>de_AT</c> → <c>de</c>);
	/// anything unsupported or empty gives <see cref="DefaultLanguage"/>. Used as the default before the player picks one.
	/// </summary>
	public static string LanguageFor( string? systemCode )
	{
		if ( string.IsNullOrWhiteSpace( systemCode ) )
		{
			return DefaultLanguage;
		}

		var code = systemCode.Trim();
		var cut = code.IndexOfAny( new[] { '-', '_' } );
		return ResolveLanguage( cut > 0 ? code[..cut] : code );
	}

	private static string ResolveLanguage( string? value )
	{
		foreach ( var language in SupportedLanguages )
		{
			if ( string.Equals( language, value, StringComparison.OrdinalIgnoreCase ) )
			{
				return language;
			}
		}

		return DefaultLanguage;
	}

	private static float ClampVolume( float value, float fallback ) => float.IsNaN( value ) ? fallback : Math.Clamp( value, 0f, 1f );

	private static float ClampScale( float value ) => float.IsNaN( value ) ? 1f : Math.Clamp( value, MinUiScale, MaxUiScale );
}
