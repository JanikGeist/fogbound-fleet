#nullable enable

using Schiffe.Core.Fleets;
using Schiffe.Core.Match;

namespace Schiffe.Core.Online;

/// <summary>Which side of the listen server a session is. The host owns the timers; it is seat 0, the guest seat 1.</summary>
public enum OnlineRole
{
	/// <summary>Created the lobby; authoritative for the turn timer.</summary>
	Host = 0,

	/// <summary>Joined the lobby.</summary>
	Guest = 1,
}

/// <summary>Coarse phase of an <see cref="OnlineSession"/>.</summary>
public enum OnlineSessionPhase
{
	/// <summary>Exchanging hello and the match config.</summary>
	Handshake = 0,

	/// <summary>Placing and committing fleets.</summary>
	Placement = 1,

	/// <summary>Both fleets are committed; the coin toss runs.</summary>
	CoinToss = 2,

	/// <summary>Turns are played.</summary>
	Battle = 3,

	/// <summary>The match is over on the board; waiting for the opponent's <see cref="FinalReveal"/> to verify it.</summary>
	Revealing = 4,

	/// <summary>Over; see <see cref="OnlineSession.Result"/>.</summary>
	Finished = 5,
}

/// <summary>
/// The outcome of a session as this peer sees it. <paramref name="Winner"/> is -1 when nobody wins (version mismatch).
/// <paramref name="Culprit"/> is the seat that cheated or broke the protocol, else -1. <paramref name="Verified"/> is true
/// when the opponent's whole fleet and every answer checked out.
/// </summary>
public sealed record OnlineResult( int Winner, OnlineEndReason Reason, int Culprit, bool Verified, string Detail );

/// <summary>Base of everything an <see cref="OnlineSession"/> tells the game layer.</summary>
public abstract record OnlineEvent;

/// <summary>The match config is settled (guest: received and accepted). The game can build its scene.</summary>
public sealed record ConfigAccepted( MatchConfigMessage Config ) : OnlineEvent;

/// <summary>Placement started; <paramref name="DeadlineSeconds"/> is on the session's clock.</summary>
public sealed record PlacementStarted( double DeadlineSeconds ) : OnlineEvent;

/// <summary>The placement timer ran out and the session placed (and committed) a random fleet for the local player.</summary>
public sealed record FleetAutoPlaced( Fleet Fleet ) : OnlineEvent;

/// <summary>The opponent let go of the local fleet's commitment: the local player places again.</summary>
public sealed record FleetWithdrawn : OnlineEvent;

/// <summary>An event of the local <see cref="Match"/> (turn started, shot resolved, …), in order.</summary>
public sealed record MatchEventRaised( MatchEvent Event ) : OnlineEvent;

/// <summary>The peer fell silent or the transport reported a disconnect; it forfeits after <paramref name="GraceSeconds"/>.</summary>
public sealed record PeerConnectionLost( double GraceSeconds ) : OnlineEvent;

/// <summary>The peer is back within the grace period.</summary>
public sealed record PeerRestored : OnlineEvent;

/// <summary>The peer's own verdict arrived. <paramref name="Agrees"/> is false if it differs from the local result.</summary>
public sealed record PeerVerdictReceived( Verdict Verdict, bool Agrees ) : OnlineEvent;

/// <summary>The peer asked for a rematch.</summary>
public sealed record RematchRequested : OnlineEvent;

/// <summary>Both sides want a rematch: the game layer starts a new session (new match id).</summary>
public sealed record RematchAgreed : OnlineEvent;

/// <summary>The session is over.</summary>
public sealed record SessionFinished( OnlineResult Result ) : OnlineEvent;
