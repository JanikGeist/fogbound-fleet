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

	/// <summary>Cells the order covers at the given strength on an open map: 10 for a full air strike on a line of 10. For rapid fire and bracket the number of shots, for sonar the number of pings.</summary>
	public static int Size( OrderKind kind, int strength, int lineLength ) => strength <= 0 ? 0 : kind switch
	{
		OrderKind.AirStrike => Math.Max( FleetOrders.MinCells, DivideUp( lineLength * strength, 5 ) ),
		OrderKind.Broadside => Math.Max( FleetOrders.MinCells, strength + 1 ),
		OrderKind.SpotterPlane => 3 * strength,
		OrderKind.Torpedo => Math.Max( FleetOrders.MinCells, DivideUp( lineLength * strength, 3 ) ),
		OrderKind.RapidFire => Math.Max( FleetOrders.MinCells, 2 * strength ),
		OrderKind.Bracket => Math.Max( FleetOrders.MinCells, strength + 1 ),
		OrderKind.Sonar => 1,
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
			case OrderKind.Sonar:
				cells.AddRange( order.Targets );
				break;
		}

		return cells;
	}

	/// <summary>
	/// <see cref="CellsOf"/> for a match in progress. Only a bracket needs the board: it walks over cells that were hit, so its cells are those where a
	/// shell falls in any case. It has none if the aimed cell is known to be empty.
	/// </summary>
	public static List<Coord> CellsOn( FleetOrder order, int strength, TargetBoard board )
	{
		if ( order.Kind != OrderKind.Bracket )
		{
			return CellsOf( order, strength, board.Shape, board.HasEmplacements );
		}

		var cells = new List<Coord>();
		if ( strength <= 0 || !(board.CanShell( order.Aim ) || board.StateAt( order.Aim ) is CellState.Hit or CellState.Sunk) )
		{
			return cells;
		}

		var run = new BracketRun( order, strength );
		while ( run.Next( board ) is { } c )
		{
			cells.Add( c );
			run.Landed( ShotResult.Miss );
		}

		return cells;
	}

	/// <summary>
	/// Cells a bracket gets to only while its shells keep hitting, without those of <see cref="CellsOn"/>: on each side as far as it goes if the
	/// other side misses at once. For the aiming preview.
	/// </summary>
	public static List<Coord> BracketReach( FleetOrder order, int strength, TargetBoard board )
	{
		var certain = CellsOn( order, strength, board );
		var reach = new List<Coord>();
		if ( certain.Count == 0 )
		{
			return reach;
		}

		var forward = (order.Rotation & 3) is 0 or 1;
		foreach ( var hits in new[] { true, false } )
		{
			var run = new BracketRun( order, strength );
			while ( run.Next( board ) is { } c )
			{
				if ( !certain.Contains( c ) )
				{
					reach.Add( c );
				}

				var ahead = c.X + c.Y > order.Aim.X + order.Aim.Y == forward;
				run.Landed( ahead == hits ? ShotResult.Hit : ShotResult.Miss );
			}
		}

		return reach;
	}

	/// <summary>
	/// The turn a bracket starts with on a cell: along the hits beside it if there are any, else the one it has. A line without an open cell is
	/// only kept if the other one has none either.
	/// </summary>
	public static int BracketTurn( Coord aim, int rotation, int strength, TargetBoard board )
	{
		var best = rotation & 3;
		var bestScore = -1;
		foreach ( var r in new[] { rotation & 3, (rotation + 1) & 3 } )
		{
			var (x, y) = (r & 1) == 0 ? (1, 0) : (0, 1);
			var score = CellsOn( FleetOrder.Aimed( OrderKind.Bracket, aim, r ), strength, board ).Count == 0 ? 0 : IsHit( aim.Offset( x, y ) ) || IsHit( aim.Offset( -x, -y ) ) ? 2 : 1;
			if ( score > bestScore )
			{
				(best, bestScore) = (r, score);
			}
		}

		return best;

		bool IsHit( Coord c ) => board.Shape.Contains( c ) && board.StateAt( c ) == CellState.Hit;
	}

	/// <summary>The cells of an order that would still tell something: those of <see cref="CellsOn"/> that are not shot yet.</summary>
	public static List<Coord> OpenCells( FleetOrder order, int strength, TargetBoard board )
	{
		var cells = CellsOn( order, strength, board );
		cells.RemoveAll( c => !board.CanShell( c ) );
		return cells;
	}

	/// <summary>Shots a rapid fire has on this board (fewer when fewer cells are left).</summary>
	public static int RapidShots( int strength, TargetBoard board ) => Math.Min( Size( OrderKind.RapidFire, strength, 0 ), board.Count( CellState.Unknown ) );

	/// <summary>True if turning the order changes its cells (a full scan or cross looks the same in every rotation).</summary>
	public static bool CanRotate( OrderKind kind, int strength ) => kind switch
	{
		OrderKind.RapidFire or OrderKind.Sonar => false,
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
