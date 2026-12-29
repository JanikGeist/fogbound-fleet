#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>What happens at a point of a sinking.</summary>
public enum SinkBeat
{
	/// <summary>A secondary explosion somewhere along the hull.</summary>
	Secondary,

	/// <summary>Metal groaning as the hull gives way.</summary>
	Groan,

	/// <summary>A steam burst.</summary>
	Steam,

	/// <summary>The last air boiling up as the ship goes under.</summary>
	Gurgle,
}

/// <summary>One beat of a sinking.</summary>
/// <param name="At">Seconds after the impact.</param>
/// <param name="Beat">What happens.</param>
public readonly record struct SinkEvent( float At, SinkBeat Beat );

/// <summary>
/// Beat lengths of a <see cref="ShotSequence"/> per cinematics setting, and the hard timeouts
/// (architecture §5.4). Engine-free so the budget is unit tested: a Full shot stays within the GDD's ≤ 2.5 s.
/// </summary>
public static class ShotTiming
{
	/// <summary>Hard timeout of a shot sequence in seconds.</summary>
	public const float Timeout = 3f;

	/// <summary>Hard timeout of a sequence that sinks a ship.</summary>
	public const float SinkingTimeout = 8f;

	/// <summary>Muzzle flash before the shell leaves.</summary>
	public static float Fire( CinematicsMode mode ) => 0.15f * Scale( mode );

	/// <summary>Flight time for a shell over <paramref name="distance"/> world units.</summary>
	public static float Flight( CinematicsMode mode, float distance )
	{
		// ~1.1 s across the gap between the zones, at most 1.6 s from the far corners.
		var full = Math.Clamp( 0.6f + (distance / 60000f), 0.6f, 1.6f );
		return full * Scale( mode );
	}

	/// <summary>A coastal battery turns its turret before its shot.</summary>
	public static float BatteryAim( CinematicsMode mode ) => 1.1f * Scale( mode );

	/// <summary>From one shot of a coastal battery to the next: the gun is seen to recoil, then the turret turns again.</summary>
	public static float BatteryPace( CinematicsMode mode ) => BatteryAim( mode ) + (0.3f * Scale( mode ));

	/// <summary>Impact flash before the marker settles.</summary>
	public static float Impact( CinematicsMode mode ) => 0.35f * Scale( mode );

	/// <summary>Extra hold when a ship sinks, after the impact beat: the reveal, the list and the final plunge (GDD §6.2: about 4 to 6 s with the shot).</summary>
	public static float Sinking( CinematicsMode mode ) => 4f * Scale( mode );

	/// <summary>Seconds from the impact until the ship is gone: the impact beat plus the sinking hold.</summary>
	public static float SinkSequence( CinematicsMode mode ) => Impact( mode ) + Sinking( mode );

	/// <summary>
	/// The beats inside a sinking, in seconds after the impact, ordered. One list drives both the picture (secondary explosions,
	/// steam, the final boil of air) and the sound, so they cannot drift apart. Empty with cinematics Off.
	/// </summary>
	public static IReadOnlyList<SinkEvent> SinkEvents( CinematicsMode mode )
	{
		var k = Scale( mode );
		if ( k <= 0f )
		{
			return Array.Empty<SinkEvent>();
		}

		var end = SinkSequence( mode );
		return new[]
		{
			new SinkEvent( 0.40f * k, SinkBeat.Secondary ),
			new SinkEvent( 0.60f * k, SinkBeat.Groan ),
			new SinkEvent( 1.00f * k, SinkBeat.Secondary ),
			new SinkEvent( 1.20f * k, SinkBeat.Steam ),
			new SinkEvent( 1.70f * k, SinkBeat.Secondary ),
			new SinkEvent( end * 0.88f, SinkBeat.Gurgle ),
		};
	}

	/// <summary>Time factor of a setting: Full 1, Short 0.45, Off 0.</summary>
	public static float Scale( CinematicsMode mode ) => mode switch
	{
		CinematicsMode.Full => 1f,
		CinematicsMode.Short => 0.45f,
		_ => 0f,
	};

	/// <summary>Total length of one shot in seconds (without the sinking hold unless <paramref name="sinks"/>).</summary>
	public static float Total( CinematicsMode mode, float distance, bool sinks )
	{
		return Fire( mode ) + Flight( mode, distance ) + Impact( mode ) + (sinks ? Sinking( mode ) : 0f);
	}
}
