#nullable enable

using System;

namespace Schiffe.Core.Fairness;

/// <summary>A 128-bit commitment salt. Value semantics.</summary>
public readonly struct Salt : IEquatable<Salt>
{
	/// <summary>Salt length in bytes.</summary>
	public const int Size = 16;

	private readonly byte[]? _bytes;

	/// <summary>Wraps 16 bytes (copied).</summary>
	public Salt( ReadOnlySpan<byte> bytes )
	{
		if ( bytes.Length != Size )
			throw new ArgumentException( $"A salt is {Size} bytes.", nameof( bytes ) );
		_bytes = bytes.ToArray();
	}

	/// <summary>The salt bytes (empty for <c>default</c>).</summary>
	public ReadOnlySpan<byte> Bytes => _bytes ?? ReadOnlySpan<byte>.Empty;

	/// <summary>True unless this is <c>default</c>.</summary>
	public bool IsValid => _bytes != null;

	/// <summary>Draws a new salt from the injected source.</summary>
	public static Salt Generate( IRandomBytes source )
	{
		Span<byte> buffer = stackalloc byte[Size];
		source.Fill( buffer );
		return new Salt( buffer );
	}

	/// <inheritdoc />
	public bool Equals( Salt other ) => Bytes.SequenceEqual( other.Bytes );

	/// <inheritdoc />
	public override bool Equals( object? obj ) => obj is Salt s && Equals( s );

	/// <inheritdoc />
	public override int GetHashCode()
	{
		var b = Bytes;
		return b.Length < 4 ? 0 : BitConverter.ToInt32( b );
	}

	/// <summary>Lowercase hex.</summary>
	public override string ToString() => _bytes == null ? string.Empty : Convert.ToHexString( _bytes ).ToLowerInvariant();

	public static bool operator ==( Salt a, Salt b ) => a.Equals( b );

	public static bool operator !=( Salt a, Salt b ) => !a.Equals( b );
}
