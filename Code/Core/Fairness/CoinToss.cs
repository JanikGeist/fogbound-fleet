#nullable enable

using System;

namespace Schiffe.Core.Fairness;

/// <summary>Result of feeding a message into <see cref="CoinToss"/>.</summary>
public enum CoinTossStatus
{
	/// <summary>Accepted.</summary>
	Ok,
	/// <summary>Seat is not 0 or 1.</summary>
	InvalidSeat,
	/// <summary>This seat already committed.</summary>
	DuplicateCommit,
	/// <summary>Reveal arrived before both commits were in.</summary>
	RevealTooEarly,
	/// <summary>This seat already revealed.</summary>
	DuplicateReveal,
	/// <summary>Nonce has the wrong length.</summary>
	BadNonceLength,
	/// <summary>Revealed nonce does not hash to the committed value. The revealer cheated.</summary>
	RevealMismatch,
	/// <summary>The commitment is not a valid value.</summary>
	InvalidCommitment,
}

/// <summary>
/// Two-party commit-reveal coin toss (ADR-0004). Each seat commits <c>SHA256(nonce)</c> (16-byte nonce), and reveals
/// only after both commitments are in. Starting seat = lowest bit of byte 0 of <c>nonce0 XOR nonce1</c>, i.e.
/// <c>(nonce0[0] ^ nonce1[0]) &amp; 1</c>, giving seat 0 or 1. Neither side can bias the result: the first to reveal
/// is already bound by its commitment, and the second committed before seeing any nonce.
/// Both clients run one instance each and feed it the messages of both seats.
/// </summary>
public sealed class CoinToss
{
	/// <summary>Nonce length in bytes.</summary>
	public const int NonceSize = 16;

	private readonly Commitment[] _commits = new Commitment[2];
	private readonly byte[]?[] _nonces = new byte[2][];

	/// <summary>True once both seats have committed.</summary>
	public bool BothCommitted => _commits[0].IsValid && _commits[1].IsValid;

	/// <summary>True once both seats revealed a valid nonce.</summary>
	public bool IsComplete => _nonces[0] != null && _nonces[1] != null;

	/// <summary>The starting seat. Only valid when <see cref="IsComplete"/>.</summary>
	public int StartingSeat => IsComplete
		? (_nonces[0]![0] ^ _nonces[1]![0]) & 1
		: throw new InvalidOperationException( "Coin toss is not complete." );

	/// <summary>Draws a nonce from the injected source.</summary>
	public static byte[] CreateNonce( IRandomBytes random )
	{
		var nonce = new byte[NonceSize];
		random.Fill( nonce );
		return nonce;
	}

	/// <summary>The commitment for a nonce: <c>SHA256(nonce)</c>.</summary>
	public static Commitment CreateCommitment( ReadOnlySpan<byte> nonce ) => new( Sha256.Hash( nonce ) );

	/// <summary>Records a seat's commitment. Commits may come in either order.</summary>
	public CoinTossStatus SubmitCommit( int seat, Commitment commitment )
	{
		if ( seat is < 0 or > 1 )
			return CoinTossStatus.InvalidSeat;
		if ( !commitment.IsValid )
			return CoinTossStatus.InvalidCommitment;
		if ( _commits[seat].IsValid )
			return CoinTossStatus.DuplicateCommit;
		_commits[seat] = commitment;
		return CoinTossStatus.Ok;
	}

	/// <summary>Forgets a seat's commitment, so it can commit to a new nonce. False once both seats committed: from then on nonces are on their way.</summary>
	public bool WithdrawCommit( int seat )
	{
		if ( seat is < 0 or > 1 || BothCommitted || !_commits[seat].IsValid )
			return false;
		_commits[seat] = default;
		return true;
	}

	/// <summary>Records a seat's reveal. Only allowed after both commits; must match the commitment.</summary>
	public CoinTossStatus SubmitReveal( int seat, ReadOnlySpan<byte> nonce )
	{
		if ( seat is < 0 or > 1 )
			return CoinTossStatus.InvalidSeat;
		if ( !BothCommitted )
			return CoinTossStatus.RevealTooEarly;
		if ( _nonces[seat] != null )
			return CoinTossStatus.DuplicateReveal;
		if ( nonce.Length != NonceSize )
			return CoinTossStatus.BadNonceLength;
		if ( CreateCommitment( nonce ) != _commits[seat] )
			return CoinTossStatus.RevealMismatch;
		_nonces[seat] = nonce.ToArray();
		return CoinTossStatus.Ok;
	}
}
