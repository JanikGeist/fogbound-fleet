using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

[TestClass]
public class OnlineCodecTests
{
	private static Commitment C( byte b ) => new( Enumerable.Repeat( b, 32 ).ToArray() );

	private static Salt S( byte b ) => new( Enumerable.Repeat( b, 16 ).ToArray() );

	private static List<OnlineMessage> Samples()
	{
		var rules = RuleSetPresets.FullFleet();
		rules.TurnTimerSeconds = 45;
		rules.PlacementTimerSeconds = 90;
		return new List<OnlineMessage>
		{
			new Hello( OnlineProtocol.Version ),
			new MatchConfigMessage( "match-é", "archipelago", rules, ulong.MaxValue ),
			new MatchConfigMessage( "m", "open_sea", RuleSetPresets.Salvo(), 0 ),
			new FleetCommitmentMessage( new[] { C( 1 ), C( 2 ), C( 3 ) } ),
			new CoinTossCommit( C( 9 ) ),
			new CoinTossReveal( new byte[16] ),
			new Fire( 7, new[] { new Coord( 0, 0 ), new Coord( 9, 3 ) } ),
			new Answer( new Coord( 1, 2 ), ShotOutcome.Miss, 5 ),
			new Answer( new Coord( 1, 2 ), ShotOutcome.Hit, 5 ),
			new Answer( new Coord( 1, 2 ), ShotOutcome.Sunk, 4, "carrier" ),
			new Answer( new Coord( 1, 2 ), ShotOutcome.Sunk, 4, null, new SunkReveal( 2, new byte[] { 1, 2, 3 }, S( 4 ) ) ),
			new FinalReveal( new[] { new RevealedShip( 0, new byte[] { 9, 9 }, S( 1 ) ), new RevealedShip( 1, new byte[] { 8 }, S( 2 ) ) } ),
			new Verdict( 1, OnlineEndReason.Cheating, 0 ),
			new Verdict( -1, OnlineEndReason.VersionMismatch, -1 ),
			new Forfeit(),
			new FleetWithdraw(),
			new FleetWithdrawAccepted(),
			new RematchRequest(),
			new RematchAccept(),
			new Ping( 42 ),
			new TimeoutNotice( 1, 12, 2 ),
			new OrderMessage( 9, Schiffe.Core.Orders.FleetOrder.Aimed( Schiffe.Core.Orders.OrderKind.Torpedo, new Coord( 3, 4 ), 2 ), 3, 1 ),
			new OrderMessage( 9, Schiffe.Core.Orders.FleetOrder.Rapid( new Coord( 3, 4 ), new Coord( 0, 0 ) ), 1, null ),
			new ScanAnswer( 4 ),
			new OrderMessage( 9, Schiffe.Core.Orders.FleetOrder.Aimed( Schiffe.Core.Orders.OrderKind.Bracket, new Coord( 3, 4 ), 1 ), 4, 3 ),
			new OrderMessage( 9, Schiffe.Core.Orders.FleetOrder.Ping( new Coord( 3, 4 ) ), 3, 0 ),
			new SonarAnswer( new[] { 0, -1, 7 } ),
			new SonarAnswer( Array.Empty<int>() ),
			new ScanAnswer( 0, new[] { new Coord( 2, 2 ), new Coord( 5, 1 ) } ),
			new FleetCommitmentMessage( new[] { C( 1 ) }, C( 7 ) ),
			new DefenceAnswer( Array.Empty<Emplacement>() ),
			new DefenceAnswer( new[] { new Emplacement( EmplacementKind.TorpedoNet, new Coord( 2, 2 ) ), new Emplacement( EmplacementKind.ListeningPost, new Coord( 5, 1 ) ) } ),
			new AreaAnswer( 7 ),
			new AdminMessage( 4, new AdminCommand( 1, AdminAction.ReadyOrders ) ),
			new AdminMessage( 4, new AdminCommand( 1, AdminAction.ForgetArea, Ship: new ShipClassId( "frigate" ) ), new ShipMove( 2, new Coord( 3, 4 ), Orientation.Vertical ) ),
			new AdminSeen(),
			new AdminRefused(),
			new FleetShown( new[] { new ShipPlacement( new ShipClassId( "frigate" ), new Coord( 1, 0 ), Orientation.Vertical, 3 ) }, new[] { new Emplacement( EmplacementKind.Mine, new Coord( 0, 3 ) ) } ),
			new AdminMessage( 4, new AdminCommand( 0, AdminAction.Repair, new[] { new Coord( 1, 2 ) }, null, 5, new ShipClassId( "frigate" ) ) ),
			new AdminMessage( 4, new AdminCommand( 0, AdminAction.Shell, new[] { new Coord( 1, 2 ) }, ShotResult.Sunk( new ShipClassId( "frigate" ), new ShipPlacement( new ShipClassId( "frigate" ), new Coord( 1, 0 ), Orientation.Vertical, 3 ) ), 4 ) ),
			new AdminMessage( 4, new AdminCommand( 0, AdminAction.Shell, new[] { new Coord( 1, 2 ) }, ShotResult.Destroyed( EmplacementKind.TorpedoNet ), 4 ) ),
			new Answer( new Coord( 1, 2 ), ShotOutcome.Destroyed, 5, Emplacement: EmplacementKind.TorpedoNet ),
			new Answer( new Coord( 1, 2 ), ShotOutcome.Mine, 5 ),
			new FinalReveal( new[] { new RevealedShip( 0, new byte[] { 9, 9 }, S( 1 ) ) }, new EmplacementReveal( new[] { new Emplacement( EmplacementKind.Mine, new Coord( 0, 3 ) ) }, S( 3 ) ) ),
		};
	}

