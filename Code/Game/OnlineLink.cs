#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Online;

namespace Schiffe.Game;

/// <summary>What a payload on the <see cref="OnlineLink"/> carries.</summary>
public enum LinkPayload : byte
{
	/// <summary>An encoded protocol message for the <c>OnlineSession</c> (prefixed with the round number).</summary>
	Protocol = 1,

	/// <summary>Host → guest: the <see cref="OnlineSetup"/> of a match (starts a round).</summary>
	Setup = 2,

	/// <summary>Guest → host: the guest's scene is ready; carries its <see cref="PlayerInfo"/>.</summary>
	Ready = 3,

	/// <summary>Guest → host, test sessions only: the guest's own view of how the match ended (net test).</summary>
	Report = 4,
}

/// <summary>
/// The engine-free end of the transport: a <see cref="ReliableChannel"/> that carries typed payloads. The engine part
/// (<c>MatchNet</c>) only moves the frames <see cref="Poll"/> returns over RPCs and feeds incoming frames to
/// <see cref="Receive"/>; everything else (ordering, repeats, duplicates, which payload is what) happens here and is tested
/// without an engine.
/// </summary>
public sealed class OnlineLink
{
	private readonly ReliableChannel _channel;
	private readonly List<byte[]> _scratch = new();

	/// <summary>Creates a link on <paramref name="clock"/>.</summary>
	public OnlineLink( IClock clock, double resendSeconds = 0.5 ) => _channel = new ReliableChannel( clock, resendSeconds );

	/// <summary>A payload arrived (in order, once).</summary>
	public event Action<LinkPayload, byte[]>? PayloadReceived;

	/// <summary>Frames that arrived but were not valid (counted for diagnostics).</summary>
	public int Malformed { get; private set; }

	/// <summary>Length of the last invalid frame (diagnostics), -1 if none.</summary>
	public int LastMalformedLength { get; private set; } = -1;

	/// <summary>First bytes of the last invalid frame as hex (diagnostics).</summary>
	public string LastMalformedHead { get; private set; } = "";

	/// <summary>Payloads not yet acknowledged by the other end.</summary>
	public int Unacked => _channel.Unacked;

	/// <summary>True if the other end stopped acknowledging for good.</summary>
	public bool Broken => _channel.Broken;

	/// <summary>Queues a payload.</summary>
	public void Send( LinkPayload kind, byte[] data )
	{
		var payload = new byte[data.Length + 1];
		payload[0] = (byte)kind;
		Array.Copy( data, 0, payload, 1, data.Length );
		_channel.Enqueue( payload );
	}

	/// <summary>Frames to put on the wire now.</summary>
	public IReadOnlyList<byte[]> Poll() => _channel.Poll();

	/// <summary>Takes a frame from the wire; delivers the payloads that became ready through <see cref="PayloadReceived"/>.</summary>
	public void Receive( byte[] frame )
	{
		_scratch.Clear();
		if ( !_channel.Receive( frame, _scratch ) )
		{
			Malformed++;
			LastMalformedLength = frame?.Length ?? -2;
			LastMalformedHead = frame is null ? "" : Convert.ToHexString( frame, 0, Math.Min( 12, frame.Length ) );
			return;
		}

		foreach ( var payload in _scratch.ToArray() )
		{
			if ( payload.Length == 0 || payload[0] is < (byte)LinkPayload.Protocol or > (byte)LinkPayload.Report )
			{
				Malformed++;
				continue;
			}

			var data = new byte[payload.Length - 1];
			Array.Copy( payload, 1, data, 0, data.Length );
			PayloadReceived?.Invoke( (LinkPayload)payload[0], data );
		}
	}
}
