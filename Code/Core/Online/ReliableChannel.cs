#nullable enable

using System;
using System.Collections.Generic;

namespace Schiffe.Core.Online;

/// <summary>
/// A tiny reliable, ordered, duplicate-free message channel on top of an unreliable or merely "mostly reliable" datagram
/// transport (architecture §6.3). The protocol needs in-order delivery with nothing lost; this layer guarantees it even if
/// the engine's RPCs drop frames (for example while a peer's scene is still loading), reorder them or deliver them twice.
/// <para>
/// Every payload gets a sequence number; the receiver releases payloads strictly in sequence order and acknowledges the next
/// number it expects; the sender repeats unacknowledged frames every <see cref="ResendSeconds"/>. Pure and clock-injected:
/// call <see cref="Poll"/> a few times per second and carry the returned frames, feed received frames to
/// <see cref="Receive"/>.
/// </para>
/// Frame: <c>kind(1) seq(4 BE) ack(4 BE) payload…</c>; kind 1 = data, kind 2 = ack only (no payload, seq ignored).
/// </summary>
public sealed class ReliableChannel
{
	/// <summary>Size of the frame header in bytes.</summary>
	public const int HeaderBytes = 9;

	/// <summary>Most unacknowledged payloads we keep before the channel counts as broken.</summary>
	public const int MaxUnacked = 4096;

	/// <summary>Furthest ahead of the next expected sequence number a frame may be buffered.</summary>
	public const int ReceiveWindow = 1024;

	private const byte KindData = 1;
	private const byte KindAck = 2;

	private readonly IClock _clock;
	private readonly SortedDictionary<uint, Pending> _unacked = new();
	private readonly Dictionary<uint, byte[]> _early = new();
	private uint _nextSend;
	private uint _nextExpected;
	private bool _ackOwed;

	private sealed class Pending
	{
		public byte[] Payload = Array.Empty<byte>();
		public double LastSent = double.NegativeInfinity;
	}

	/// <summary>Creates a channel; both ends start at sequence 0.</summary>
	public ReliableChannel( IClock clock, double resendSeconds = 0.5 )
	{
		_clock = clock;
		ResendSeconds = resendSeconds;
	}

	/// <summary>How long a frame waits for its acknowledgement before it is sent again.</summary>
	public double ResendSeconds { get; }

	/// <summary>Payloads sent but not yet acknowledged.</summary>
	public int Unacked => _unacked.Count;

	/// <summary>True if more than <see cref="MaxUnacked"/> payloads piled up: the peer is gone for good.</summary>
	public bool Broken { get; private set; }

	/// <summary>Queues a payload for delivery; it goes out with the next <see cref="Poll"/>.</summary>
	public void Enqueue( byte[] payload )
	{
		if ( Broken )
		{
			return;
		}

		if ( _unacked.Count >= MaxUnacked )
		{
			Broken = true;
			return;
		}

		_unacked[_nextSend++] = new Pending { Payload = payload };
	}

	/// <summary>Frames to put on the wire now: new payloads, due repeats, or a bare acknowledgement if one is owed.</summary>
	public IReadOnlyList<byte[]> Poll()
	{
		var now = _clock.Seconds;
		var frames = new List<byte[]>();
		foreach ( var (seq, pending) in _unacked )
		{
			if ( now - pending.LastSent >= ResendSeconds )
			{
				pending.LastSent = now;
				frames.Add( Build( KindData, seq, pending.Payload ) );
				_ackOwed = false;
			}
		}

		if ( _ackOwed )
		{
			frames.Add( Build( KindAck, 0, Array.Empty<byte>() ) );
			_ackOwed = false;
		}

		return frames;
	}

	/// <summary>
	/// Takes a frame from the wire. Payloads that are now deliverable (this one and any buffered successors) are appended to
	/// <paramref name="delivered"/> in order. False if the frame is malformed (nothing is changed).
	/// </summary>
	public bool Receive( ReadOnlySpan<byte> frame, List<byte[]> delivered )
	{
		if ( frame.Length < HeaderBytes || (frame[0] != KindData && frame[0] != KindAck) )
		{
			return false;
		}

		var ack = ReadUInt( frame.Slice( 5, 4 ) );
		if ( (int)(ack - _nextSend) > 0 )
		{
			return false; // acknowledges something never sent
		}

		while ( _unacked.Count > 0 )
		{
			var first = FirstKey();
			if ( (int)(first - ack) >= 0 )
			{
				break;
			}

			_unacked.Remove( first );
		}

		if ( frame[0] == KindAck )
		{
			return true;
		}

		var seq = ReadUInt( frame.Slice( 1, 4 ) );
		_ackOwed = true;
		var distance = (int)(seq - _nextExpected);
		if ( distance < 0 || distance >= ReceiveWindow )
		{
			return true; // duplicate of something already delivered, or absurdly far ahead
		}

		if ( distance > 0 )
		{
			_early.TryAdd( seq, frame.Slice( HeaderBytes ).ToArray() );
			return true;
		}

		delivered.Add( frame.Slice( HeaderBytes ).ToArray() );
		_nextExpected++;
		while ( _early.Remove( _nextExpected, out var next ) )
		{
			delivered.Add( next );
			_nextExpected++;
		}

		return true;
	}

	private uint FirstKey()
	{
		foreach ( var key in _unacked.Keys )
		{
			return key;
		}

		throw new InvalidOperationException();
	}

	private byte[] Build( byte kind, uint seq, byte[] payload )
	{
		var frame = new byte[HeaderBytes + payload.Length];
		frame[0] = kind;
		WriteUInt( frame, 1, seq );
		WriteUInt( frame, 5, _nextExpected );
		Array.Copy( payload, 0, frame, HeaderBytes, payload.Length );
		return frame;
	}

	private static void WriteUInt( byte[] buffer, int at, uint value )
	{
		buffer[at] = (byte)(value >> 24);
		buffer[at + 1] = (byte)(value >> 16);
		buffer[at + 2] = (byte)(value >> 8);
		buffer[at + 3] = (byte)value;
	}

	private static uint ReadUInt( ReadOnlySpan<byte> bytes ) => ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
}