	[TestMethod]
	public void EveryMessageRoundTripsToIdenticalBytes()
	{
		foreach ( var m in Samples() )
		{
			var bytes = MessageCodec.Encode( m );
			Assert.IsTrue( MessageCodec.TryDecode( bytes, out var back ), m.GetType().Name );
			Assert.AreEqual( m.GetType(), back!.GetType() );
			CollectionAssert.AreEqual( bytes, MessageCodec.Encode( back ), m.GetType().Name );
		}
	}

	[TestMethod]
	public void DecodedConfigKeepsTheRules()
	{
		var rules = RuleSetPresets.FullFleet();
		rules.TurnTimerSeconds = 45;
		var decoded = (MatchConfigMessage)Decode( new MatchConfigMessage( "id", "atoll", rules, 77 ) );
		Assert.AreEqual( "id", decoded.MatchId );
		Assert.AreEqual( "atoll", decoded.MapId );
		Assert.AreEqual( 77UL, decoded.CosmeticSeed );
		Assert.AreEqual( rules.ShipCount, decoded.Rules.ShipCount );
		Assert.AreEqual( rules.Adjacency, decoded.Rules.Adjacency );
		Assert.IsTrue( decoded.Rules.ExtraShotOnHit );
		Assert.AreEqual( 45, decoded.Rules.TurnTimerSeconds );
		Assert.IsNull( decoded.Rules.PlacementTimerSeconds );
		Assert.IsTrue( decoded.Rules.IsValid );
		Assert.IsFalse( decoded.Rules.Emplacements );
		Assert.IsTrue( ((MatchConfigMessage)Decode( new MatchConfigMessage( "id", "atoll", RuleSetPresets.FleetOrders(), 1 ) )).Rules.Emplacements );
	}

	[TestMethod]
	public void EmplacementLimitsAreEnforced()
	{
		var tooMany = Enumerable.Range( 0, Emplacements.PerSide + 1 ).Select( i => new Emplacement( EmplacementKind.TorpedoNet, new Coord( i, 0 ) ) ).ToArray();
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new DefenceAnswer( tooMany ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new DefenceAnswer( new[] { new Emplacement( (EmplacementKind)8, new Coord( 0, 0 ) ) } ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new ScanAnswer( 0, tooMany.Select( e => e.Cell ).ToArray() ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new AreaAnswer( Quarters.Count ) ), out _ ) );
	}

