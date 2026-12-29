#nullable enable

using System;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Orders;

/// <summary>The special orders of the Fleet Orders mode (GDD §4.4), one per ship class. The values are stored in records and sent online.</summary>
public enum OrderKind
{
	/// <summary>Carrier: bombs a row or column from an edge.</summary>
	AirStrike = 0,

	/// <summary>Battleship: a cross of shells.</summary>
	Broadside = 1,

	/// <summary>Cruiser: counts the ship cells in an area; the turn's shot follows.</summary>
	SpotterPlane = 2,

	/// <summary>Submarine: runs along a row or column and stops at the first hit.</summary>
	Torpedo = 3,

	/// <summary>Destroyer: several free shots.</summary>
	RapidFire = 4,

	/// <summary>Battlecruiser: shells walk outwards from a cell on both sides until they miss.</summary>
	Bracket = 5,

	/// <summary>Frigate: says how far away the nearest ship is from the pinged cell. It takes the turn's shot.</summary>
	Sonar = 6,
}

/// <summary>
/// An order as the player gives it. <paramref name="Aim"/> and <paramref name="Rotation"/> place the pattern of every order except
/// <see cref="OrderKind.RapidFire"/> and <see cref="OrderKind.Sonar"/>, which name their cells in <paramref name="Targets"/>.
/// </summary>
/// <param name="Kind">Which order.</param>
/// <param name="Aim">The aimed cell. For air strike and torpedo only its row (or column) counts.</param>
/// <param name="Rotation">0–3. For air strike and torpedo the edge it comes from: west, north, east, south.</param>
/// <param name="Targets">Cells of a rapid fire in firing order or of a sonar, otherwise empty.</param>
public sealed record FleetOrder( OrderKind Kind, Coord Aim, int Rotation, Coord[] Targets )
{
	/// <summary>An aimed order (everything but rapid fire and sonar).</summary>
	public static FleetOrder Aimed( OrderKind kind, Coord aim, int rotation = 0 ) => new( kind, aim, rotation, Array.Empty<Coord>() );

	/// <summary>A rapid fire on the given cells.</summary>
	public static FleetOrder Rapid( params Coord[] targets ) => new( OrderKind.RapidFire, targets.Length > 0 ? targets[0] : default, 0, targets );

	/// <summary>A sonar order with pings at the given cells.</summary>
	public static FleetOrder Ping( params Coord[] targets ) => new( OrderKind.Sonar, targets.Length > 0 ? targets[0] : default, 0, targets );
}

/// <summary>An order a seat could give right now and how strong it would be.</summary>
/// <param name="Kind">Which order.</param>
/// <param name="Strength">Intact cells of the ship giving it (at least 1).</param>
public readonly record struct AvailableOrder( OrderKind Kind, int Strength );

/// <summary>An area scanned by a spotter plane, as both players know it.</summary>
/// <param name="Cells">The cells that were unshot when it was scanned.</param>
/// <param name="Count">Ship cells among them at that moment.</param>
public sealed record SpottedArea( Coord[] Cells, int Count );

/// <summary>What the scans say about an unshot cell.</summary>
public enum SpottedState
{
	/// <summary>Nothing certain.</summary>
	Unknown = 0,

	/// <summary>Certainly no ship: every ship cell of a scanned area has been hit.</summary>
	Empty = 1,

	/// <summary>Certainly a ship: an area has as many ship cells left as unshot cells.</summary>
	Ship = 2,
}

/// <summary>Fixed facts about the orders.</summary>
public static class FleetOrders
{
	/// <summary>All orders, those of ships only a chosen fleet has (<see cref="RuleSet.ChooseShips"/>) last.</summary>
	public static OrderKind[] All => new[]
	{
		OrderKind.AirStrike, OrderKind.Broadside, OrderKind.SpotterPlane, OrderKind.Torpedo, OrderKind.RapidFire, OrderKind.Bracket, OrderKind.Sonar,
	};

	/// <summary>The orders of the rule set's standard fleet, in the order of the order bar (keys 1 to 5).</summary>
	public static OrderKind[] Of( RuleSet rules ) => Array.FindAll( All, kind => rules.Fleet.Exists( e => e.Class.Id == ClassOf( kind ) ) );

	/// <summary>The orders these ships give, in their order.</summary>
	public static OrderKind[] Of( IEnumerable<ShipClassId> ships )
	{
		var kinds = new List<OrderKind>();
		foreach ( var ship in ships )
		{
			if ( OrderOf( ship ) is { } kind )
			{
				kinds.Add( kind );
			}
		}

		return kinds.ToArray();
	}

	/// <summary>The orders a fleet gives, in the order of its ships.</summary>
	public static OrderKind[] Of( Fleet fleet )
	{
		var ids = new List<ShipClassId>();
		foreach ( var ship in fleet.Ships )
		{
			ids.Add( ship.ClassId );
		}

		return Of( ids );
	}

	/// <summary>
	/// Turns a fleet has to play without any order after giving one. Nothing shortens it: without this pause five ships would take turns and
	/// orders would follow each other. Both players know it, like the cooldowns, from what they saw.
	/// </summary>
	public const int PauseTurns = 2;

	/// <summary>
	/// Turns until a ship can give its own order again; longer for the two strongest. Every enemy turn that hits the fleet takes one off, and
	/// losing a ship ends the cooldowns of all others.
	/// </summary>
	public static int CooldownOf( OrderKind kind ) => kind is OrderKind.AirStrike or OrderKind.RapidFire ? 12 : 8;

	/// <summary>No order but the sonar ever covers fewer cells than this (unless the grid ends or a bracket misses on both sides).</summary>
	public const int MinCells = 3;

