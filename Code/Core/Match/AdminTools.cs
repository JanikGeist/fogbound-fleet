#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;

namespace Schiffe.Core.Match;

/// <summary>What an <see cref="AdminCommand"/> does.</summary>
public enum AdminAction
{
	/// <summary>Every order and emplacement of the seat is ready, and orders are unlocked for both sides.</summary>
	ReadyOrders = 0,

	/// <summary>The seat's turn ends without a shot.</summary>
	PassTurn = 1,

	/// <summary>The seat's waters are as at the start: every ship and emplacement whole, and the enemy has forgotten what they knew.</summary>
	ResetSide = 2,

	/// <summary>One ship of the seat is whole again.</summary>
	Repair = 3,

	/// <summary>A shell lands in the seat's waters without costing a turn.</summary>
	Shell = 4,

	/// <summary>The enemy forgets the area a ship gave away, because it was moved.</summary>
	ForgetArea = 5,

	/// <summary>The author sees the seat's hidden fleet. Changes nothing, but the match no longer counts.</summary>
	ShowFleet = 6,

	/// <summary>The seat loses the match.</summary>
	Defeat = 7,
}

/// <summary>
/// A test tool of the game's author changed the match (ADR-0057). It is part of the log, so a match with it still replays, but such a match never counts.
/// Only between turns: while the match waits for a shot.
/// </summary>
/// <param name="Seat">The seat whose orders, waters or turn it is about.</param>
/// <param name="Action">What happens.</param>
/// <param name="Cells"><see cref="AdminAction.Repair"/>: the ship's hit cells. <see cref="AdminAction.Shell"/>: the one cell.</param>
/// <param name="Result"><see cref="AdminAction.Shell"/>: what was there.</param>
/// <param name="ShipsAfloat"><see cref="AdminAction.Repair"/> and <see cref="AdminAction.Shell"/>: the seat's ships afloat afterwards.</param>
/// <param name="Ship"><see cref="AdminAction.Repair"/>: the class, if the ship was sunk. <see cref="AdminAction.ForgetArea"/>: the ship.</param>
public sealed record AdminCommand( int Seat, AdminAction Action, Coord[]? Cells = null, ShotResult? Result = null, int ShipsAfloat = 0, ShipClassId? Ship = null ) : MatchCommand
{
	/// <summary>Keeps a list of the seat's ships that were seen sinking in step with this command.</summary>
	public void CorrectRevealed( List<ShipPlacement> revealed )
	{
		switch ( Action )
		{
			case AdminAction.ResetSide:
				revealed.Clear();
				break;
			case AdminAction.Repair:
				revealed.RemoveAll( p => p.Covers( Cells![0] ) );
				break;
			case AdminAction.Shell when Result?.SunkPlacement is { } sunk:
				revealed.Add( sunk );
				break;
		}
	}
}

/// <summary>Builds the commands of the test tools from what the owner of a fleet knows. Changes nothing.</summary>
public static class AdminTools
{
	/// <summary>
	/// The command for a tool used on <paramref name="seat"/>'s side, or null if there is nothing to do there. <paramref name="keeper"/> is that seat's
	/// keeper; without it (the opponent online) only the actions that need no secret can be built.
	/// </summary>
	public static AdminCommand? Plan( Match match, AdminAction action, int seat, LocalFleetKeeper? keeper, Coord? cell = null )
	{
		switch ( action )
		{
			case AdminAction.ReadyOrders:
			case AdminAction.PassTurn:
			case AdminAction.ResetSide:
			case AdminAction.ShowFleet:
			case AdminAction.Defeat:
				return new AdminCommand( seat, action );
			case AdminAction.Shell when keeper is not null && cell is { } c && match.TargetBoardOf( 1 - seat ).CanShell( c ):
				var trial = keeper.Copy();
				var result = trial.Answer( c );
				return new AdminCommand( seat, action, new[] { c }, result, trial.ShipsAfloat );
			case AdminAction.Repair when keeper is not null && cell is { } c && keeper.Fleet.ShipIndexAt( c ) is >= 0 and var ship && keeper.HitsOn( ship ) > 0:
				var sunk = keeper.IsSunk( ship );
				return new AdminCommand( seat, action, keeper.HitCellsOf( ship ), null, keeper.ShipsAfloat + (sunk ? 1 : 0), sunk ? keeper.Fleet[ship].ClassId : null );
			default:
				return null;
		}
	}
}
