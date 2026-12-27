#nullable enable

using System;
using Schiffe.Core.Util;

namespace Schiffe.Core.Fairness;

/// <summary>
/// Injected source of random bytes. Online play gets a cryptographic implementation from the Game layer;
/// tests and offline modes use <see cref="DeterministicByteSource"/>. Core never owns a global RNG.
/// </summary>
public interface IRandomBytes
{
	/// <summary>Fills <paramref name="buffer"/> with random bytes.</summary>
	void Fill( Span<byte> buffer );
}

/// <summary>Seeded, reproducible <see cref="IRandomBytes"/>. NOT cryptographically secure: tests and offline only.</summary>
public sealed class DeterministicByteSource : IRandomBytes
{
	private readonly DeterministicRng _rng;

	/// <summary>Creates a source from a seed.</summary>
	public DeterministicByteSource( ulong seed, ulong stream = 0 ) => _rng = new DeterministicRng( seed, stream );

	/// <inheritdoc />
	public void Fill( Span<byte> buffer )
	{
		for ( var i = 0; i < buffer.Length; i++ )
		{
			buffer[i] = (byte)(_rng.NextUInt() >> 24);
		}
	}
}
