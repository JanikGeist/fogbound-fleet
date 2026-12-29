#nullable enable

using System;
using Schiffe.Core.Orders;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// When the parts of a fleet order happen on screen (GDD §4.4): launch, run along the cells, last impact. Engine-free, so the budget is
/// unit tested: every order stays within its <see cref="Budget"/> in Full, a sinking adds its usual hold.
/// </summary>
public static class OrderTiming
{
	/// <summary>
	/// The longest an order may take in Full, without a sinking. Aircraft and the torpedo get more: they start at their ship and go
	/// all the way at a believable speed (the player can skip it like any shot).
	/// </summary>
	public static float Budget( OrderKind kind ) => kind is OrderKind.AirStrike or OrderKind.SpotterPlane ? 6.5f : kind == OrderKind.Torpedo ? 5.5f : 3f;

	/// <summary>Hard timeout of an order that sinks nothing (a sinking uses <see cref="ShotTiming.SinkingTimeout"/> on top of the run).</summary>
	public static float Timeout( OrderKind kind ) => Budget( kind ) + 1f;

	/// <summary>Cells a plane flies outside the grid before its run reaches the first cell.</summary>
	public const float PlaneLeadIn = 2.5f;

	/// <summary>Cells a torpedo runs outside the grid before the first cell.</summary>
	public const float TorpedoLeadIn = 1f;

	/// <summary>Cells per second of a bombing run in Full.</summary>
	public const float PlaneSpeed = 6.5f;

	/// <summary>Cells per second of a torpedo in Full.</summary>
	public const float TorpedoSpeed = 7.5f;

	/// <summary>The longest a torpedo may take from its tube to the edge of the grid, in Full. From nearby it is quicker.</summary>
	public const float TorpedoTransit = 3.4f;

	/// <summary>Seconds a bomb falls.</summary>
	public static float BombFall( CinematicsMode mode ) => 0.6f * ShotTiming.Scale( mode );

	/// <summary>Seconds from the order to the start of its run: the planes take off, climb out and turn in, the torpedo runs to the edge (at the longest).</summary>
	public static float Launch( OrderKind kind, CinematicsMode mode ) => ShotTiming.Scale( mode ) * kind switch
	{
		OrderKind.AirStrike => 3.6f,
		OrderKind.SpotterPlane => 2.6f,
		OrderKind.Torpedo => TorpedoTransit,
		_ => 0f,
	};

	/// <summary>Seconds a spotter plane needs for its one lap around the scanned area; the count shows at the end.</summary>
	public static float Scan( CinematicsMode mode ) => 3.2f * ShotTiming.Scale( mode );

	/// <summary>Seconds from the ping of a sonar until its answer shows.</summary>
	public static float Listen( CinematicsMode mode ) => 1.4f * ShotTiming.Scale( mode );

	/// <summary>Seconds between two guns of a broadside, a rapid fire or a bracket, whose shells can be followed outwards.</summary>
	public static float Stagger( OrderKind kind, CinematicsMode mode ) => (kind switch { OrderKind.RapidFire => 0.25f, OrderKind.Bracket => 0.22f, _ => 0.1f }) * ShotTiming.Scale( mode );

	/// <summary>
	/// Seconds from the order until the cell <paramref name="index"/> cells from the edge is hit: a bomb lands or the torpedo gets there.
	/// Cells that belong to no line (broadside, rapid fire) use <see cref="Stagger"/> and the flight of a shell instead.
	/// </summary>
	public static float Arrival( OrderKind kind, int index, CinematicsMode mode )
	{
		var scale = ShotTiming.Scale( mode );
		return kind switch
		{
			OrderKind.AirStrike => Launch( kind, mode ) + (scale * (PlaneLeadIn + index + 0.5f) / PlaneSpeed),
			OrderKind.Torpedo => Launch( kind, mode ) + (scale * (TorpedoLeadIn + index + 0.5f) / TorpedoSpeed),
			_ => 0f,
		};
	}

	/// <summary>Total length of an order along a line of <paramref name="cells"/> cells, its last impact included.</summary>
	public static float Total( OrderKind kind, int cells, CinematicsMode mode ) => kind switch
	{
		OrderKind.AirStrike or OrderKind.Torpedo => Arrival( kind, Math.Max( 0, cells - 1 ), mode ) + ShotTiming.Impact( mode ),
		OrderKind.SpotterPlane => Launch( kind, mode ) + Scan( mode ) + ShotTiming.Impact( mode ),
		OrderKind.Sonar => Listen( mode ) + ShotTiming.Impact( mode ),
		_ => ShotTiming.Fire( mode ) + ShotTiming.Flight( mode, 60000f ) + (Stagger( kind, mode ) * Math.Max( 0, cells - 1 )) + ShotTiming.Impact( mode ),
	};
}
