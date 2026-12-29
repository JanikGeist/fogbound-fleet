#nullable enable

using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;

namespace Schiffe.Core.Match;

/// <summary>Base of all match commands. Accepted commands form the replayable command log.</summary>
public abstract record MatchCommand;

/// <summary>Setup → Placement.</summary>
public sealed record StartCommand : MatchCommand;

/// <summary>
/// A seat locked its fleet. The match only learns that and the ship count; the fleet lives in an
/// <see cref="IFleetKeeper"/>.
/// </summary>
public sealed record CommitFleetCommand( int Seat, int ShipCount ) : MatchCommand;

/// <summary>Decides who shoots first. Offline: from <see cref="Match.TossCoin"/>; online: the fairness coin toss.</summary>
public sealed record SetStartingSeatCommand( int Seat ) : MatchCommand;

/// <summary>The attacker names all targets of this turn (one for <c>ShotPolicy.One</c>), in firing order.</summary>
public sealed record FireCommand( int Seat, Coord[] Targets ) : MatchCommand;

/// <summary>
/// The defender answers the next pending shot. <paramref name="ShipsAfloat"/> is the defender's ships afloat after the shot:
/// required when <c>RevealOnSunk.Nothing</c> (the board can't count sunk ships then), otherwise optional and verified.
/// </summary>
public sealed record ResolveCommand( int Seat, Coord Target, ShotResult Result, int? ShipsAfloat = null ) : MatchCommand;

/// <summary>
/// The attacker gives an order instead of the normal shot. The match never sees fleets, so the attacker states the strength (intact cells
/// of the ship giving it) and the quarter that ship is in (null only for orders that reveal none). Online both are verified at the final reveal.
/// <paramref name="Jammer"/> is the cell of the attacker's own jamming station if it silences the order; there is no quarter then.
/// </summary>
public sealed record GiveOrderCommand( int Seat, FleetOrder Order, int Strength, int? Quarter, Coord? Jammer = null ) : MatchCommand;

/// <summary>The defender answers a spotter plane: how many of the scanned unshot cells hold a ship.</summary>
/// <param name="Seat">The defender.</param>
/// <param name="Count">Ship cells among the scanned unshot cells.</param>
/// <param name="Sites">Land cells in the area with an intact emplacement; null or empty for none.</param>
public sealed record ResolveScanCommand( int Seat, int Count, Coord[]? Sites = null ) : MatchCommand;

/// <summary>The defender answers a sonar.</summary>
/// <param name="Seat">The defender.</param>
/// <param name="Distances">Per ping, in the order of the order's targets: cells to the nearest ship it hears, or -1 for none (<see cref="Sonar"/>).</param>
public sealed record ResolveSonarCommand( int Seat, int[] Distances ) : MatchCommand;

/// <summary>
/// The defender says which of its emplacements act against the order just given (empty for none). Sent for every order while there are
/// emplacements, before anything lands. Online it is verified at the final reveal.
/// </summary>
public sealed record DefendCommand( int Seat, Emplacement[] Acting ) : MatchCommand;

/// <summary>The attacker answers a listening post: the next smaller area of the ship that gave the order.</summary>
public sealed record GiveAwayCommand( int Seat, int Area ) : MatchCommand;

/// <summary>The seat gives up; the other seat wins.</summary>
public sealed record ForfeitCommand( int Seat ) : MatchCommand;

/// <summary>The seat's turn timer ran out. Battle: the turn is skipped. See <see cref="Match.TimeOut"/>.</summary>
public sealed record TimeOutCommand( int Seat ) : MatchCommand;
