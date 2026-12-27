#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;

namespace Schiffe.Core.Orders;

/// <summary>
/// The one place that turns an order into cells. The aiming preview, the match, the AI and the online check all call it, so they
/// can't disagree. Pure: only the order, the strength of the ship and the map go in.
/// </summary>
public static class OrderPattern
{
	// Arms of the broadside in the order they are lost (last one first), per rotation. The first three always form a line.
	private static readonly (int X, int Y)[][] Arms =
	{
		new[] { (0, 0), (1, 0), (-1, 0), (0, -1), (0, 1) },
		new[] { (0, 0), (0, 1), (0, -1), (1, 0), (-1, 0) },
		new[] { (0, 0), (-1, 0), (1, 0), (0, 1), (0, -1) },
		new[] { (0, 0), (0, -1), (0, 1), (-1, 0), (1, 0) },
	};

	/// <summary>Cells the order covers at the given strength on an open map: 10 for a full air strike on a line of 10. For rapid fire the number of shots.</summary>
	public static int Size( OrderKind kind, int strength, int lineLength ) => strength <= 0 ? 0 : kind switch
	{
		OrderKind.AirStrike => Math.Max( FleetOrders.MinCells, DivideUp( lineLength * strength, 5 ) ),
		OrderKind.Broadside => Math.Max( FleetOrders.MinCells, strength + 1 ),
		OrderKind.SpotterPlane => 3 * strength,
		OrderKind.Torpedo => Math.Max( FleetOrders.MinCells, DivideUp( lineLength * strength, 3 ) ),
		OrderKind.RapidFire => Math.Max( FleetOrders.MinCells, 2 * strength ),
		_ => 0,
	};

	/// <summary>
	/// The water cells an order covers, in the order they are reached. Cells off the grid and on land are left out: bombs and shells on
	/// land are lost, and a torpedo ends its run at the shore. Already-shot cells are included.
	/// </summary>
	/// <param name="withLand">True to keep land cells: with emplacements they can be bombed, shelled and scanned. A torpedo never has any.</param>
	public static List<Coord> CellsOf( FleetOrder order, int strength, GridShape grid, bool withLand = false )
	{
		var cells = new List<Coord>();
		if ( strength <= 0 )
		{
			return cells;
		}

		var rotation = order.Rotation & 3;
		switch ( order.Kind )
		{
			case OrderKind.AirStrike:
			case OrderKind.Torpedo:
				var line = (rotation & 1) == 0 ? grid.Width : grid.Height;
				var n = Math.Min( line, Size( order.Kind, strength, line ) );
				for ( var i = 0; i < n; i++ )
				{
					var c = rotation switch
					{
						0 => new Coord( i, order.Aim.Y ),
						1 => new Coord( order.Aim.X, i ),
						2 => new Coord( grid.Width - 1 - i, order.Aim.Y ),
						_ => new Coord( order.Aim.X, grid.Height - 1 - i ),
					};
					if ( grid.IsWater( c ) || (withLand && order.Kind == OrderKind.AirStrike) )
					{
						cells.Add( c );
					}
					else if ( order.Kind == OrderKind.Torpedo )
					{
						break;
					}
				}

				break;

			case OrderKind.Broadside:
				var arms = Arms[rotation];
				for ( var i = 0; i < Math.Min( arms.Length, Size( order.Kind, strength, 0 ) ); i++ )
				{
					Add( cells, order.Aim.Offset( arms[i].X, arms[i].Y ), grid, withLand );
				}

				break;

			case OrderKind.SpotterPlane:
				var flat = (rotation & 1) == 0;
				var w = flat ? 3 : strength;
				var h = flat ? strength : 3;
				var x0 = Math.Clamp( order.Aim.X - (w / 2), 0, Math.Max( 0, grid.Width - w ) );
				var y0 = Math.Clamp( order.Aim.Y - (h / 2), 0, Math.Max( 0, grid.Height - h ) );
				for ( var y = 0; y < h; y++ )
				{
					for ( var x = 0; x < w; x++ )
					{
						Add( cells, new Coord( x0 + x, y0 + y ), grid, withLand );
					}
				}

				break;

			case OrderKind.RapidFire:
				cells.AddRange( order.Targets );
				break;
		}

		return cells;
	}

	/// <summary>The cells of an order that would still tell something: those of <see cref="CellsOf"/> that are not shot yet.</summary>
	public static List<Coord> OpenCells( FleetOrder order, int strength, TargetBoard board )
	{
		var cells = CellsOf( order, strength, board.Shape, board.HasEmplacements );
		cells.RemoveAll( c => !board.CanShell( c ) );
		return cells;
	}

	/// <summary>Shots a rapid fire has on this board (fewer when fewer cells are left).</summary>
	public static int RapidShots( int strength, TargetBoard board ) => Math.Min( Size( OrderKind.RapidFire, strength, 0 ), board.Count( CellState.Unknown ) );

	/// <summary>True if turning the order changes its cells (a full scan or cross looks the same in every rotation).</summary>
	public static bool CanRotate( OrderKind kind, int strength ) => kind switch
	{
		OrderKind.RapidFire => false,
		OrderKind.SpotterPlane => strength < 3,
		OrderKind.Broadside => strength < 4,
		_ => true,
	};

	private static void Add( List<Coord> cells, Coord c, GridShape grid, bool withLand )
	{
		if ( withLand ? grid.Contains( c ) : grid.IsWater( c ) )
		{
			cells.Add( c );
		}
	}

	private static int DivideUp( int a, int b ) => (a + b - 1) / b;
}
