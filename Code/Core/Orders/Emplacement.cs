#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;

namespace Schiffe.Core.Orders;

/// <summary>What a player can build to counter fleet orders (GDD §4.6): on an island, the mine and the decoy hulk in open water. The values are stored in records.</summary>
public enum EmplacementKind
{
	/// <summary>Shoots down air strikes and spotter planes near it.</summary>
	AntiAir = 0,

	/// <summary>Ends the run of a torpedo beside its island.</summary>
	TorpedoNet = 1,

	/// <summary>Makes an enemy order give away a smaller area, the destroyer's too.</summary>
	ListeningPost = 2,

	// 3 was the dummy, removed after 1.0.0 (ADR-0052). Don't use the number again.

	/// <summary>Lies in open water and goes off once, when a shot or torpedo hits its cell: the shooter waits longer for every order.</summary>
	Mine = 4,

	/// <summary>Silences its owner's next order that would give away an area: none is named, and the ship's later orders start as if it had not been given.</summary>
	JammingStation = 5,

	/// <summary>Answers a broadside near it: it fires <see cref="Emplacements.CoastalShots"/> shots of its own into the area the battleship gave away, before its owner's next turn.</summary>
	CoastalBattery = 6,

	/// <summary>Lies in open water. A spotter plane counts it as a ship cell; it never gives itself away, only a shot at its cell does.</summary>
	DecoyHulk = 7,
}

/// <summary>An emplacement and its cell: land, for a mine or a decoy hulk water.</summary>
public readonly record struct Emplacement( EmplacementKind Kind, Coord Cell );

/// <summary>What the enemy knows about an emplacement.</summary>
/// <param name="Cell">Its cell.</param>
/// <param name="Kind">What it is, or null after a scan: only acting or being destroyed tells.</param>
/// <param name="Destroyed">True once its cell was shelled; for a mine, once it went off.</param>
/// <param name="Reload">Turns of the enemy until it can act again; 0 when it is ready.</param>
public sealed record EmplacementSite( Coord Cell, EmplacementKind? Kind, bool Destroyed, int Reload )
{
	/// <summary>True if it could act against an order given now, as far as the enemy knows.</summary>
	public bool IsReady => !Destroyed && Reload == 0;
}

/// <summary>The rules of the emplacements. Pure, like <see cref="OrderPattern"/>: the match, the owner, the AI and the online check all ask here.</summary>
public static class Emplacements
{
	/// <summary>How many of <see cref="Choices"/> each player builds, all of different kinds and on different islands.</summary>
	public const int PerSide = 2;

	/// <summary>Turns a mine adds to the wait for every order of the seat that hit it.</summary>
	public const int MineDelay = 2;

	/// <summary>
	/// Turns the enemy can use after an emplacement has acted, before it acts again. Longer than the pause between orders, so it can be baited;
	/// longest for the listening post and the jamming station, which nearly every order sets off, and long for the coastal battery, which gives free shots.
	/// </summary>
	public static int ReloadOf( EmplacementKind kind ) => kind switch
	{
		EmplacementKind.ListeningPost or EmplacementKind.JammingStation => 12,
		EmplacementKind.CoastalBattery => 10,
		_ => 6,
	};

	/// <summary>Water cells a torpedo net reaches from its island in every direction, diagonals included.</summary>
	public const int NetRange = 2;

	/// <summary>Cells an anti-air battery reaches in every direction, diagonals included.</summary>
	public const int AntiAirRange = 2;

	/// <summary>Cells from a coastal battery in which a shell of a broadside sets it off, diagonals included.</summary>
	public const int CoastalRange = 2;

	/// <summary>Shots a coastal battery answers with.</summary>
	public const int CoastalShots = 2;

	/// <summary>The kinds a player chooses from, in menu order.</summary>
	public static EmplacementKind[] Choices => new[]
	{
		EmplacementKind.AntiAir, EmplacementKind.TorpedoNet, EmplacementKind.ListeningPost, EmplacementKind.JammingStation, EmplacementKind.CoastalBattery,
		EmplacementKind.Mine, EmplacementKind.DecoyHulk,
	};

	/// <summary>True for the kinds that lie in open water, where they are nobody's neighbour on an island.</summary>
	public static bool IsAfloat( EmplacementKind kind ) => kind is EmplacementKind.Mine or EmplacementKind.DecoyHulk;

	/// <summary>True if this kind goes on such a cell: a mine or decoy hulk in water, everything else on land.</summary>
	public static bool FitsTerrain( GridShape grid, EmplacementKind kind, Coord c ) => IsAfloat( kind ) ? grid.IsWater( c ) : grid.IsLand( c );

	/// <summary>True if the map has enough islands. Without them the match is played without emplacements.</summary>
	public static bool Fit( GridShape grid )
	{
		var islands = 0;
		foreach ( var n in Islands( grid ) )
		{
			islands = Math.Max( islands, n );
		}

		return islands >= PerSide;
	}

