#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;

namespace Schiffe.Core.Match;

/// <summary>
/// Answers shots against one seat's fleet. Locally the answer is immediate (<see cref="LocalFleetKeeper"/>), online
/// it comes from the remote player. The shooter only ever sees the <see cref="ShotResult"/>.
/// </summary>
public interface IFleetKeeper
{
	/// <summary>
	/// Resolves a shot at <paramref name="cell"/>. The caller (the match) has already checked that the cell is on the
	/// grid, was not shot before and is land only when there are emplacements.
	/// </summary>
	ShotResult Answer( Coord cell );

	/// <summary>True once every ship has been sunk.</summary>
	bool AllSunk { get; }

	/// <summary>Number of ships still afloat (drives the Salvo shot count).</summary>
	int ShipsAfloat { get; }

	/// <summary>Intact cells of the ship that gives an order; 0 when it is sunk or not in the fleet.</summary>
	int StrengthOf( OrderKind order );

	/// <summary>The area the ship that gives an order is in, as fine as <paramref name="level"/> says (<see cref="Quarters"/>).</summary>
	int QuarterOf( OrderKind order, int level );

	/// <summary>How many of the cells hold a ship (the answer to a spotter plane).</summary>
	int CountShips( IReadOnlyList<Coord> cells );

	/// <summary>The seat's own emplacements, destroyed ones included. Hidden like the fleet; empty without them.</summary>
	IReadOnlyList<Emplacement> Emplacements { get; }
}
