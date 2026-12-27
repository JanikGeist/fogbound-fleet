using System.Text;
using Schiffe.Core.Fairness;

namespace Schiffe.Core.Tests;

[TestClass]
public class FairnessTests
{
	private static readonly byte[] Match = Encoding.UTF8.GetBytes( "match-1" );

	// Test fleet: ship 0 = (0,0),(1,0); ship 1 = (5,5).
	private static readonly byte[][] Placements =
	{
		new byte[] { 1, 0, 0, 2, 0 },
		new byte[] { 2, 5, 5, 1, 0 },
	};

	// Fake test encoding: [class, x, y, length, horizontal(0)/vertical(1)]; length 0 = malformed.
	private static IReadOnlyList<(int X, int Y)>? FakeCells( byte[] b )
	{
		if ( b.Length != 5 || b[3] == 0 )
			return null;
		var cells = new List<(int, int)>();
		for ( var i = 0; i < b[3]; i++ )
			cells.Add( b[4] == 0 ? (b[1] + i, b[2]) : (b[1], b[2] + i) );
		return cells;
	}

	private static (FleetCommitments Commitments, List<RevealedShip> Reveals) MakeFleet( int seat = 0, ulong seed = 1, byte[][]? placements = null )
	{
		placements ??= Placements;
		var c = FleetCommitments.Create( Match, seat, placements, new DeterministicByteSource( seed ), out var salts );
		var reveals = new List<RevealedShip>();
		for ( var i = 0; i < placements.Length; i++ )
			reveals.Add( new RevealedShip( i, placements[i], salts[i] ) );
		return (c, reveals);
	}

	private static VerificationResult Check( FleetCommitments c, List<RevealedShip> reveals, params AnswerRecord[] answers )
		=> AnswerLog.Verify( Match, 0, c, reveals, answers, FakeCells );

	private static AnswerRecord Miss( int x, int y ) => new( x, y, ShotOutcomeKind.Miss );
	private static AnswerRecord Hit( int x, int y ) => new( x, y, ShotOutcomeKind.Hit );
	private static AnswerRecord Sunk( int x, int y, int ship ) => new( x, y, ShotOutcomeKind.Sunk, ship );

	// ---- hashing -------------------------------------------------------

	[TestMethod]
	public void Sha256_NistVectors()
	{
		Assert.AreEqual( "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
			Convert.ToHexString( Sha256.Hash( Encoding.ASCII.GetBytes( "abc" ) ) ).ToLowerInvariant() );
		Assert.AreEqual( "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
			Convert.ToHexString( Sha256.Hash( ReadOnlySpan<byte>.Empty ) ).ToLowerInvariant() );
	}

	[TestMethod]
	public void CommitmentAndSalt_ValueSemantics()
	{
		var a = new Commitment( Sha256.Hash( new byte[] { 1 } ) );
		var b = Commitment.FromHex( a.ToString() );
		Assert.AreEqual( a, b );
		Assert.IsTrue( a == b );
		Assert.IsFalse( a != b );
		Assert.AreEqual( a.GetHashCode(), b.GetHashCode() );
		Assert.AreEqual( 64, a.ToString().Length );
		Assert.IsTrue( a.Equals( (object)b ) );
		Assert.IsFalse( a.Equals( "x" ) );
		Assert.IsFalse( default( Commitment ).IsValid );
		Assert.AreEqual( "", default( Commitment ).ToString() );
		Assert.AreEqual( 0, default( Commitment ).GetHashCode() );
		Assert.ThrowsExactly<ArgumentException>( () => new Commitment( new byte[3] ) );

		var s1 = Salt.Generate( new DeterministicByteSource( 5 ) );
		var s2 = Salt.Generate( new DeterministicByteSource( 5 ) );
		var s3 = Salt.Generate( new DeterministicByteSource( 6 ) );
		Assert.AreEqual( s1, s2 );
		Assert.AreNotEqual( s1, s3 );
		Assert.IsTrue( s1 == s2 );
		Assert.IsTrue( s1 != s3 );
		Assert.IsTrue( s1.Equals( (object)s2 ) );
		Assert.AreEqual( s1.GetHashCode(), s2.GetHashCode() );
		Assert.AreEqual( 32, s1.ToString().Length );
		Assert.IsFalse( default( Salt ).IsValid );
		Assert.AreEqual( "", default( Salt ).ToString() );
		Assert.AreEqual( 0, default( Salt ).GetHashCode() );
		Assert.ThrowsExactly<ArgumentException>( () => new Salt( new byte[3] ) );
	}

