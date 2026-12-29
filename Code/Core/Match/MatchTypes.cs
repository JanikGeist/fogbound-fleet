#nullable enable

using System;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Match;

/// <summary>Coarse phase of a match.</summary>
public enum MatchPhase
{
	/// <summary>Created, waiting for <see cref="StartCommand"/>.</summary>
	Setup = 0,

	/// <summary>Both seats place their fleet in secret.</summary>
	Placement = 1,

	/// <summary>Both fleets are committed, the starting seat is decided.</summary>
	CoinToss = 2,

	/// <summary>Turns are played.</summary>
	Battle = 3,

	/// <summary>Over; see <see cref="Match.Winner"/>.</summary>
	Finished = 4,
}

/// <summary>Sub-state of <see cref="MatchPhase.Battle"/>.</summary>
public enum BattleStep
{
	/// <summary>Not in battle.</summary>
	None = 0,

	/// <summary>The current seat has to fire.</summary>
	AwaitingShot = 1,

	/// <summary>Shots are in the air; the defender has to resolve them in firing order.</summary>
	AwaitingResolution = 2,

	/// <summary>A spotter plane is over the area; the defender has to say how many ship cells it sees.</summary>
	AwaitingScan = 3,

	/// <summary>An order was given; the defender has to say which emplacements act against it.</summary>
	AwaitingDefence = 4,

	/// <summary>A listening post acted; the attacker has to name a smaller area.</summary>
	AwaitingArea = 5,

	/// <summary>A sonar pinged; the defender has to say how far away the nearest ships are.</summary>
	AwaitingSonar = 6,
}

/// <summary>Why a match ended.</summary>
public enum FinishReason
{
	/// <summary>The loser's fleet is destroyed.</summary>
	FleetDestroyed = 0,

	/// <summary>The loser forfeited (or the Game layer forfeited them: disconnect).</summary>
	Forfeit = 1,
}

/// <summary>Why a command was refused. A refused command never changes the match.</summary>
public enum RejectReason
{
	/// <summary>Command is not allowed in the current phase / step (also: match already finished).</summary>
	WrongPhase = 0,

	/// <summary>Seat is not 0 or 1.</summary>
	InvalidSeat,

	/// <summary>It is not this seat's turn to act.</summary>
	NotYourTurn,

	/// <summary>The seat already committed its fleet.</summary>
	AlreadyCommitted,

	/// <summary>Committed ship count differs from the rule set's.</summary>
	WrongShipCount,

	/// <summary>Coordinate is outside the grid.</summary>
	OutOfGrid,

	/// <summary>Coordinate is a land cell.</summary>
	OnLand,

	/// <summary>The cell was shot before.</summary>
	AlreadyShot,

	/// <summary>A salvo targets the same cell twice.</summary>
	DuplicateTarget,

	/// <summary>The number of targets differs from what the shot policy grants this turn.</summary>
	WrongShotCount,

	/// <summary>A resolution came from the wrong seat (only the defender resolves).</summary>
	WrongResolver,

	/// <summary>A resolution does not name the next shot in firing order.</summary>
	WrongTarget,

	/// <summary>The result contradicts the public board or the reveal mode.</summary>
	InconsistentResult,

	/// <summary>Reveal mode <see cref="RevealOnSunk.Nothing"/> needs the defender's ships afloat on every resolution.</summary>
	MissingShipsAfloat,

	/// <summary>Timeouts need a turn timer in the rule set.</summary>
	TimerDisabled,

	/// <summary>The rule set has no fleet orders.</summary>
	OrdersDisabled,

	/// <summary>Orders are locked until the first hit of the match.</summary>
	OrdersLocked,

	/// <summary>The ship has no order left, or it is sunk.</summary>
	OrderNotAvailable,

	/// <summary>An order was already given this turn.</summary>
	OrderAlreadyGiven,

	/// <summary>The ship gave its order (<see cref="Orders.FleetOrders.CooldownOf"/>) or the fleet any order (<see cref="Orders.FleetOrders.PauseTurns"/>) too short a while ago.</summary>
	OrdersOnCooldown,

	/// <summary>The order is malformed: unknown kind, aim off the grid, wrong strength or quarter.</summary>
	InvalidOrder,

	/// <summary>Every cell the order covers was shot before.</summary>
	OrderWithoutTarget,

	/// <summary>A coastal battery fires at the cells the rules chose (<see cref="Match.CounterTargets"/>).</summary>
	NotTheBatterysTarget,
}

/// <summary>Outcome of a command.</summary>
public readonly record struct CommandResult( RejectReason? Reason )
{
	/// <summary>True when the command was applied.</summary>
	public bool IsAccepted => Reason is null;

	/// <summary>An accepted result.</summary>
	public static CommandResult Accepted => new( null );

	/// <summary>A rejection.</summary>
	public static CommandResult Rejected( RejectReason reason ) => new( reason );
}

/// <summary>Everything that defines a match besides the commands.</summary>
public sealed class MatchSettings
{
	/// <summary>Creates settings. The grid is the same map for both sides.</summary>
	public MatchSettings( RuleSet rules, GridShape grid, ulong seed, string matchId )
	{
		Rules = rules ?? throw new ArgumentNullException( nameof( rules ) );
		Grid = grid ?? throw new ArgumentNullException( nameof( grid ) );
		Seed = seed;
		MatchId = matchId ?? throw new ArgumentNullException( nameof( matchId ) );
		if ( !rules.IsValid )
		{
			throw new ArgumentException( "rule set is invalid", nameof( rules ) );
		}
	}

	/// <summary>Rules of the match.</summary>
	public RuleSet Rules { get; }

	/// <summary>The map (both sides share it).</summary>
	public GridShape Grid { get; }

	/// <summary>Seed for the offline coin toss.</summary>
	public ulong Seed { get; }

	/// <summary>Opaque id (recorder file name, network correlation).</summary>
	public string MatchId { get; }
}
