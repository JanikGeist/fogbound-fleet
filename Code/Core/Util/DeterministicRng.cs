#nullable enable

using System;
using System.Collections.Generic;

namespace Schiffe.Core.Util;

/// <summary>
/// Deterministic PCG32 (XSH-RR) random number generator. The same seed and stream always yield the same sequence,
/// on every platform. Plain integer arithmetic only, so it is safe inside the s&amp;box sandbox.
/// </summary>
public sealed class DeterministicRng
{
	private const ulong Multiplier = 6364136223846793005UL;

	private ulong _state;
	private ulong _inc;

	/// <summary>Creates a generator. Matches the reference <c>pcg32_srandom(seed, seq)</c>.</summary>
	/// <param name="seed">Initial state seed.</param>
	/// <param name="stream">Stream (sequence) selector. Different streams are independent sequences.</param>
	public DeterministicRng( ulong seed, ulong stream = 0 )
	{
		_state = 0;
		_inc = (stream << 1) | 1UL;
		NextUInt();
		_state += seed;
		NextUInt();
	}

	private DeterministicRng( ulong state, ulong inc, bool _ )
	{
		_state = state;
		_inc = inc;
	}

	/// <summary>Returns the next uniformly distributed 32-bit value.</summary>
	public uint NextUInt()
	{
		var old = _state;
		_state = unchecked(old * Multiplier + _inc);
		var xorShifted = (uint)(((old >> 18) ^ old) >> 27);
		var rot = (int)(old >> 59);
		return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
	}

	/// <summary>Returns an unbiased integer in [0, <paramref name="maxExclusive"/>).</summary>
	public int NextInt( int maxExclusive )
	{
		if ( maxExclusive <= 0 )
		{
			throw new ArgumentOutOfRangeException( nameof( maxExclusive ), "must be positive" );
		}

		return (int)NextBounded( (uint)maxExclusive );
	}

	/// <summary>Returns an unbiased integer in [<paramref name="min"/>, <paramref name="max"/>).</summary>
	public int NextInt( int min, int max )
	{
		if ( max <= min )
		{
			throw new ArgumentOutOfRangeException( nameof( max ), "must be greater than min" );
		}

		var range = unchecked((uint)(max - min));
		return unchecked((int)((uint)min + NextBounded( range )));
	}

	/// <summary>Returns a double in [0, 1) with 53 bits of precision.</summary>
	public double NextDouble()
	{
		var hi = NextUInt() >> 5;
		var lo = NextUInt() >> 6;
		return ((hi * 67108864.0) + lo) / 9007199254740992.0;
	}

	/// <summary>Shuffles the list in place (Fisher-Yates).</summary>
	public void Shuffle<T>( IList<T> list )
	{
		for ( var i = list.Count - 1; i > 0; i-- )
		{
			var j = NextInt( i + 1 );
			(list[i], list[j]) = (list[j], list[i]);
		}
	}

	/// <summary>Captures the full generator state so it can be restored later with <see cref="FromState"/>.</summary>
	public (ulong State, ulong Inc) GetState() => (_state, _inc);

	/// <summary>Recreates a generator from a state captured with <see cref="GetState"/>.</summary>
	public static DeterministicRng FromState( (ulong State, ulong Inc) state ) => new( state.State, state.Inc, true );

	/// <summary>Returns an independent copy that continues with the same sequence as this generator.</summary>
	public DeterministicRng Clone() => new( _state, _inc, true );

	private uint NextBounded( uint bound )
	{
		var threshold = (0u - bound) % bound;
		while ( true )
		{
			var r = NextUInt();
			if ( r >= threshold )
			{
				return r % bound;
			}
		}
	}
}