	[TestMethod]
	public void Encoding_IsUnambiguous()
	{
		// Moving a byte between matchId and placement must change the commitment (length prefixes).
		var salt = Salt.Generate( new DeterministicByteSource( 1 ) );
		var c1 = FleetCommitments.Compute( new byte[] { 1, 2 }, 0, 0, new byte[] { 3 }, salt );
		var c2 = FleetCommitments.Compute( new byte[] { 1 }, 0, 0, new byte[] { 2, 3 }, salt );
		Assert.AreNotEqual( c1, c2 );
	}

	[TestMethod]
	public void Commitments_Deterministic_KnownAnswer()
	{
		var (a, _) = MakeFleet();
		var (b, _) = MakeFleet();
		Assert.AreEqual( a[0], b[0] );
		Assert.AreNotEqual( a[0], a[1] );
		Assert.AreEqual( 2, a.Count );
		Assert.AreEqual( 2, a.All.Count );
		var copy = FleetCommitments.FromPublished( a.All );
		Assert.AreEqual( a[1], copy[1] );
	}

	[TestMethod]
	public void Create_RejectsBadInput()
	{
		Assert.ThrowsExactly<ArgumentException>( () => FleetCommitments.Create( Match, 0, Placements, new Salt[1] ) );
		Assert.ThrowsExactly<ArgumentException>( () => FleetCommitments.Compute( Match, 0, 0, Placements[0], default ) );
	}

	[TestMethod]
	public void Verify_SingleShip()
	{
		var (c, r) = MakeFleet();
		Assert.IsTrue( c.Verify( Match, 0, 1, r[1].CanonicalBytes, r[1].Salt ) );
		Assert.IsFalse( c.Verify( Match, 0, 5, r[1].CanonicalBytes, r[1].Salt ) );
		Assert.IsFalse( c.Verify( Match, 0, -1, r[1].CanonicalBytes, r[1].Salt ) );
		Assert.IsFalse( c.Verify( Match, 0, 1, r[1].CanonicalBytes, default ) );
	}

	// ---- cheating: commitments ---------------------------------------------

	[TestMethod]
	public void Cheat_WrongShipRevealed()
	{
		var (c, r) = MakeFleet();
		Assert.IsFalse( c.Verify( Match, 0, 0, r[1].CanonicalBytes, r[1].Salt ) );
		var swapped = new List<RevealedShip> { r[0] with { Index = 1 }, r[1] with { Index = 0 } };
		Assert.AreEqual( VerificationKind.CommitmentMismatch, Check( c, swapped ).Kind );
	}

	[TestMethod]
	public void Cheat_SaltSwapped()
	{
		var (c, r) = MakeFleet();
		r[0] = r[0] with { Salt = r[1].Salt };
		var res = Check( c, r );
		Assert.AreEqual( VerificationKind.CommitmentMismatch, res.Kind );
		Assert.AreEqual( 0, res.Index );
	}

	[TestMethod]
	public void Cheat_PlacementChangedAfterCommit()
	{
		var (c, r) = MakeFleet();
		r[1] = r[1] with { CanonicalBytes = new byte[] { 2, 6, 5, 1, 0 } };
		var res = Check( c, r );
		Assert.AreEqual( VerificationKind.CommitmentMismatch, res.Kind );
		Assert.AreEqual( 1, res.Index );
	}

	[TestMethod]
	public void Cheat_RefusesToReveal()
	{
		var (c, r) = MakeFleet();
		r.RemoveAt( 1 );
		var res = Check( c, r );
		Assert.AreEqual( VerificationKind.MissingReveal, res.Kind );
		Assert.AreEqual( 1, res.Index );
	}

	[TestMethod]
	public void Cheat_DuplicateOrOutOfRangeReveal()
	{
		var (c, r) = MakeFleet();
		Assert.AreEqual( VerificationKind.MissingReveal, Check( c, new List<RevealedShip> { r[0], r[0] } ).Kind );
		Assert.AreEqual( VerificationKind.MissingReveal, Check( c, new List<RevealedShip> { r[0], r[1] with { Index = 9 } } ).Kind );
	}