	[TestMethod]
	public void ChosenFleetsAndSonarAnswersKeepTheirValues()
	{
		var rules = RuleSetPresets.FullFleet();
		Assert.IsFalse( ((MatchConfigMessage)Decode( new MatchConfigMessage( "id", "atoll", rules, 1 ) )).Rules.ChooseShips );
		rules.ChooseShips = true;
		Assert.IsTrue( ((MatchConfigMessage)Decode( new MatchConfigMessage( "id", "atoll", rules, 1 ) )).Rules.ChooseShips );

		CollectionAssert.AreEqual( new[] { 0, -1, 7 }, ((SonarAnswer)Decode( new SonarAnswer( new[] { 0, -1, 7 } ) )).Distances.ToArray() );
		var bytes = MessageCodec.Encode( new SonarAnswer( new[] { 3 } ) );
		Assert.IsFalse( MessageCodec.TryDecode( bytes[..^1], out _ ), "cut off" );
		Assert.IsFalse( MessageCodec.TryDecode( bytes.Append( (byte)0 ).ToArray(), out _ ), "too long" );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new SonarAnswer( new int[OnlineProtocol.MaxShips + 1] ) ), out _ ) );
		var unknown = new OrderMessage( 9, new Schiffe.Core.Orders.FleetOrder( Schiffe.Core.Orders.OrderKind.Sonar + 1, new Coord( 0, 0 ), 0, Array.Empty<Coord>() ), 3, 0 );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( unknown ), out _ ), "no such order" );
	}

	private static OnlineMessage Decode( OnlineMessage m )
	{
		Assert.IsTrue( MessageCodec.TryDecode( MessageCodec.Encode( m ), out var back ) );
		return back!;
	}

	[TestMethod]
	public void TruncationsAndTrailingBytesAreRefused()
	{
		foreach ( var m in Samples() )
		{
			var bytes = MessageCodec.Encode( m );
			for ( var len = 0; len < bytes.Length; len++ )
			{
				Assert.IsFalse( MessageCodec.TryDecode( bytes.AsSpan( 0, len ), out var x ), $"{m.GetType().Name} cut to {len}" );
				Assert.IsNull( x );
			}

			Assert.IsFalse( MessageCodec.TryDecode( bytes.Append( (byte)0 ).ToArray(), out _ ), m.GetType().Name + " + trailing" );
		}
	}

	[TestMethod]
	public void GarbageNeverThrows()
	{
		var rng = new DeterministicRng( 99 );
		for ( var i = 0; i < 20000; i++ )
		{
			var bytes = new byte[rng.NextInt( 80 )];
			for ( var j = 0; j < bytes.Length; j++ )
			{
				bytes[j] = (byte)rng.NextInt( 256 );
			}

			if ( bytes.Length > 0 && i % 2 == 0 )
			{
				bytes[0] = (byte)(1 + rng.NextInt( 28 )); // plausible tag to get deeper into the decoder
			}

			MessageCodec.TryDecode( bytes, out _ );
		}

		// Mutating valid messages byte by byte must not throw either.
		foreach ( var m in Samples() )
		{
			var bytes = MessageCodec.Encode( m );
			for ( var i = 0; i < bytes.Length; i++ )
			{
				foreach ( var v in new byte[] { 0, 1, 2, 0x7F, 0xFF } )
				{
					var copy = bytes.ToArray();
					copy[i] = v;
					MessageCodec.TryDecode( copy, out _ );
				}
			}
		}
	}

	[TestMethod]
	public void LimitsAreEnforced()
	{
		Assert.IsFalse( MessageCodec.TryDecode( ReadOnlySpan<byte>.Empty, out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( new byte[OnlineProtocol.MaxMessageBytes + 1], out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( new byte[] { 0 }, out _ ), "tag 0" );
		Assert.IsFalse( MessageCodec.TryDecode( new byte[] { 99 }, out _ ), "unknown tag" );

		var tooMany = Enumerable.Repeat( new Coord( 1, 1 ), OnlineProtocol.MaxShips + 1 ).ToArray();
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new Fire( 1, tooMany ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new Fire( 1, new[] { new Coord( 5000, 0 ) } ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new Fire( 1, new[] { new Coord( 0, int.MinValue ) } ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new Answer( new Coord( 0, 0 ), (ShotOutcome)7, 1 ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new Verdict( 5, OnlineEndReason.Forfeit, 0 ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new Verdict( 0, OnlineEndReason.Forfeit, 9 ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new Verdict( 0, (OnlineEndReason)99, 0 ) ), out _ ) );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new MatchConfigMessage( "", "open_sea", RuleSetPresets.Classic(), 1 ) ), out _ ), "empty id" );
	}

	[TestMethod]
	public void MalformedFieldsAreRefused()
	{
		// invalid UTF-8 in a string
		var cfg = MessageCodec.Encode( new MatchConfigMessage( "ab", "open_sea", RuleSetPresets.Classic(), 1 ) );
		var bad = cfg.ToArray();
		bad[3] = 0xFF;
		bad[4] = 0xFE;
		Assert.IsFalse( MessageCodec.TryDecode( bad, out _ ) );

		// Answer flag bits beyond the three defined ones
		var answer = MessageCodec.Encode( new Answer( new Coord( 0, 0 ), ShotOutcome.Hit, 1 ) );
		answer[^1] = 8;
		Assert.IsFalse( MessageCodec.TryDecode( answer, out _ ) );

		// rule fields: bool, enum, timer, ship length out of range
		var rulesBytes = MessageCodec.Encode( new MatchConfigMessage( "a", "b", RuleSetPresets.Classic(), 1 ) );
		for ( var i = 0; i < rulesBytes.Length - 8; i++ )
		{
			var copy = rulesBytes.ToArray();
			copy[i] = 0xEE;
			MessageCodec.TryDecode( copy, out _ ); // all positions: never throws, usually false
		}

		var weird = RuleSetPresets.Classic();
		weird.TurnTimerSeconds = 100000;
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new MatchConfigMessage( "a", "b", weird, 1 ) ), out _ ) );
		var longShip = RuleSetPresets.Classic();
		longShip.Fleet[0] = new FleetEntry( new Schiffe.Core.Fleets.ShipClassDef( "x", 65 ), 1 );
		Assert.IsFalse( MessageCodec.TryDecode( MessageCodec.Encode( new MatchConfigMessage( "a", "b", longShip, 1 ) ), out _ ) );
	}

	[TestMethod]
	public void EncodeRejectsWhatDoesNotFit()
	{
		Assert.ThrowsExactly<ArgumentException>( () => MessageCodec.Encode( new UnknownMessage() ) );
		Assert.ThrowsExactly<ArgumentException>( () => MessageCodec.Encode( new MatchConfigMessage( new string( 'x', 100 ), "m", RuleSetPresets.Classic(), 1 ) ) );
		Assert.ThrowsExactly<ArgumentException>( () => MessageCodec.Encode( new CoinTossReveal( new byte[300] ) ) );
		Assert.ThrowsExactly<ArgumentException>( () => MessageCodec.Encode( new Hello( 70000 ) ) );
		Assert.ThrowsExactly<ArgumentException>( () => MessageCodec.Encode( new Fire( 1, Enumerable.Repeat( new Coord( 0, 0 ), 300 ).ToArray() ) ) );
	}

	private sealed record UnknownMessage : OnlineMessage;

	[TestMethod]
	public void HelloFormatIsFrozen()
	{
		// A future protocol version must still be able to say hello to us, so this encoding may never change.
		CollectionAssert.AreEqual( new byte[] { 1, 0, 1 }, MessageCodec.Encode( new Hello( 1 ) ) );
	}

	[TestMethod]
	public void ManualClockOnlyMovesForward()
	{
		var clock = new ManualClock();
		clock.Advance( 2.5 );
		Assert.AreEqual( 2.5, clock.Seconds );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => clock.Advance( -1 ) );
	}
}
