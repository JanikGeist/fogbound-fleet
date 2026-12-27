#nullable enable

using System;
using System.Security.Cryptography;

namespace Schiffe.Core.Fairness;

/// <summary>Thin wrapper over the platform SHA-256 (allowed in the s&amp;box sandbox, see ADR-0004).</summary>
public static class Sha256
{
	/// <summary>Size of a SHA-256 digest in bytes.</summary>
	public const int HashSize = 32;

	/// <summary>Hashes <paramref name="data"/> and returns the 32-byte digest.</summary>
	public static byte[] Hash( ReadOnlySpan<byte> data ) => SHA256.HashData( data );
}