	[TestMethod]
	public void Cheat_ReplayedCommitmentFromOtherMatchOrSeat()
	{
		var (c, r) = MakeFleet();
		var otherMatch = Encoding.UTF8.GetBytes( "match-2" );
		Assert.AreEqual( VerificationKind.CommitmentMismatch, AnswerLog.Verify( otherMatch, 0, c, r, Array.Empty<AnswerRecord>(), FakeCells ).Kind );
		Assert.AreEqual( VerificationKind.CommitmentMismatch, AnswerLog.Verify( Match, 1, c, r, Array.Empty<AnswerRecord>(), FakeCells ).Kind );
		// Same salts and placements, other seat: different commitment.
		var (other, _) = MakeFleet( seat: 1 );
		Assert.AreNotEqual( c[0], other[0] );
	}

	// ---- cheating: answers --------------------------------------------------

	[TestMethod]
	public void HonestLog_Verifies()
	{
		var (c, r) = MakeFleet();
		var res = Check( c, r, Miss( 3, 3 ), Hit( 0, 0 ), Sunk( 5, 5, 1 ), Sunk( 1, 0, 0 ) );
		Assert.IsTrue( res.IsOk );
		Assert.AreEqual( VerificationResult.Ok, res );
	}

	[TestMethod]
	public void Cheat_LyingMissOnHitCell()
	{
		var (c, r) = MakeFleet();
		var res = Check( c, r, Miss( 0, 0 ) );
		Assert.AreEqual( VerificationKind.LyingAnswer, res.Kind );
		Assert.AreEqual( (0, 0), res.Coord );
		Assert.AreEqual( ShotOutcomeKind.Miss, res.Claimed );
		Assert.AreEqual( ShotOutcomeKind.Hit, res.Actual );
	}

	[TestMethod]
	public void Cheat_FakeHitOnEmptyCell()
	{
		var (c, r) = MakeFleet();
		Assert.AreEqual( VerificationKind.LyingAnswer, Check( c, r, Hit( 9, 9 ) ).Kind );
		Assert.AreEqual( VerificationKind.LyingAnswer, Check( c, r, Sunk( 9, 9, 0 ) ).Kind );
	}

	[TestMethod]
	public void Cheat_SunkWrongShip()
	{
		var (c, r) = MakeFleet();
		Assert.AreEqual( VerificationKind.LyingAnswer, Check( c, r, Sunk( 5, 5, 0 ) ).Kind );
	}

	[TestMethod]
	public void Cheat_SunkEarly()
	{
		var (c, r) = MakeFleet();
		var res = Check( c, r, Sunk( 0, 0, 0 ) );
		Assert.AreEqual( VerificationKind.SunkTooEarly, res.Kind );
		Assert.AreEqual( 0, res.Index );
	}

	[TestMethod]
	public void Cheat_SunkLate()
	{
		var (c, r) = MakeFleet();
		var res = Check( c, r, Hit( 0, 0 ), Hit( 1, 0 ) );
		Assert.AreEqual( VerificationKind.SunkTooLate, res.Kind );
		Assert.AreEqual( 0, res.Index );
	}

	[TestMethod]
	public void Cheat_DuplicateShotAnswered()
	{
		var (c, r) = MakeFleet();
		Assert.AreEqual( VerificationKind.DuplicateShot, Check( c, r, Miss( 3, 3 ), Miss( 3, 3 ) ).Kind );
	}

	// ---- rules --------------------------------------------------------------

	[TestMethod]
	public void RulesCallback_IsHonoured()
	{
		var (c, r) = MakeFleet();
		var none = Array.Empty<AnswerRecord>();
		Assert.AreEqual( VerificationKind.RulesViolation, AnswerLog.Verify( Match, 0, c, r, none, FakeCells, _ => false ).Kind );
		Assert.IsTrue( AnswerLog.Verify( Match, 0, c, r, none, FakeCells, fleet => fleet.Count == 2 ).IsOk );
	}

	[TestMethod]
	public void OverlappingOrEmptyShips_AreRulesViolations()
	{
		var (c, r) = MakeFleet( placements: new[] { new byte[] { 1, 0, 0, 2, 0 }, new byte[] { 2, 1, 0, 1, 0 } } );
		Assert.AreEqual( VerificationKind.RulesViolation, Check( c, r ).Kind );
		var (c2, r2) = MakeFleet( placements: new[] { new byte[] { 1, 0, 0, 2, 0 }, new byte[] { 2, 5, 5, 0, 0 } } );
		Assert.AreEqual( VerificationKind.RulesViolation, Check( c2, r2 ).Kind );
	}

	// ---- coin toss ----------------------------------------------------------

	private static byte[] Nonce( byte first )
	{
		var n = new byte[CoinToss.NonceSize];
		n[0] = first;
		n[1] = 77;
		return n;
	}

