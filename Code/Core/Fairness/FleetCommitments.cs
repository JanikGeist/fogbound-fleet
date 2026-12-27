#nullable enable

using System;
using System.Collections.Generic;
using System.Text;

namespace Schiffe.Core.Fairness;

/// <summary>
/// Per-ship salted commitments (ADR-0004): <c>Cᵢ = SHA256( enc(matchId) ‖ enc(seat) ‖ enc(i) ‖ enc(placementᵢ) ‖ enc(sᵢ) )</c>.
/// <para>
/// <b>Encoding.</b> Every field is written as a 4-byte big-endian length followed by its bytes, after the fixed
/// domain tag <c>"schiffe.fleet-commitment.v1"</c> (itself length-prefixed). <c>seat</c> and <c>i</c> are fixed-width 4-byte
/// big-endian ints (no prefix needed). Length prefixes make the concatenation unambiguous, so no two different field tuples
/// can produce the same preimage. matchId and seat bind a commitment to one match and one player, so a commitment
/// replayed from another match or seat does not verify.
/// </para>
/// </summary>
public sealed class FleetCommitments
{
	private const string DomainTag = "schiffe.fleet-commitment.v1";

	private readonly Commitment[] _commitments;

	private FleetCommitments( Commitment[] commitments ) => _commitments = commitments;

	/// <summary>Number of ships committed.</summary>
	public int Count => _commitments.Length;

	/// <summary>The commitment of ship <paramref name="index"/>.</summary>
	public Commitment this[int index] => _commitments[index];

	/// <summary>The commitment list as published to the opponent.</summary>
	public IReadOnlyList<Commitment> All => _commitments;

	/// <summary>Computes one commitment.</summary>
	public static Commitment Compute( ReadOnlySpan<byte> matchId, int seat, int shipIndex, ReadOnlySpan<byte> canonicalPlacement, Salt salt )
	{
		if ( !salt.IsValid )
			throw new ArgumentException( "Salt is not initialised.", nameof( salt ) );

		var tag = Encoding.UTF8.GetBytes( DomainTag );
		var total = 4 * 4 + 2 * 4 + tag.Length + matchId.Length + canonicalPlacement.Length + Salt.Size;
		var buf = new byte[total];
		var pos = 0;
		Field( buf, ref pos, tag );
		Field( buf, ref pos, matchId );
		Int( buf, ref pos, seat );
		Int( buf, ref pos, shipIndex );
		Field( buf, ref pos, canonicalPlacement );
		Field( buf, ref pos, salt.Bytes );
		return new Commitment( Sha256.Hash( buf.AsSpan( 0, pos ) ) );
	}

	/// <summary>Commits to a whole fleet: one fresh salt per ship, drawn from <paramref name="random"/>.</summary>
	/// <param name="salts">The salts that were generated (keep them private until reveal).</param>
	public static FleetCommitments Create( ReadOnlySpan<byte> matchId, int seat, IReadOnlyList<byte[]> canonicalPlacements, IRandomBytes random, out Salt[] salts )
	{
		salts = new Salt[canonicalPlacements.Count];
		for ( var i = 0; i < salts.Length; i++ )
			salts[i] = Salt.Generate( random );
		return Create( matchId, seat, canonicalPlacements, salts );
	}

	/// <summary>Commits to a whole fleet using caller-supplied salts (one per ship).</summary>
	public static FleetCommitments Create( ReadOnlySpan<byte> matchId, int seat, IReadOnlyList<byte[]> canonicalPlacements, IReadOnlyList<Salt> salts )
	{
		if ( canonicalPlacements.Count != salts.Count )
			throw new ArgumentException( "One salt per ship is required.", nameof( salts ) );

		var list = new Commitment[canonicalPlacements.Count];
		for ( var i = 0; i < list.Length; i++ )
			list[i] = Compute( matchId, seat, i, canonicalPlacements[i], salts[i] );
		return new FleetCommitments( list );
	}

	/// <summary>Rebuilds the opponent's published list (received over the wire).</summary>
	public static FleetCommitments FromPublished( IEnumerable<Commitment> commitments ) => new( new List<Commitment>( commitments ).ToArray() );

	/// <summary>Checks a revealed ship against the published commitment <paramref name="shipIndex"/>.</summary>
	public bool Verify( ReadOnlySpan<byte> matchId, int seat, int shipIndex, ReadOnlySpan<byte> canonicalPlacement, Salt salt )
	{
		if ( shipIndex < 0 || shipIndex >= _commitments.Length || !salt.IsValid )
			return false;
		return Compute( matchId, seat, shipIndex, canonicalPlacement, salt ) == _commitments[shipIndex];
	}

	private static void Int( byte[] buf, ref int pos, int value )
	{
		buf[pos++] = (byte)(value >> 24);
		buf[pos++] = (byte)(value >> 16);
		buf[pos++] = (byte)(value >> 8);
		buf[pos++] = (byte)value;
	}

	private static void Field( byte[] buf, ref int pos, ReadOnlySpan<byte> data )
	{
		Int( buf, ref pos, data.Length );
		data.CopyTo( buf.AsSpan( pos ) );
		pos += data.Length;
	}
}
