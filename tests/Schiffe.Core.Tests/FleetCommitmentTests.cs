using System.Text;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Tests;

[TestClass]
public class FleetCommitmentTests
{
	private static readonly byte[] Match = Encoding.UTF8.GetBytes( "match-fc" );
	private static readonly GridShape Open = new( 10, 10 );

	private static ShipPlacement S( ShipClassDef def, int x, int y, Orientation o = Orientation.Horizontal, int? len = null )
		=> new( def.Id, new Coord( x, y ), o, len ?? def.Length );

	// Classic fleet, rows 0,2,4,6,8: legal with every adjacency rule.
	private static Fleet LegalFleet() => new( new[]
	{
		S( RuleSetPresets.Carrier, 0, 0 ), S( RuleSetPresets.Battleship, 0, 2 ), S( RuleSetPresets.Cruiser, 0, 4 ),
		S( RuleSetPresets.Submarine, 0, 6 ), S( RuleSetPresets.Destroyer, 0, 8 ),
	} );

	private static (FleetCommitments C, List<RevealedShip> R) Commit( Fleet f )
	{
		var c = FleetCommitment.Create( Match, 0, f, new DeterministicByteSource( 7 ), out var salts );
		return (c, FleetCommitment.Reveal( f, salts ));
	}

	private static List<AnswerRecord> HonestAnswers( Fleet f )
	{
		// Shoot every ship cell; last cell of each ship is Sunk.
		var list = new List<AnswerRecord>();
		for ( var i = 0; i < f.Count; i++ )
		{
			var cells = f[i].Cells;
			for ( var k = 0; k < cells.Count; k++ )
			{
				var last = k == cells.Count - 1;
				list.Add( new AnswerRecord( cells[k].X, cells[k].Y, last ? ShotOutcomeKind.Sunk : ShotOutcomeKind.Hit, last ? i : -1 ) );
			}
		}

		return list;
	}

	private static VerificationResult Verify( FleetCommitments c, List<RevealedShip> r, Fleet f, RuleSet? rules = null, GridShape? grid = null )
		=> FleetCommitment.VerifyFleet( Match, 0, c, r, HonestAnswers( f ), grid ?? Open, rules ?? RuleSetPresets.Classic() );

	// ---- canonical bytes ----

	[TestMethod]
	public void CanonicalBytes_RoundTrip()
	{
		foreach ( var o in new[] { Orientation.Horizontal, Orientation.Vertical } )
		{
			var p = new ShipPlacement( new ShipClassId( "cruiser-ü" ), new Coord( -3, 12 ), o, 3 );
			Assert.IsTrue( ShipPlacement.TryFromCanonicalBytes( p.ToCanonicalBytes(), out var q ) );
			Assert.AreEqual( p, q );
		}
	}

