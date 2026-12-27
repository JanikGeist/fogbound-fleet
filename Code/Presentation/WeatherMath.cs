#nullable enable

using System;
using Schiffe.Core.Util;

namespace Schiffe.Presentation;

/// <summary>
/// Engine-free maths of the weather effects (M6), unit tested: when lightning strikes (deterministic in the match seed), the
/// brightness curve of a flash (with a gentle variant for Reduce motion), how long the thunder takes, and the rain's lean and its wet lens.
/// </summary>
public static class WeatherMath
{
	/// <summary>The most a flash lifts the light when Reduce motion is on (the normal peak is 1).</summary>
	public const float ReducedPeak = 0.28f;

	/// <summary>World units (inches) in a metre: the wind is in m/s, the world in inches.</summary>
	public const float InchesPerMetre = 39.37f;

	/// <summary>
	/// Brightness 0..1 of a lightning flash <paramref name="age"/> seconds after the strike. Normal: a hard first flash (0.04 s up),
	/// a dip, a second flash at 0.14 s and a decay (0.6 s): at most two peaks inside 0.2 s, one strike per 6 s at the least, so never more than
	/// three flashes in any second. Reduce motion: one soft swell (0.4 s up, 1.2 s down), capped at <see cref="ReducedPeak"/>, no flicker.
	/// </summary>
	public static float Flash( float age, bool reduceMotion )
	{
		if ( age < 0f )
		{
			return 0f;
		}

		if ( reduceMotion )
		{
			var rise = age < 0.4f ? Smooth( age / 0.4f ) : 1f;
			var fall = age < 0.4f ? 1f : MathF.Exp( -(age - 0.4f) / 0.45f );
			return ReducedPeak * rise * fall;
		}

		if ( age < 0.04f )
		{
			return age / 0.04f;
		}

		if ( age < 0.11f )
		{
			return 1f - (0.75f * ((age - 0.04f) / 0.07f));
		}

		if ( age < 0.14f )
		{
			return 0.25f;
		}

		if ( age < 0.19f )
		{
			return 0.25f + (0.55f * ((age - 0.14f) / 0.05f));
		}

		return 0.8f * MathF.Exp( -(age - 0.19f) / 0.22f );
	}

	/// <summary>True once a flash is over (nothing visible left): the strike's light is done.</summary>
	public static bool FlashOver( float age, bool reduceMotion ) => age > (reduceMotion ? 2.6f : 1.4f);

	/// <summary>Seconds between a flash and its thunder for a strike <paramref name="distance01"/> away (0 overhead, 1 far): 0.8 to 4.5 s.</summary>
	public static float ThunderDelay( float distance01 ) => 0.8f + (3.7f * Math.Clamp( distance01, 0f, 1f ));

	/// <summary>Thunder volume 0..1 for a strike that far away: a far one is quieter.</summary>
	public static float ThunderVolume( float distance01 ) => 1f - (0.55f * Math.Clamp( distance01, 0f, 1f ));

	/// <summary>
	/// How far the falling rain leans: world units sideways per unit of fall, for a wind of <paramref name="windSpeed"/> m/s
	/// (0.03 in a calm, 0.35 at most; Rain about 0.18, Storm about 0.33). Gusts vary it by place in the shader.
	/// </summary>
	public static float RainLean( float windSpeed ) => Math.Clamp( 0.03f + (windSpeed * 0.0125f), 0f, 0.35f );

	/// <summary>How much larger each step of the rain's layout is than the one before (<see cref="RainLayout"/>).</summary>
	public const float RainStep = 1.4f;

	/// <summary>
	/// The size of the rain's layout for a camera <paramref name="height"/> units above the sea: 1 for the view of one zone (24,000 up,
	/// 55 degrees), larger for wider views, so the drops on screen don't multiply as the view pulls out. Sizes come in fixed steps because
	/// a continuous one would slide the drops through the world; between two steps both are drawn, crossfading by Blend.
	/// </summary>
	public static (float Scale, float Next, float Blend) RainLayout( float height, float fovDegrees )
	{
		var size = MathF.Max( height, 1f ) / 24000f * MathF.Tan( fovDegrees * MathF.PI / 360f ) / MathF.Tan( 55f * MathF.PI / 360f );
		var level = Math.Clamp( MathF.Log( size ) / MathF.Log( RainStep ), -2f, 4f );
		var step = MathF.Floor( level );
		return (MathF.Pow( RainStep, step ), MathF.Pow( RainStep, step + 1f ), Smooth( (level - step - 0.3f) / 0.4f ));
	}

	/// <summary>
	/// The lens's wetness after <paramref name="dt"/> seconds: towards 0.35 + 0.65·rain while it rains (drops gather in about four seconds),
	/// towards 0 when it doesn't (they dry up over about fifteen).
	/// </summary>
	public static float LensWetness( float wetness, float rain, float dt )
	{
		var target = rain <= 0.01f ? 0f : 0.35f + (0.65f * Math.Clamp( rain, 0f, 1f ));
		var seconds = target > wetness ? 4f : 15f;
		return wetness + ((target - wetness) * (1f - MathF.Exp( -dt * 3f / seconds )));
	}

	/// <summary>Volume 0..0.7 of the rain bed for a rain strength.</summary>
	public static float RainVolume( float rain ) => rain <= 0.01f ? 0f : 0.15f + (0.55f * Math.Clamp( rain, 0f, 1f ));

	private static float Smooth( float t )
	{
		t = Math.Clamp( t, 0f, 1f );
		return t * t * (3f - (2f * t));
	}
}

/// <summary>
/// When lightning strikes: gaps drawn from the match seed, so the same match always has the same sequence of strikes and how far
/// away each is (peers share the schedule, though not the exact clock). Engine-free, unit tested.
/// </summary>
public sealed class LightningSchedule
{
	/// <summary>No two strikes closer than this (seconds), whatever the rate: a photosensitivity guard (never more than three flashes a second).</summary>
	public const float MinGap = 6f;

	private readonly DeterministicRng _rng;
	private float _countdown;

	/// <summary>Creates the schedule for a match seed.</summary>
	public LightningSchedule( ulong seed )
	{
		_rng = new DeterministicRng( seed, 0x11E7 );
		_countdown = -1f;
	}

	/// <summary>Strikes so far.</summary>
	public int Strikes { get; private set; }

	/// <summary>
	/// Advances by <paramref name="dt"/> seconds at <paramref name="perMinute"/> strikes a minute. Returns true when a strike starts now;
	/// <paramref name="distance01"/> then says how far away it was (0 overhead, 1 on the horizon).
	/// </summary>
	public bool Advance( float dt, float perMinute, out float distance01 )
	{
		distance01 = 0f;
		if ( perMinute <= 0.01f )
		{
			_countdown = -1f; // draws the next gap when the rate comes back
			return false;
		}

		if ( _countdown < 0f )
		{
			_countdown = NextGap( perMinute );
		}

		_countdown -= dt;
		if ( _countdown > 0f )
		{
			return false;
		}

		distance01 = (float)_rng.NextDouble();
		_countdown = NextGap( perMinute );
		Strikes++;
		return true;
	}

	private float NextGap( float perMinute )
	{
		var mean = 60f / perMinute;
		return Math.Max( MinGap, mean * (0.4f + (1.2f * (float)_rng.NextDouble())) );
	}
}
