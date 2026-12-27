#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Fairness;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Online;

/// <summary>Base of every message the peers exchange. The transport only carries these (see <see cref="MessageCodec"/>).</summary>
public abstract record OnlineMessage;

/// <summary>First message of both peers. Its wire format never changes, so a version mismatch is always detectable.</summary>
public sealed record Hello( int ProtocolVersion ) : OnlineMessage;

/// <summary>Host → guest: everything that defines the match. The host is seat 0, the guest seat 1.</summary>
/// <param name="MatchId">Id bound into every commitment.</param>
/// <param name="MapId">Id of the map; the receiver resolves it (<c>MapPresets.ById</c> by default).</param>
/// <param name="Rules">The rules, including the online timers.</param>
/// <param name="CosmeticSeed">Seed for cosmetic randomness (weather, ocean); never used for rules.</param>
public sealed record MatchConfigMessage( string MatchId, string MapId, RuleSet Rules, ulong CosmeticSeed ) : OnlineMessage;

/// <summary>
/// The sender's fleet commitments <c>C₁…Cₙ</c>, in ship order, and the one to its emplacements (<see cref="EmplacementCommitment"/>), null in a
/// match without them.
/// </summary>
public sealed record FleetCommitmentMessage( IReadOnlyList<Commitment> Commitments, Commitment? Emplacements = null ) : OnlineMessage;

/// <summary>Coin toss: <c>SHA256(nonce)</c>.</summary>
public sealed record CoinTossCommit( Commitment Commitment ) : OnlineMessage;

/// <summary>Coin toss: the nonce, sent after both commits are in.</summary>
public sealed record CoinTossReveal( byte[] Nonce ) : OnlineMessage;

/// <summary>
/// The attacker's volley (one coordinate, or the whole salvo in firing order). <paramref name="TurnNumber"/> is the match's
/// turn counter, so a volley that raced a <see cref="TimeoutNotice"/> is recognised as stale instead of as cheating.
/// </summary>
public sealed record Fire( int TurnNumber, IReadOnlyList<Coord> Targets ) : OnlineMessage;

/// <summary>
/// The attacker's fleet order. <paramref name="Strength"/> and <paramref name="Quarter"/> are claims about the sender's own ship; they are
/// checked against the <see cref="FinalReveal"/>. The shots are answered with <see cref="Answer"/>s, a scan with a <see cref="ScanAnswer"/>.
/// </summary>
public sealed record OrderMessage( int TurnNumber, FleetOrder Order, int Strength, int? Quarter ) : OnlineMessage;

/// <summary>
/// With emplacements, the defender's first answer to every order: which of its emplacements act, empty for none. Checked at the final reveal.
/// </summary>
public sealed record DefenceAnswer( IReadOnlyList<Emplacement> Acting ) : OnlineMessage;

/// <summary>The attacker's answer to a listening post: the next smaller area of the ship that gave the order. Checked at the final reveal.</summary>
public sealed record AreaAnswer( int Area ) : OnlineMessage;

/// <summary>
/// The defender's answer to a spotter plane: how many of the scanned cells hold a ship, and which land cells in the area an emplacement
/// (null for none). Checked at the final reveal.
/// </summary>
public sealed record ScanAnswer( int Count, IReadOnlyList<Coord>? Sites = null ) : OnlineMessage;

/// <summary>The salted reveal of one sunk ship: commitment index, canonical placement bytes, salt.</summary>
public sealed record SunkReveal( int ShipIndex, byte[] PlacementBytes, Salt Salt );

/// <summary>
/// The defender's answer to one shot (one message per shot, in firing order).
/// <paramref name="ShipsAfloat"/> is the defender's ships afloat afterwards. A sunk ship carries a <paramref name="Reveal"/>
/// with <c>ClassAndPosition</c>, a <paramref name="SunkClass"/> with <c>ClassOnly</c>, and nothing (reported as a hit) with <c>Nothing</c>.
/// <paramref name="Emplacement"/> goes with <see cref="ShotOutcome.Destroyed"/> only.
/// </summary>
public sealed record Answer( Coord Target, ShotOutcome Outcome, int ShipsAfloat, string? SunkClass = null, SunkReveal? Reveal = null, EmplacementKind? Emplacement = null ) : OnlineMessage;

/// <summary>All emplacements of a player, in the order they were committed to, with their salt.</summary>
public sealed record EmplacementReveal( IReadOnlyList<Emplacement> Emplacements, Salt Salt );

/// <summary>End of match: the whole fleet, placements and salts, and the emplacements if the match has them. Both sides send it.</summary>
public sealed record FinalReveal( IReadOnlyList<RevealedShip> Ships, EmplacementReveal? Emplacements = null ) : OnlineMessage;

/// <summary>Why a session ended.</summary>
public enum OnlineEndReason
{
	/// <summary>The loser's fleet is destroyed.</summary>
	FleetDestroyed = 0,

	/// <summary>A side gave up.</summary>
	Forfeit = 1,

	/// <summary>Too many turn timeouts, or the peer stopped answering in time.</summary>
	Timeout = 2,

	/// <summary>The peer was gone longer than the grace period.</summary>
	Disconnect = 3,

	/// <summary>A reveal or an answer didn't verify: the culprit loses.</summary>
	Cheating = 4,

	/// <summary>Malformed, unexpected or out-of-turn message: the culprit loses.</summary>
	ProtocolViolation = 5,

	/// <summary>The peers speak different protocol versions; nobody wins.</summary>
	VersionMismatch = 6,
}

/// <summary>A peer's own conclusion. Advisory: each side decides from what it verified itself.</summary>
public sealed record Verdict( int Winner, OnlineEndReason Reason, int Culprit ) : OnlineMessage;

/// <summary>The sender gives up.</summary>
public sealed record Forfeit : OnlineMessage;

/// <summary>The sender wants a rematch.</summary>
public sealed record RematchRequest : OnlineMessage;

/// <summary>The sender agrees to a rematch.</summary>
public sealed record RematchAccept : OnlineMessage;

/// <summary>Keep-alive; lets the peer tell a slow player from a dead connection.</summary>
public sealed record Ping( int Sequence ) : OnlineMessage;

/// <summary>
/// Host → guest: <paramref name="Seat"/>'s turn timer ran out. <paramref name="Consecutive"/> is that seat's timeout count in a row;
/// reaching <see cref="OnlineProtocol.MaxConsecutiveTimeouts"/> means the seat forfeits instead of skipping.
/// </summary>
public sealed record TimeoutNotice( int Seat, int TurnNumber, int Consecutive ) : OnlineMessage;