	/// <summary>The class that gives an order.</summary>
	public static ShipClassId ClassOf( OrderKind kind ) => new( kind switch
	{
		OrderKind.AirStrike => "carrier",
		OrderKind.Broadside => "battleship",
		OrderKind.SpotterPlane => "cruiser",
		OrderKind.Torpedo => "submarine",
		OrderKind.RapidFire => "destroyer",
		OrderKind.Bracket => "battlecruiser",
		OrderKind.Sonar => "frigate",
		_ => throw new ArgumentOutOfRangeException( nameof( kind ) ),
	} );

	/// <summary>The order of a class, or null for a class without one.</summary>
	public static OrderKind? OrderOf( ShipClassId id )
	{
		foreach ( var kind in All )
		{
			if ( ClassOf( kind ) == id )
			{
				return kind;
			}
		}

		return null;
	}

	/// <summary>True if giving the order tells the enemy where the ship is (<see cref="Quarters"/>). Only the destroyer stays secret.</summary>
	public static bool RevealsQuarter( OrderKind kind ) => kind != OrderKind.RapidFire;

	/// <summary>True for a value of the enum (records and network input).</summary>
	public static bool IsKnown( OrderKind kind ) => kind is >= OrderKind.AirStrike and <= OrderKind.Sonar;
}

/// <summary>
/// Where a ship's middle cell is, as far as its orders gave it away. The first order names a quarter of the map (0 north-west, 1 north-east,
/// 2 south-west, 3 south-east), the second a half of that quarter, the third and later ones a half of that half. All of them are one number:
/// 0 to 3 are quarters, 4 to 11 halves and 12 to 27 the smallest areas.
/// </summary>
public static class Quarters
{
	/// <summary>How often an area is narrowed down: the quarter and two halvings.</summary>
	public const int MaxLevel = 3;

	/// <summary>Number of different areas; valid ones are below it.</summary>
	public const int Count = 28;

	/// <summary>1 for a quarter, 2 for a half of one, 3 for the smallest areas.</summary>
	public static int LevelOf( int area ) => area < 4 ? 1 : area < 12 ? 2 : 3;

	/// <summary>The level the next order of a ship gives away, from the area known so far (null = nothing yet).</summary>
	public static int NextLevel( int? known ) => known is { } area ? Math.Min( MaxLevel, LevelOf( area ) + 1 ) : 1;

	/// <summary>The area one level up that <paramref name="area"/> is a half of; a quarter is its own.</summary>
	public static int Parent( int area ) => LevelOf( area ) switch
	{
		1 => area,
		2 => (area - 4) % 4,
		_ => 4 + ((area - 12) % 8),
	};

	/// <summary>The area of a level that holds a cell.</summary>
	public static int Of( Coord c, GridShape grid, int level )
	{
		var area = Of( c, grid );
		for ( var l = 2; l <= level; l++ )
		{
			var first = Half( area, l, 0 );
			area = Contains( first, c, grid ) ? first : Half( area, l, 1 );
		}

		return area;
	}

	/// <summary>The area of a level that holds a ship's middle cell.</summary>
	public static int Of( ShipPlacement ship, GridShape grid, int level ) => Of( ship.Cells[ship.Length / 2], grid, level );

	/// <summary>True if a cell lies in an area.</summary>
	public static bool Contains( int area, Coord c, GridShape grid )
	{
		var (o, w, h) = Area( area, grid );
		return c.X >= o.X && c.X < o.X + w && c.Y >= o.Y && c.Y < o.Y + h;
	}

	// The halves of quarter q are 4 + q and 8 + q, those of half a are 12 + (a - 4) and 20 + (a - 4).
	private static int Half( int parent, int level, int second ) => level == 2 ? 4 + parent + (4 * second) : 12 + (parent - 4) + (8 * second);

	/// <summary>The quarter of a cell. On an odd-sized map the middle column and row belong to the west and north.</summary>
	public static int Of( Coord c, GridShape grid ) => (c.X >= (grid.Width + 1) / 2 ? 1 : 0) + (c.Y >= (grid.Height + 1) / 2 ? 2 : 0);

	/// <summary>The quarter of a ship: that of its middle cell (the third cell of a battleship).</summary>
	public static int Of( ShipPlacement ship, GridShape grid ) => Of( ship.Cells[ship.Length / 2], grid );

	/// <summary>First cell and size of an area. The longer side is halved, the bigger half is the western or northern one.</summary>
	public static (Coord Origin, int Width, int Height) Area( int area, GridShape grid )
	{
		if ( LevelOf( area ) is var level and > 1 )
		{
			var (o, pw, ph) = Area( Parent( area ), grid );
			var second = level == 2 ? area >= 8 : area >= 20;
			if ( pw >= ph )
			{
				var left = (pw + 1) / 2;
				return second ? (new Coord( o.X + left, o.Y ), pw - left, ph) : (o, left, ph);
			}

			var top = (ph + 1) / 2;
			return second ? (new Coord( o.X, o.Y + top ), pw, ph - top) : (o, pw, top);
		}

		var quarter = area;
		var w = (grid.Width + 1) / 2;
		var h = (grid.Height + 1) / 2;
		var east = (quarter & 1) != 0;
		var south = (quarter & 2) != 0;
		return (new Coord( east ? w : 0, south ? h : 0 ), east ? grid.Width - w : w, south ? grid.Height - h : h);
	}
}

/// <summary>What a ship class must look like to give its order.</summary>
public static class OrderRequirements
{
	/// <summary>Length the strength steps are made for.</summary>
	public static int LengthOf( OrderKind kind ) => kind switch
	{
		OrderKind.AirStrike => 5,
		OrderKind.Broadside => 4,
		OrderKind.SpotterPlane => 3,
		OrderKind.Torpedo => 3,
		OrderKind.Bracket => 4,
		OrderKind.Sonar => 3,
		_ => 2,
	};
}
