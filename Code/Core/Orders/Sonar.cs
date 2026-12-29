#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;

namespace Schiffe.Core.Orders;

/// <summary>The answer to one ping, as both players know it.</summary>
/// <param name="Cell">Where it was sent.</param>
/// <param name="Distance">Cells to the nearest ship, diagonals counted as one; null when nothing was heard.</param>
/// <param name="Ring">The unshot cells at that distance it could hear: at least one held a ship. Empty when nothing was heard.</param>
public sealed record SonarEcho( Coord Cell, int? Distance, Coord[] Ring );

/// <summary>
/// The rules of the frigate's sonar. Pure, like <see cref="OrderPattern"/>: the match, the owner of the fleet and the AI all ask here.
/// </summary>
public static class Sonar
{
	/// <summary>How far a ping hears at a strength: the whole map undamaged, 5 cells after the first hit, 3 after the second.</summary>
	public static int RangeOf( int strength, GridShape grid ) => strength switch
	{
		>= 3 => Math.Max( grid.Width, grid.Height ) - 1,
		2 => 5,
		_ => 3,
	};

	/// <summary>
	/// True if a ping hears a cell: no island lies on the straight line between the middles of both cells. A line that only touches the corner of a
	/// land cell passes.
	/// </summary>
	public static bool Hears( GridShape grid, Coord from, Coord to )
	{
		// Doubled coordinates keep it in whole numbers: a cell's middle is odd, its corners are even.
		int ax = (2 * from.X) + 1, ay = (2 * from.Y) + 1, bx = (2 * to.X) + 1, by = (2 * to.Y) + 1;
		int dx = bx - ax, dy = by - ay;
		foreach ( var land in grid.LandCells )
		{
			int left = 2 * land.X, top = 2 * land.Y;
			if ( Math.Max( ax, bx ) <= left || Math.Min( ax, bx ) >= left + 2 || Math.Max( ay, by ) <= top || Math.Min( ay, by ) >= top + 2 )
			{
				continue;
			}

			// The line crosses the cell if it has corners on both sides.
			var min = int.MaxValue;
			var max = int.MinValue;
			for ( var i = 0; i < 4; i++ )
			{
				var side = (dx * (top + (i & 2) - ay)) - (dy * (left + ((i & 1) * 2) - ax));
				min = Math.Min( min, side );
				max = Math.Max( max, side );
			}

			if ( min < 0 && max > 0 )
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>The unshot water cells at exactly this distance from a ping that it hears.</summary>
	public static List<Coord> Ring( TargetBoard board, Coord ping, int distance )
	{
		var ring = new List<Coord>();
		for ( var y = ping.Y - distance; y <= ping.Y + distance; y++ )
		{
			// Only the rim of the square.
			var step = distance == 0 || Math.Abs( y - ping.Y ) == distance ? 1 : 2 * distance;
			for ( var x = ping.X - distance; x <= ping.X + distance; x += step )
			{
				var c = new Coord( x, y );
				if ( board.CanTarget( c ) && Hears( board.Shape, ping, c ) )
				{
					ring.Add( c );
				}
			}
		}

		return ring;
	}

	/// <summary>True if a frigate of this strength may ping these cells: the right number of them, all different and in water. They may have been shot.</summary>
	public static bool IsValid( GridShape grid, int strength, Coord[] pings )
	{
		if ( pings.Length != OrderPattern.Size( OrderKind.Sonar, strength, 0 ) )
		{
			return false;
		}

		for ( var i = 0; i < pings.Length; i++ )
		{
			if ( !grid.IsWater( pings[i] ) || Array.IndexOf( pings, pings[i] ) != i )
			{
				return false;
			}
		}

		return true;
	}
}
