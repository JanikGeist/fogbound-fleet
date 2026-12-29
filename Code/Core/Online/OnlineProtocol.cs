#nullable enable

namespace Schiffe.Core.Online;

/// <summary>
/// Constants of the online protocol (architecture §6, decision D6). Times are in seconds. Changing the wire format
/// or the meaning of a message means bumping <see cref="Version"/>.
/// </summary>
public static class OnlineProtocol
{
	/// <summary>Protocol revision exchanged in <see cref="Hello"/>; peers with a different value don't play together.</summary>
	public const int Version = 8;

	/// <summary>Seat of the host (listen server owner).</summary>
	public const int HostSeat = 0;

	/// <summary>Seat of the guest.</summary>
	public const int GuestSeat = 1;

	/// <summary>Default turn timer for online matches when the host's rule set has none (D6).</summary>
	public const int DefaultTurnSeconds = 45;

	/// <summary>Default placement timer for online matches when the host's rule set has none (D6).</summary>
	public const int DefaultPlacementSeconds = 90;

	/// <summary>The third timeout in a row of the same seat is a forfeit instead of a skipped turn.</summary>
	public const int MaxConsecutiveTimeouts = 3;

	/// <summary>How long a peer may be gone (connection lost) before it forfeits.</summary>
	public const double DisconnectGraceSeconds = 30;

	/// <summary>Keep-alive interval: a <see cref="Ping"/> is queued when nothing was sent for this long.</summary>
	public const double PingIntervalSeconds = 5;

	/// <summary>No message from the peer for this long counts as connection lost (starts the grace period).</summary>
	public const double SilenceSeconds = 15;

	/// <summary>Extra time the opponent gets after the placement timer before it counts as a stall.</summary>
	public const double PlacementGraceSeconds = 10;

	/// <summary>Hello / config / coin toss messages and shot answers must arrive within this time.</summary>
	public const double ResponseSeconds = 15;

	/// <summary>Time to wait for the opponent's <see cref="FinalReveal"/>.</summary>
	public const double RevealSeconds = 20;

	/// <summary>Extra time a guest waits for the host's turn handling (fire or timeout notice) beyond the turn timer.</summary>
	public const double TurnGraceSeconds = 15;

	/// <summary>A guest accepts a <see cref="TimeoutNotice"/> if its own turn clock is within this many seconds of the limit (latency).</summary>
	public const double TimeoutToleranceSeconds = 10;

	/// <summary>Upper bound for the size of one encoded message.</summary>
	public const int MaxMessageBytes = 8192;

	/// <summary>Upper bound for ships per fleet and targets per volley on the wire.</summary>
	public const int MaxShips = 32;
}
