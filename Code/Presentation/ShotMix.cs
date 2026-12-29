#nullable enable

using System;
using System.Collections.Generic;

namespace Schiffe.Presentation;

/// <summary>Who a sound belongs to. Loudness follows the role, not the distance to the camera (audio direction §2.4).</summary>
public enum ShotRole
{
	/// <summary>The player's own shell: fired from a ship on the player's side, landing in the enemy waters.</summary>
	Outgoing,

	/// <summary>The enemy's shell: out of the fog, landing among the player's ships.</summary>
	Incoming,
}

/// <summary>The beats of a shot a sound can belong to.</summary>
public enum ShotBeat
{
	/// <summary>Muzzle blast.</summary>
	Fire,

	/// <summary>Shell rush.</summary>
	Flight,

	/// <summary>Water thump of a miss.</summary>
	Miss,

	/// <summary>Explosion of a hit.</summary>
	Hit,

	/// <summary>Explosions and groans of a sinking.</summary>
	Sunk,
}

/// <summary>The gun voice of a muzzle blast, by the firing ship's class (sound list: fire small, medium, large, AA).</summary>
public enum GunSize
{
	/// <summary>Destroyer, submarine.</summary>
	Small,

	/// <summary>Cruiser, and any ship whose class is not known (the enemy's hidden ships).</summary>
	Medium,

	/// <summary>Battleship.</summary>
	Large,

	/// <summary>Carrier: anti-aircraft bursts.</summary>
	AntiAir,
}

/// <summary>
/// Loudness by role (audio direction §2.4, §8): a table instead of distance falloff, because the listener sits high above both
/// zones and real physics would make every shot quiet and late. Own fire is a firm 1; the enemy's muzzle is far away behind its
/// fog and soft; the incoming shell is louder than the outgoing one (menace); results are loud in both zones so a shot is clear
/// by ear alone. Engine-free so the table is unit tested.
/// </summary>
public static class ShotMix
{
	/// <summary>Volume 0..1 of a beat for a role.</summary>
	public static float Volume( ShotRole role, ShotBeat beat ) => (role, beat) switch
	{
		(ShotRole.Outgoing, ShotBeat.Fire ) => 1.0f,
		(ShotRole.Incoming, ShotBeat.Fire ) => 0.40f,
		(ShotRole.Outgoing, ShotBeat.Flight ) => 0.65f,
		(ShotRole.Incoming, ShotBeat.Flight ) => 0.95f,
		(_, ShotBeat.Miss ) => 0.85f,
		(_, ShotBeat.Hit ) => 1.0f,
		(_, ShotBeat.Sunk ) => 1.0f,
		_ => 0.8f,
	};

	/// <summary>The gun voice for a ship class key (<c>ShipModels.ClassOf</c>); unknown or null gives <see cref="GunSize.Medium"/>.</summary>
	public static GunSize GunFor( string? classKey ) => classKey switch
	{
		"destroyer" or "submarine" or "frigate" => GunSize.Small,
		"battleship" or "battlecruiser" => GunSize.Large,
		"carrier" => GunSize.AntiAir,
		_ => GunSize.Medium,
	};

	/// <summary>Length in seconds of every shell rush take (sound list: 1.70 s); the arrival is at the end of the file.</summary>
	public const float RushSeconds = 1.7f;

	/// <summary>
	/// Where in the shell rush to start so that it ends as the shell lands: the rush is 1.7 s but a flight lasts 0.3 to 1.6 s, and the
	/// pitch ramp (<see cref="FlightPitch"/>) plays the file a little faster than real time. 0 when the flight is long enough.
	/// </summary>
	public static float RushSeek( ShotRole role, float flightSeconds )
	{
		if ( flightSeconds <= 0f )
		{
			return 0f;
		}

		// Seconds of file consumed during the flight: the integral of the pitch ramp, start + 0.6/3 per second.
		var consumed = flightSeconds * (FlightPitchStart( role ) + 0.2f);
		return Math.Clamp( RushSeconds - consumed, 0f, RushSeconds - 0.1f );
	}

