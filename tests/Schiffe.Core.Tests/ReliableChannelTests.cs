using Schiffe.Core.Online;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

[TestClass]
public class ReliableChannelTests
{
	private static byte[] P( int n ) => new[] { (byte)n, (byte)(n >> 8) };

	private static List<byte[]> Deliver( ReliableChannel to, IEnumerable<byte[]> frames )
	{
		var got = new List<byte[]>();
		foreach ( var f in frames )
		{
			Assert.IsTrue( to.Receive( f, got ) );
		}

		return got;
	}

	[TestMethod]
	public void InOrderDelivery()
	{
		var clock = new ManualClock();
		var a = new ReliableChannel( clock );
		var b = new ReliableChannel( clock );
		a.Enqueue( P( 1 ) );
		a.Enqueue( P( 2 ) );
		var got = Deliver( b, a.Poll() );
		Assert.AreEqual( 2, got.Count );
		CollectionAssert.AreEqual( P( 1 ), got[0] );
		CollectionAssert.AreEqual( P( 2 ), got[1] );
	}

	[TestMethod]
	public void LostFramesAreRepeatedUntilAcknowledged()
	{
		var clock = new ManualClock();
		var a = new ReliableChannel( clock, 0.5 );
		var b = new ReliableChannel( clock, 0.5 );
		a.Enqueue( P( 7 ) );
		a.Poll(); // lost
		Assert.AreEqual( 0, a.Poll().Count, "nothing is due yet" );
		clock.Advance( 0.6 );
		var got = Deliver( b, a.Poll() );
		Assert.AreEqual( 1, got.Count );
		Assert.AreEqual( 1, a.Unacked );
		Deliver( a, b.Poll() ); // the ack
		Assert.AreEqual( 0, a.Unacked );
		clock.Advance( 5 );
		Assert.AreEqual( 0, a.Poll().Count );
	}

	[TestMethod]
	public void ReorderedAndDuplicatedFramesAreDeliveredOnceInOrder()
	{
		var clock = new ManualClock();
		var a = new ReliableChannel( clock );
		var b = new ReliableChannel( clock );
		for ( var i = 0; i < 5; i++ )
		{
			a.Enqueue( P( i ) );
		}

		var frames = a.Poll().ToList();
		var shuffled = new[] { frames[3], frames[1], frames[1], frames[0], frames[4], frames[2], frames[0] };
		var got = Deliver( b, shuffled );
		Assert.AreEqual( 5, got.Count );
		for ( var i = 0; i < 5; i++ )
		{
			CollectionAssert.AreEqual( P( i ), got[i] );
		}
	}

	[TestMethod]
	public void RandomLossKeepsEveryPayloadInOrder()
	{
		var rng = new DeterministicRng( 5 );
		var clock = new ManualClock();
		var a = new ReliableChannel( clock, 0.25 );
		var b = new ReliableChannel( clock, 0.25 );
		var received = new List<byte[]>();
		var back = new List<byte[]>();
		const int Count = 200;
		var sent = 0;
		for ( var step = 0; step < 4000 && received.Count < Count; step++ )
		{
			if ( sent < Count && rng.NextInt( 3 ) == 0 )
			{
				a.Enqueue( P( sent++ ) );
			}

			foreach ( var f in a.Poll() )
			{
				if ( rng.NextInt( 10 ) < 4 )
				{
					continue; // lost
				}

				b.Receive( f, received );
				if ( rng.NextInt( 5 ) == 0 )
				{
					b.Receive( f, received ); // duplicated
				}
			}

			foreach ( var f in b.Poll() )
			{
				if ( rng.NextInt( 10 ) >= 4 )
				{
					a.Receive( f, back );
				}
			}

			clock.Advance( 0.1 );
		}

		Assert.AreEqual( Count, received.Count );
		for ( var i = 0; i < Count; i++ )
		{
			CollectionAssert.AreEqual( P( i ), received[i] );
		}
	}

	[TestMethod]
	public void MalformedFramesAreRefused()
	{
		var channel = new ReliableChannel( new ManualClock() );
		var sink = new List<byte[]>();
		Assert.IsFalse( channel.Receive( new byte[] { 1, 0, 0 }, sink ) );
		Assert.IsFalse( channel.Receive( new byte[] { 9, 0, 0, 0, 0, 0, 0, 0, 0 }, sink ) );
		Assert.IsFalse( channel.Receive( new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 5 }, sink ), "acks a frame that was never sent" );
		Assert.AreEqual( 0, sink.Count );
	}

	[TestMethod]
	public void FramesFarAheadAreIgnoredAndAPileUpBreaksTheChannel()
	{
		var clock = new ManualClock();
		var a = new ReliableChannel( clock );
		var b = new ReliableChannel( clock );
		for ( var i = 0; i < ReliableChannel.MaxUnacked + 5; i++ )
		{
			a.Enqueue( P( i ) );
		}

		Assert.IsTrue( a.Broken );
		var far = a.Poll().Last();
		var got = new List<byte[]>();
		Assert.IsTrue( b.Receive( far, got ) );
		Assert.AreEqual( 0, got.Count );
	}
}
