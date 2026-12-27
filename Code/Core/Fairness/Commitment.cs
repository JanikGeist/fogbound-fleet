#nullable enable

using System;

namespace Schiffe.Core.Fairness;

/// <summary>A 32-byte SHA-256 commitment value. Value semantics, lowercase-hex <see cref="ToString"/>.</summary>
public readonly struct Commitment : IEquatable<Commitment>
{
	private readonly byte[]? _bytes;

	/// <summary>Wraps a 32-byte digest (copied).</summary>
	public Commitment( ReadOnlySpan<byte> bytes )
	{
		if ( bytes.Length != Sha256.HashSize )
			throw new ArgumentException( $"A commitment is {Sha256.HashSize} bytes.", nameof( bytes ) );
		_bytes = bytes.ToArray();
	}

	/// <summary>The digest bytes (empty for <c>default</c>).</summary>
	public ReadOnlySpan<byte> Bytes => _bytes ?? ReadOnlySpan<byte>.Empty;

	/// <summary>True unless this is <c>default</c>.</summary>
	public bool IsValid => _bytes != null;

	/// <summary>Parses 64 hex characters.</summary>
	public static Commitment FromHex( string hex ) => new( Convert.FromHexString( hex ) );

	/// <inheritdoc />
	public bool Equals( Commitment other ) => Bytes.SequenceEqual( other.Bytes );

	/// <inheritdoc />
	public override bool Equals( object? obj ) => obj is Commitment c && Equals( c );

	/// <inheritdoc />
	public override int GetHashCode()
	{
		var b = Bytes;
		return b.Length < 4 ? 0 : BitConverter.ToInt32( b );
	}

	/// <summary>Lowercase hex, or an empty string for <c>default</c>.</summary>
	public override string ToString() => _bytes == null ? string.Empty : Convert.ToHexString( _bytes ).ToLowerInvariant();

	public static bool operator ==( Commitment a, Commitment b ) => a.Equals( b );

	public static bool operator !=( Commitment a, Commitment b ) => !a.Equals( b );
}
