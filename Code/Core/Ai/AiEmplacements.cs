#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Ai;

/// <summary>Emplacements for the AI seat, and for a player who lets the game choose: random kinds on random islands, mine and decoy hulk anywhere in open water.</summary>
public static class AiEmplacements
{
	/// <summary>Picks a legal set, or none if the match is played without emplacements.</summary>
	public static IReadOnlyList<Emplacement> Place( GridShape grid, RuleSet rules, Func<Coord, bool> hasShip, DeterministicRng rng )
	{
		return rules.Emplacements && Emplacements.Fit( grid ) ? Place( grid, hasShip, rng ) : Array.Empty<Emplacement>();
	}

	/// <summary>Picks a legal set on a map with enough islands, from all kinds or only <paramref name="choices"/>.</summary>
	public static IReadOnlyList<Emplacement> Place( GridShape grid, Func<Coord, bool> hasShip, DeterministicRng rng, IReadOnlyList<EmplacementKind>? choices = null )
	{
		var kinds = new List<EmplacementKind>( choices ?? Emplacements.Choices );
		while ( kinds.Count > Emplacements.PerSide )
		{
			kinds.RemoveAt( rng.NextInt( kinds.Count ) );
		}

		return Place( grid, kinds, hasShip, rng );
	}

	/// <summary>Puts the chosen kinds on random cells of different islands, mine and hulk on water without a ship. The map must have enough islands.</summary>
	public static IReadOnlyList<Emplacement> Place( GridShape grid, IReadOnlyList<EmplacementKind> kinds, Func<Coord, bool> hasShip, DeterministicRng rng )
	{
		var islands = Emplacements.Islands( grid );
		var free = new List<Coord>( grid.LandCells );
		var list = new List<Emplacement>();
		foreach ( var kind in kinds )
		{
			if ( Emplacements.IsAfloat( kind ) )
			{
				var water = new List<Coord>();
				foreach ( var c in grid.AllCells )
				{
					if ( grid.IsWater( c ) && !hasShip( c ) && !list.Exists( e => e.Cell == c ) )
					{
						water.Add( c );
					}
				}

				list.Add( new Emplacement( kind, water[rng.NextInt( water.Count )] ) );
				continue;
			}

			var cell = free[rng.NextInt( free.Count )];
			list.Add( new Emplacement( kind, cell ) );
			free.RemoveAll( c => islands[grid.IndexOf( c )] == islands[grid.IndexOf( cell )] );
		}

		return list;
	}
}