	/// <summary>Number of the island per cell index, from 1; 0 for water. Land cells that share an edge are one island.</summary>
	public static int[] Islands( GridShape grid )
	{
		var island = new int[grid.CellCount];
		var count = 0;
		var open = new Stack<Coord>();
		foreach ( var start in grid.LandCells )
		{
			if ( island[grid.IndexOf( start )] != 0 )
			{
				continue;
			}

			island[grid.IndexOf( start )] = ++count;
			open.Push( start );
			while ( open.Count > 0 )
			{
				foreach ( var n in grid.Neighbours4( open.Pop() ) )
				{
					if ( grid.IsLand( n ) && island[grid.IndexOf( n )] == 0 )
					{
						island[grid.IndexOf( n )] = count;
						open.Push( n );
					}
				}
			}
		}

		return island;
	}

	/// <summary>True if a player may build exactly these: two choices. Whether a ship lies on the cell of a mine or hulk is for the owner to check.</summary>
	public static bool IsValid( GridShape grid, IReadOnlyList<Emplacement> emplacements )
	{
		if ( emplacements.Count != PerSide )
		{
			return false;
		}

		var islands = Islands( grid );
		for ( var i = 0; i < emplacements.Count; i++ )
		{
			var e = emplacements[i];
			if ( !IsKnown( e.Kind ) || !FitsTerrain( grid, e.Kind, e.Cell ) )
			{
				return false;
			}

			for ( var j = 0; j < i; j++ )
			{
				if ( emplacements[j].Kind == e.Kind || emplacements[j].Cell == e.Cell || SameIsland( grid, islands, emplacements[j].Cell, e.Cell ) )
				{
					return false;
				}
			}
		}

		return true;
	}

	/// <summary>True if two cells are land of one island. <paramref name="islands"/> comes from <see cref="Islands"/>.</summary>
	public static bool SameIsland( GridShape grid, int[] islands, Coord a, Coord b ) => grid.IsLand( a ) && islands[grid.IndexOf( a )] == islands[grid.IndexOf( b )];

	/// <summary>True for a value of the enum.</summary>
	public static bool IsKnown( EmplacementKind kind ) => Array.IndexOf( Choices, kind ) >= 0;

	/// <summary>True if a shell on <paramref name="c"/> sets off a coastal battery on <paramref name="battery"/>.</summary>
	public static bool InCoastalRange( Coord battery, Coord c ) => Math.Max( Math.Abs( battery.X - c.X ), Math.Abs( battery.Y - c.Y ) ) <= CoastalRange;

	/// <summary>True if an anti-air battery on <paramref name="battery"/> reaches a cell.</summary>
	public static bool InAntiAirRange( Coord battery, Coord c ) => Math.Max( Math.Abs( battery.X - c.X ), Math.Abs( battery.Y - c.Y ) ) <= AntiAirRange;

	/// <summary>
	/// True if a net on <paramref name="net"/> covers a cell: the rectangle around its island, <see cref="NetRange"/> wider on every side.
	/// Not the distance to the nearest land cell, which would cut a corner off at an L-shaped island.
	/// </summary>
	public static bool InNet( GridShape grid, int[] islands, Coord net, Coord c )
	{
		int left = net.X, right = net.X, top = net.Y, bottom = net.Y;
		foreach ( var land in grid.LandCells )
		{
			if ( islands[grid.IndexOf( land )] == islands[grid.IndexOf( net )] )
			{
				left = Math.Min( left, land.X );
				right = Math.Max( right, land.X );
				top = Math.Min( top, land.Y );
				bottom = Math.Max( bottom, land.Y );
			}
		}

		return c.X >= left - NetRange && c.X <= right + NetRange && c.Y >= top - NetRange && c.Y <= bottom + NetRange;
	}

	/// <summary>
	/// How many cells of the pattern are left when an emplacement acts against the order. <paramref name="cells"/> is the whole pattern with land
	/// (<see cref="OrderPattern.CellsOf"/>). An emplacement that changes nothing doesn't act, so the same number means it stays silent.
	/// Planes always drop <see cref="FleetOrders.MinCells"/> bombs, a torpedo still reaches the first cell of the net, a scan is lost.
	/// </summary>
	public static int CellsLeft( EmplacementKind emplacement, Coord cell, OrderKind order, IReadOnlyList<Coord> cells, GridShape grid )
	{
		var all = cells.Count;
		switch (emplacement, order)
		{
			case (EmplacementKind.AntiAir, OrderKind.SpotterPlane ):
				for ( var i = 0; i < all; i++ )
				{
					if ( InAntiAirRange( cell, cells[i] ) )
					{
						return 0;
					}
				}

				return all;
			case (EmplacementKind.AntiAir, OrderKind.AirStrike ):
				for ( var i = 0; i < all; i++ )
				{
					if ( InAntiAirRange( cell, cells[i] ) )
					{
						return Math.Min( all, Math.Max( FleetOrders.MinCells, i ) );
					}
				}

				return all;
			case (EmplacementKind.TorpedoNet, OrderKind.Torpedo ):
				var islands = Islands( grid );
				for ( var i = 0; i < all; i++ )
				{
					if ( InNet( grid, islands, cell, cells[i] ) )
					{
						return i + 1;
					}
				}

				return all;
			default:
				return all;
		}
	}
}
