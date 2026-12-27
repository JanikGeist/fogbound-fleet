#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using Schiffe.Core.Orders;

namespace Schiffe.Core.Fairness;

/// <summary>
/// The salted commitment to a player's emplacements (ADR-0044): one for the whole set, because no single one is ever proven during the match.
/// Encoded like <see cref="FleetCommitments"/> with its own domain tag, so neither can pass for the other.
/// </summary>
public static class EmplacementCommitment
{
	private const string DomainTag = "schiffe.emplacements.v1";

	/// <summary><c>SHA256( enc(tag) ‖ enc(matchId) ‖ int32(seat) ‖ int32(n) ‖ n × (int32 kind, x, y) ‖ enc(salt) )</c>. The order of the set counts.</summary>
	public static Commitment Compute( ReadOnlySpan<byte> matchId, int seat, IReadOnlyList<Emplacement> emplacements, Salt salt )
	{
		if ( !salt.IsValid )
		{
			throw new ArgumentException( "Salt is not initialised.", nameof( salt ) );
		}

		var bytes = new List<byte>();
		Field( bytes, Encoding.UTF8.GetBytes( DomainTag ) );
		Field( bytes, matchId );
		Int( bytes, seat );
		Int( bytes, emplacements.Count );
		foreach ( var e in emplacements )
		{
			Int( bytes, (int)e.Kind );
			Int( bytes, e.Cell.X );
			Int( bytes, e.Cell.Y );
		}

		Field( bytes, salt.Bytes );
		return new Commitment( Sha256.Hash( bytes.ToArray() ) );
	}

	/// <summary>Checks a revealed set against the published commitment.</summary>
	public static bool Verify( ReadOnlySpan<byte> matchId, int seat, Commitment commitment, IReadOnlyList<Emplacement> emplacements, Salt salt )
		=> salt.IsValid && Compute( matchId, seat, emplacements, salt ) == commitment;

	private static void Int( List<byte> bytes, int value )
	{
		for ( var shift = 24; shift >= 0; shift -= 8 )
		{
			bytes.Add( (byte)(value >> shift) );
		}
	}

	private static void Field( List<byte> bytes, ReadOnlySpan<byte> data )
	{
		Int( bytes, data.Length );
		foreach ( var b in data )
		{
			bytes.Add( b );
		}
	}
}