	/// <summary>True if a fire has at least two burning neighbours: it gets the large fire loop, a lone fire the small one.</summary>
	public static bool IsFireCluster( int burningNeighbours ) => burningNeighbours >= 2;

	/// <summary>Starting pitch of the shell rush: lower for an incoming shell, so it sounds heavier.</summary>
	public static float FlightPitchStart( ShotRole role ) => role == ShotRole.Incoming ? 0.7f : 0.85f;

	/// <summary>Pitch of the shell rush at <paramref name="t"/> (0..1 of the flight): rises as the shell nears its target (authored, no Doppler).</summary>
	public static float FlightPitch( ShotRole role, float t )
	{
		var x = Math.Clamp( t, 0f, 1f );
		return FlightPitchStart( role ) + (0.6f * x * x);
	}

	/// <summary>The order in which the surviving ships fire in one volley: a random permutation, so a salvo uses every ship once before one repeats.</summary>
	/// <param name="shipsAfloat">Number of surviving ships.</param>
	/// <param name="rng">Source of the shuffle. Cosmetic only: never the match seed.</param>
	/// <returns>Ship indices in firing order, empty without ships.</returns>
	public static IReadOnlyList<int> FiringOrder( int shipsAfloat, Random rng )
	{
		var order = new List<int>( shipsAfloat );
		for ( var i = 0; i < shipsAfloat; i++ )
		{
			order.Insert( rng.Next( i + 1 ), i );
		}

		return order;
	}

	/// <summary>Audible fire loops at once (audio direction §4).</summary>
	public const int MaxFireLoops = 6;

	/// <summary>The indices of the <paramref name="count"/> smallest distances, nearest first (which fire loops are audible).</summary>
	public static IReadOnlyList<int> Nearest( IReadOnlyList<float> distances, int count )
	{
		var order = new List<int>( distances.Count );
		for ( var i = 0; i < distances.Count; i++ )
		{
			order.Add( i );
		}

		order.Sort( ( a, b ) => distances[a].CompareTo( distances[b] ) );
		return order.Count > count ? order.GetRange( 0, Math.Max( 0, count ) ) : order;
	}
}

/// <summary>Levels of the ambience layers by weather (audio direction §3.1). Engine-free so it is unit tested.</summary>
public static class AmbienceMix
{
	/// <summary>Volume 0..0.8 of the wind loop for a wind speed in m/s: silent below 1, full around 20.</summary>
	public static float WindVolume( float windSpeed ) => windSpeed < 1f ? 0f : Math.Clamp( windSpeed / 25f, 0.05f, 0.8f );

	/// <summary>Seconds a sting waits before the next one is due, as a (min, max) range; <c>(0, 0)</c> means none at this wave height.</summary>
	public static (float Min, float Max) CrashInterval( float waveHeight )
	{
		var t = Math.Clamp( waveHeight / 130f, 0f, 1f );
		var min = 30f - (22f * t);
		return (min, min * 1.8f);
	}

	/// <summary>Volume 0.25..0.8 of a wave crash: a rough sea breaks louder.</summary>
	public static float CrashVolume( float waveHeight ) => 0.25f + (0.55f * Math.Clamp( waveHeight / 130f, 0f, 1f ));

	/// <summary>Seconds between wind gusts as a (min, max) range; <c>(0, 0)</c> (no gusts) below 3 m/s of wind.</summary>
	public static (float Min, float Max) GustInterval( float windSpeed )
	{
		if ( windSpeed < 3f )
		{
			return (0f, 0f);
		}

		var min = 40f - (30f * Math.Clamp( (windSpeed - 3f) / 21f, 0f, 1f ));
		return (min, min * 1.8f);
	}

	/// <summary>Volume 0.3..0.8 of a gust.</summary>
	public static float GustVolume( float windSpeed ) => 0.3f + (0.5f * Math.Clamp( (windSpeed - 3f) / 21f, 0f, 1f ));
}