	[TestMethod]
	public void CanonicalBytes_StrictDecoding()
	{
		var good = S( RuleSetPresets.Cruiser, 1, 1 ).ToCanonicalBytes();
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( new byte[0], out _ ) );
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( new byte[] { 1 }, out _ ) );
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( good[..^1], out _ ) );
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( good.Concat( new byte[] { 0 } ).ToArray(), out _ ) );

		var badOrientation = (byte[])good.Clone();
		badOrientation[2 + 7 + 8] = 2;
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( badOrientation, out _ ) );

		var zeroLen = (byte[])good.Clone();
		zeroLen[^4] = 0;
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( zeroLen, out _ ) );

		var negLen = (byte[])good.Clone();
		negLen[^1] = 0xFF;
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( negLen, out _ ) );

		var emptyId = new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0 };
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( emptyId, out _ ) );

		var badUtf8 = (byte[])good.Clone();
		badUtf8[2] = 0xFF;
		Assert.IsFalse( ShipPlacement.TryFromCanonicalBytes( badUtf8, out _ ) );
	}

	// ---- end of match ----

	[TestMethod]
	public void HonestFleet_Verifies()
	{
		var f = LegalFleet();
		var (c, r) = Commit( f );
		Assert.IsTrue( Verify( c, r, f ).IsOk );
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c, r, f, RuleSetPresets.FullFleet() ).Kind ); // composition differs
	}

	[TestMethod]
	public void Cheat_CellsDoNotMatchCommittedPlacement()
	{
		// Defender commits ship 0 at row 0 but the old API let it report other cells. Cells are now derived from the
		// committed bytes, so lying answers about the "reported" location are caught as lies against the real placement.
		var f = LegalFleet();
		var (c, r) = Commit( f );
		var answers = HonestAnswers( f );
		answers[0] = new AnswerRecord( 9, 9, ShotOutcomeKind.Hit ); // claims a hit where the committed ship is not
		var res = FleetCommitment.VerifyFleet( Match, 0, c, r, answers, Open, RuleSetPresets.Classic() );
		Assert.AreEqual( VerificationKind.LyingAnswer, res.Kind );

		// Revealing a different placement than committed fails the commitment.
		var moved = new List<RevealedShip>( r );
		moved[0] = r[0] with { CanonicalBytes = S( RuleSetPresets.Carrier, 0, 1 ).ToCanonicalBytes() };
		Assert.AreEqual( VerificationKind.CommitmentMismatch, Verify( c, moved, f ).Kind );
	}

	[TestMethod]
	public void Cheat_Adjacency()
	{
		var f = new Fleet( new[]
		{
			S( RuleSetPresets.Carrier, 0, 0 ), S( RuleSetPresets.Battleship, 0, 1 ), S( RuleSetPresets.Cruiser, 0, 4 ),
			S( RuleSetPresets.Submarine, 0, 6 ), S( RuleSetPresets.Destroyer, 0, 8 ),
		} );
		var (c, r) = Commit( f );
		var rules = RuleSetPresets.Classic();
		rules.Adjacency = AdjacencyRule.NoContact;
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c, r, f, rules ).Kind );
		Assert.IsTrue( Verify( c, r, f ).IsOk ); // allowed in classic
	}

	[TestMethod]
	public void Cheat_WrongCompositionAndLength()
	{
		var two = new Fleet( new[] { S( RuleSetPresets.Carrier, 0, 0 ), S( RuleSetPresets.Carrier, 0, 2 ), S( RuleSetPresets.Cruiser, 0, 4 ), S( RuleSetPresets.Submarine, 0, 6 ), S( RuleSetPresets.Destroyer, 0, 8 ) } );
		var (c, r) = Commit( two );
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c, r, two ).Kind );

		var shortShip = new Fleet( new[]
		{
			S( RuleSetPresets.Carrier, 0, 0, len: 4 ), S( RuleSetPresets.Battleship, 0, 2 ), S( RuleSetPresets.Cruiser, 0, 4 ),
			S( RuleSetPresets.Submarine, 0, 6 ), S( RuleSetPresets.Destroyer, 0, 8 ),
		} );
		var (c2, r2) = Commit( shortShip );
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c2, r2, shortShip ).Kind );

		var fewer = new Fleet( LegalFleet().Ships.Take( 4 ) );
		var (c3, r3) = Commit( fewer );
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c3, r3, fewer ).Kind );
	}

	[TestMethod]
	public void Cheat_ShipOnLandOrOffGrid()
	{
		var f = LegalFleet();
		var (c, r) = Commit( f );
		var land = new GridShape( 10, 10, new[] { new Coord( 2, 0 ) } );
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c, r, f, grid: land ).Kind );

		var off = new Fleet( new[] { S( RuleSetPresets.Carrier, 8, 0 ), S( RuleSetPresets.Battleship, 0, 2 ), S( RuleSetPresets.Cruiser, 0, 4 ), S( RuleSetPresets.Submarine, 0, 6 ), S( RuleSetPresets.Destroyer, 0, 8 ) } );
		var (c2, r2) = Commit( off );
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c2, r2, off ).Kind );
	}

	[TestMethod]
	public void Cheat_MalformedOrHugeCommittedBytes()
	{
		var f = LegalFleet();
		var salts = new Salt[f.Count];
		var rnd = new DeterministicByteSource( 3 );
		var bytes = f.Ships.Select( s => s.ToCanonicalBytes() ).ToList();
		bytes[2] = new byte[] { 1, 2, 3 };
		var c = FleetCommitments.Create( Match, 0, bytes, rnd, out salts );
		var r = bytes.Select( ( b, i ) => new RevealedShip( i, b, salts[i] ) ).ToList();
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c, r, f ).Kind );

		var huge = new ShipPlacement( RuleSetPresets.Carrier.Id, new Coord( 0, 0 ), Orientation.Horizontal, int.MaxValue );
		bytes[2] = huge.ToCanonicalBytes();
		c = FleetCommitments.Create( Match, 0, bytes, rnd, out salts );
		r = bytes.Select( ( b, i ) => new RevealedShip( i, b, salts[i] ) ).ToList();
		Assert.AreEqual( VerificationKind.RulesViolation, Verify( c, r, f ).Kind );
	}

	[TestMethod]
	public void RulesCheck_RejectsBadIndicesDefensively()
	{
		var f = LegalFleet();
		var (c, r) = Commit( f );
		var shuffled = new List<RevealedShip> { r[4], r[3], r[2], r[1], r[0] }; // order must not matter
		Assert.IsTrue( Verify( c, shuffled, f ).IsOk );
		Assert.AreEqual( VerificationKind.MissingReveal, Verify( c, r.Take( 4 ).ToList(), f ).Kind );
	}

	// ---- mid match ----

	private static TargetBoard BoardWithHits( Fleet f, int shipIndex, int hitCount, GridShape? grid = null )
	{
		var b = new TargetBoard( grid ?? Open, RuleSetPresets.Classic() );
		for ( var k = 0; k < hitCount; k++ )
			b.Apply( f[shipIndex].Cells[k], ShotResult.Hit );
		return b;
	}

	private static SunkRevealStatus Sunk( FleetCommitments c, List<RevealedShip> r, int i, TargetBoard b, byte[]? bytes = null, IReadOnlyList<ShipPlacement>? prev = null )
		=> FleetCommitment.VerifySunkReveal( Match, 0, c, i, bytes ?? r[i].CanonicalBytes, r[i].Salt, b, out _, prev );

	[TestMethod]
	public void SunkReveal_Honest()
	{
		var f = LegalFleet();
		var (c, r) = Commit( f );
		var b = BoardWithHits( f, 4, 2 );
		var status = FleetCommitment.VerifySunkReveal( Match, 0, c, 4, r[4].CanonicalBytes, r[4].Salt, b, out var placement );
		Assert.AreEqual( SunkRevealStatus.Ok, status );
		Assert.AreEqual( f[4], placement );
		Assert.AreEqual( SunkRevealStatus.Ok, Sunk( c, r, 4, b, prev: new[] { f[0] } ) );
	}

	[TestMethod]
	public void SunkReveal_Cheats()
	{
		var f = LegalFleet();
		var (c, r) = Commit( f );

		// Not all cells hit.
		Assert.AreEqual( SunkRevealStatus.CellsNotAllHit, Sunk( c, r, 4, BoardWithHits( f, 4, 1 ) ) );

		// Wrong placement / wrong ship index / wrong salt: commitment mismatch.
		var fake = S( RuleSetPresets.Destroyer, 5, 8 ).ToCanonicalBytes();
		Assert.AreEqual( SunkRevealStatus.CommitmentMismatch, Sunk( c, r, 4, BoardWithHits( f, 4, 2 ), fake ) );
		Assert.AreEqual( SunkRevealStatus.CommitmentMismatch, Sunk( c, r, 3, BoardWithHits( f, 4, 2 ), r[4].CanonicalBytes ) );

		// Malformed committed bytes.
		var junk = new byte[] { 9, 9 };
		var cj = FleetCommitments.Create( Match, 0, new[] { junk }, new[] { r[0].Salt } );
		Assert.AreEqual( SunkRevealStatus.Malformed, FleetCommitment.VerifySunkReveal( Match, 0, cj, 0, junk, r[0].Salt, BoardWithHits( f, 4, 2 ), out _ ) );
	}

	[TestMethod]
	public void SunkReveal_IllegalPlacements()
	{
		var f = LegalFleet();
		var salt = Salt.Generate( new DeterministicByteSource( 1 ) );

		SunkRevealStatus Check( ShipPlacement p, GridShape? grid = null, IReadOnlyList<ShipPlacement>? prev = null )
		{
			var bytes = p.ToCanonicalBytes();
			var c = FleetCommitments.Create( Match, 0, new[] { bytes }, new[] { salt } );
			var board = new TargetBoard( grid ?? Open, RuleSetPresets.Classic() );
			foreach ( var cell in p.Length <= 10 ? p.Cells : new Coord[0] )
				if ( board.CanTarget( cell ) ) board.Apply( cell, ShotResult.Hit );
			return FleetCommitment.VerifySunkReveal( Match, 0, c, 0, bytes, salt, board, out _, prev );
		}

		Assert.AreEqual( SunkRevealStatus.Ok, Check( f[4] ) );
		Assert.AreEqual( SunkRevealStatus.IllegalPlacement, Check( new ShipPlacement( new ShipClassId( "dreadnought" ), new Coord( 0, 0 ), Orientation.Horizontal, 2 ) ) );
		Assert.AreEqual( SunkRevealStatus.IllegalPlacement, Check( S( RuleSetPresets.Destroyer, 0, 0, len: 3 ) ) );
		Assert.AreEqual( SunkRevealStatus.IllegalPlacement, Check( S( RuleSetPresets.Destroyer, 9, 0 ) ) ); // off grid
		Assert.AreEqual( SunkRevealStatus.IllegalPlacement, Check( S( RuleSetPresets.Destroyer, 0, 0 ), new GridShape( 10, 10, new[] { new Coord( 1, 0 ) } ) ) ); // land
		Assert.AreEqual( SunkRevealStatus.IllegalPlacement, Check( S( RuleSetPresets.Destroyer, 0, 0 ), prev: new[] { S( RuleSetPresets.Cruiser, 1, 0, Orientation.Vertical ) } ) ); // overlap
		Assert.AreEqual( SunkRevealStatus.Malformed, Check( S( RuleSetPresets.Destroyer, 0, 0, len: int.MaxValue ) ) ); // huge
	}
}