	[TestMethod]
	public void CoinToss_HappyPath_BothOrders()
	{
		foreach ( var order in new[] { new[] { 0, 1 }, new[] { 1, 0 } } )
		{
			var t = new CoinToss();
			var n = new[] { Nonce( 0b10 ), Nonce( 0b11 ) }; // xor = 1 -> seat 1 starts
			foreach ( var s in order )
				Assert.AreEqual( CoinTossStatus.Ok, t.SubmitCommit( s, CoinToss.CreateCommitment( n[s] ) ) );
			Assert.IsTrue( t.BothCommitted );
			Assert.IsFalse( t.IsComplete );
			Assert.AreEqual( CoinTossStatus.Ok, t.SubmitReveal( 1, n[1] ) );
			Assert.AreEqual( CoinTossStatus.Ok, t.SubmitReveal( 0, n[0] ) );
			Assert.IsTrue( t.IsComplete );
			Assert.AreEqual( 1, t.StartingSeat );
		}
	}

	[TestMethod]
	public void CoinToss_StartingSeatBit()
	{
		Assert.AreEqual( 0, Toss( 0b10, 0b00 ) ); // only bit 0 matters
		Assert.AreEqual( 0, Toss( 0b11, 0b01 ) );
		Assert.AreEqual( 1, Toss( 0b01, 0b00 ) );
		Assert.AreEqual( 1, Toss( 0b00, 0b11 ) );
	}

	private static int Toss( byte a, byte b )
	{
		var t = new CoinToss();
		t.SubmitCommit( 0, CoinToss.CreateCommitment( Nonce( a ) ) );
		t.SubmitCommit( 1, CoinToss.CreateCommitment( Nonce( b ) ) );
		t.SubmitReveal( 0, Nonce( a ) );
		t.SubmitReveal( 1, Nonce( b ) );
		return t.StartingSeat;
	}

	[TestMethod]
	public void CoinToss_RejectsMisuse()
	{
		var t = new CoinToss();
		var n = Nonce( 1 );
		var c = CoinToss.CreateCommitment( n );
		Assert.AreEqual( CoinTossStatus.InvalidSeat, t.SubmitCommit( 2, c ) );
		Assert.AreEqual( CoinTossStatus.InvalidSeat, t.SubmitReveal( -1, n ) );
		Assert.AreEqual( CoinTossStatus.InvalidCommitment, t.SubmitCommit( 0, default ) );
		Assert.AreEqual( CoinTossStatus.Ok, t.SubmitCommit( 0, c ) );
		Assert.AreEqual( CoinTossStatus.DuplicateCommit, t.SubmitCommit( 0, c ) );
		Assert.AreEqual( CoinTossStatus.RevealTooEarly, t.SubmitReveal( 0, n ) );
		Assert.ThrowsExactly<InvalidOperationException>( () => t.StartingSeat );
		t.SubmitCommit( 1, CoinToss.CreateCommitment( Nonce( 2 ) ) );
		Assert.AreEqual( CoinTossStatus.BadNonceLength, t.SubmitReveal( 0, new byte[3] ) );
		Assert.AreEqual( CoinTossStatus.Ok, t.SubmitReveal( 0, n ) );
		Assert.AreEqual( CoinTossStatus.DuplicateReveal, t.SubmitReveal( 0, n ) );
	}

	[TestMethod]
	public void Cheat_CoinTossRevealMismatch()
	{
		var t = new CoinToss();
		t.SubmitCommit( 0, CoinToss.CreateCommitment( Nonce( 1 ) ) );
		t.SubmitCommit( 1, CoinToss.CreateCommitment( Nonce( 2 ) ) );
		Assert.AreEqual( CoinTossStatus.RevealMismatch, t.SubmitReveal( 1, Nonce( 3 ) ) );
		Assert.IsFalse( t.IsComplete );
		// A failed reveal does not lock the seat out of a correct retry.
		Assert.AreEqual( CoinTossStatus.Ok, t.SubmitReveal( 1, Nonce( 2 ) ) );
	}

	[TestMethod]
	public void CreateNonce_UsesSource()
	{
		var a = CoinToss.CreateNonce( new DeterministicByteSource( 3 ) );
		var b = CoinToss.CreateNonce( new DeterministicByteSource( 3 ) );
		CollectionAssert.AreEqual( a, b );
		Assert.AreEqual( CoinToss.NonceSize, a.Length );
	}
}
