#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Game;

/// <summary>
/// What the match director, the presentation and the UI need of a running match, whoever plays the other side: the local
/// <see cref="MatchSession"/> (vs AI) or the <see cref="OnlineMatchSession"/> (vs a remote player). Seats are always seen from the
/// local player: seat 0 is you, seat 1 the opponent (<see cref="MatchSession.HumanSeat"/>, <see cref="MatchSession.AiSeat"/>).
/// </summary>
public interface IMatchSession
{
	/// <summary>Raised for every match event, in order, with seats in the local view.</summary>
	event Action<MatchEvent>? EventRaised;

	/// <summary>Settings of this match.</summary>
	ResolvedMatchSetup Settings { get; }

	/// <summary>The rules.</summary>
	RuleSet Rules { get; }

	/// <summary>The map.</summary>
	GridShape Grid { get; }

	/// <summary>The player's fleet during placement (the placement UI edits it).</summary>
	FleetPlacement Placement { get; }

	/// <summary>The player's emplacements: edited during placement, fixed afterwards. Not active in a match without them.</summary>
	EmplacementPlacement Emplacements { get; }

	/// <summary>The opponent's emplacements, only once the match is over. Empty before and in a match without them.</summary>
	IReadOnlyList<Emplacement> FinalEnemyEmplacements { get; }

	/// <summary>The local human seat controller, or null when an AI plays the local seat (smoke and net tests).</summary>
	LocalHumanController? Human { get; }

	/// <summary>Current phase as shown to the player.</summary>
	MatchPhase Phase { get; }

	/// <summary>Whose turn it is (local view), or -1.</summary>
	int CurrentSeat { get; }

	/// <summary>True while the match waits for the current seat's shot.</summary>
	bool IsAwaitingShot { get; }

	/// <summary>Turns played.</summary>
	int Turns { get; }

	/// <summary>The winner's seat (local view), or -1.</summary>
	int Winner { get; }

	/// <summary>How the match ended, once it has.</summary>
	FinishReason? Reason { get; }

	/// <summary>The real seat of the local player in <see cref="ToRecord"/> (0 offline; the guest of an online match is 1).</summary>
	int LocalSeat { get; }

	/// <summary>The match as data (real seats); for the result statistics.</summary>
	MatchRecord ToRecord();

	/// <summary>Commands the match refused. A correct driver never causes one.</summary>
	int RejectedCommands { get; }

	/// <summary>Shots fired by a seat (local view).</summary>
	int ShotsBy( int seat );

	/// <summary>Results of the most recent volley, in firing order.</summary>
	IReadOnlyList<ShotResolved> LastVolley { get; }

	/// <summary>True while the local player may pick targets: their turn, and the previous shots have been presented.</summary>
	bool IsInputUnlocked { get; }

	/// <summary>What <paramref name="attacker"/> publicly knows about the other side (a copy).</summary>
	TargetBoard BoardOf( int attacker );

	/// <summary>Ships of the other side that <paramref name="attacker"/> has seen sink.</summary>
	IReadOnlyList<ShipPlacement> RevealedTo( int attacker );

	/// <summary>The player's own ships: the placement while placing, the locked fleet afterwards.</summary>
	IReadOnlyList<ShipPlacement> OwnShips { get; }

	/// <summary>True if own ship <paramref name="index"/> (in <see cref="OwnShips"/> order) is sunk.</summary>
	bool IsOwnShipSunk( int index );

	/// <summary>The opponent's whole fleet, only once the match is over and (online) verified. Null before.</summary>
	IReadOnlyList<ShipPlacement>? FinalEnemyFleet { get; }

	/// <summary>True if enemy ship <paramref name="index"/> of <see cref="FinalEnemyFleet"/> is sunk.</summary>
	bool IsEnemyShipSunk( int index );

	/// <summary>Replaces the player's placement with a new random fleet (placement phase only).</summary>
	bool RandomizePlacement();

	/// <summary>Locks the player's fleet (and starts the battle if nothing else is awaited). False if incomplete, illegal or too late.</summary>
	bool Ready();

	/// <summary>The player picks a target (fires, or in a salvo picks). False if input is locked or the cell can't be targeted.</summary>
	bool RequestFire( Coord cell );

	/// <summary>
	/// The player's orders in a Fleet Orders match, in the order of the order bar; empty in every other mode. As the rules stand now:
	/// the HUD shows them once everything is presented.
	/// </summary>
	IReadOnlyList<OrderSlot> Orders { get; }

	/// <summary>The player gives a fleet order instead of firing. False if input is locked or the match would refuse the order.</summary>
	bool RequestOrder( FleetOrder order );

	/// <summary>Takes back a salvo pick that hasn't been fired yet.</summary>
	bool CancelPick( Coord cell );

	/// <summary>The player gives up.</summary>
	void Forfeit();

	/// <summary>Advances the match by <paramref name="dt"/> seconds; <paramref name="presentationIdle"/> is false while shots are shown.</summary>
	void Tick( float dt, bool presentationIdle );

	/// <summary>True once a test tool was used: the match doesn't count (ADR-0057).</summary>
	bool ToolsUsed { get; }

	/// <summary>True while <see cref="UseTool"/> can work: between two moves, of either player.</summary>
	bool CanUseTools { get; }

	/// <summary>Uses a test tool on a side (local view). The caller has checked that the player may (<c>AdminAccess</c>). False if nothing happened.</summary>
	bool UseTool( AdminAction action, int seat, Coord? cell = null );

	/// <summary>Test tool: the enemy's fleet and emplacements while the match runs. Online the first call asks for them; null until they arrive.</summary>
	(IReadOnlyList<ShipPlacement> Ships, IReadOnlyList<Emplacement> Emplacements)? LookAtEnemy();

	/// <summary>Test tool: whether <see cref="MoveEnemyShip"/> would work.</summary>
	bool CanMoveEnemyShip( int index, Coord origin, Orientation orientation );

	/// <summary>Test tool: moves an enemy ship that was not hit yet. False if it can't lie there.</summary>
	bool MoveEnemyShip( int index, Coord origin, Orientation orientation );

	/// <summary>Test tool: ends the match with <paramref name="winner"/>. False if that doesn't work now.</summary>
	bool EndNow( int winner );

	/// <summary>State only an online match has (names, timers, connection, verification); null offline.</summary>
	OnlineMatchSession? Online { get; }
}
