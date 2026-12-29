#nullable enable

using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;

namespace Schiffe.Core.Match;

/// <summary>Base of all events a match emits. Collected in the match, taken with <see cref="Match.DrainEvents"/>.</summary>
public abstract record MatchEvent;

/// <summary>The phase changed.</summary>
public sealed record PhaseChanged( MatchPhase From, MatchPhase To ) : MatchEvent;

/// <summary>A test tool changed the match. Raised before the events it causes.</summary>
public sealed record AdminActed( AdminCommand Command ) : MatchEvent;

/// <summary>Why a turn started.</summary>
public enum TurnCause
{
	/// <summary>First turn of the battle.</summary>
	Start = 0,

	/// <summary>The other seat's turn.</summary>
	Alternate = 1,

	/// <summary>The same seat shoots again (extra shot on hit).</summary>
	ExtraShot = 2,

	/// <summary>The previous seat timed out.</summary>
	Timeout = 3,

	/// <summary>The other seat's turn, opened by the shots of a coastal battery (<see cref="Match.CounterTargets"/>). The turn proper follows as <see cref="ExtraShot"/>.</summary>
	CounterShot = 4,
}

/// <summary>A seat must fire <paramref name="ShotCount"/> shots.</summary>
public sealed record TurnStarted( int Seat, int ShotCount, int TurnNumber, TurnCause Cause ) : MatchEvent;

/// <summary>A shot left the barrel. <paramref name="Index"/> is its place in the volley (0-based).</summary>
public sealed record ShotFired( int Attacker, Coord Target, int Index, int VolleySize ) : MatchEvent;

/// <summary>
/// An order was given. Its shots follow as <see cref="ShotFired"/> events; a scan is answered with <see cref="ScanResolved"/>.
/// </summary>
/// <param name="Attacker">The seat giving it.</param>
/// <param name="Order">The order as aimed.</param>
/// <param name="Strength">Intact cells of the ship giving it.</param>
/// <param name="Quarter">The area the ship is in: a quarter at first, smaller with every repeat (<see cref="Quarters"/>), or null when the order keeps it secret.</param>
/// <param name="Cells">All water cells of the pattern, already-shot ones included.</param>
/// <param name="Jammer">The attacker's jamming station that silenced the order, now known to the defender; else null.</param>
public sealed record OrderGiven( int Attacker, FleetOrder Order, int Strength, int? Quarter, Coord[] Cells, Coord? Jammer = null ) : MatchEvent;

/// <summary>Emplacements acted against the order just given. Not raised when none did.</summary>
/// <param name="Defender">Their owner.</param>
/// <param name="Acting">Which ones, now known to the attacker.</param>
/// <param name="CellsLeft">The cells of the pattern the order still reaches; empty for a spotter plane that was shot down.</param>
public sealed record EmplacementsActed( int Defender, Emplacement[] Acting, Coord[] CellsLeft ) : MatchEvent;

/// <summary>A listening post made the attacker's ship give away a smaller area.</summary>
public sealed record AreaGivenAway( int Attacker, OrderKind Kind, int Area ) : MatchEvent;

/// <summary>A spotter plane reported. The attacker still has the turn's shot.</summary>
/// <param name="Attacker">The seat that sent it.</param>
/// <param name="Defender">The seat it looked at.</param>
/// <param name="Area">The scanned water and its count.</param>
/// <param name="Sites">Land cells in the area with an emplacement.</param>
public sealed record ScanResolved( int Attacker, int Defender, SpottedArea Area, Coord[] Sites ) : MatchEvent;

/// <summary>A sonar reported. That was the attacker's turn.</summary>
/// <param name="Attacker">The seat that pinged.</param>
/// <param name="Defender">The seat it listened to.</param>
/// <param name="Echoes">One answer per ping.</param>
public sealed record SonarResolved( int Attacker, int Defender, SonarEcho[] Echoes ) : MatchEvent;

/// <summary>A shot was answered.</summary>
public sealed record ShotResolved( int Attacker, int Defender, Coord Target, ShotResult Result, int DefenderShipsAfloat ) : MatchEvent;

/// <summary>A ship went down. Only emitted when the reveal mode shows which class sank.</summary>
public sealed record ShipSunk( int Attacker, int Defender, ShipClassId Class, ShipPlacement? Placement ) : MatchEvent;

/// <summary>The match is over.</summary>
public sealed record MatchFinished( int Winner, FinishReason Reason ) : MatchEvent;
