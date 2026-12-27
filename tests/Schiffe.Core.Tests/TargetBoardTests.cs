using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Tests;

[TestClass]
public class TargetBoardTests
{
	private static Coord C( string s )
	{
		Assert.IsTrue( Coord.TryParse( s, out var c ) );
		return c;
	}

	private static ShipPlacement Ship( string id, string origin, Orientation o, int len ) => new( new ShipClassId( id ), C( origin ), o, len );

	[TestMethod]
	public void StartsUnknownWithLandPremarked()
	{
		var shape = new GridShape( 4, 4, new[] { C( "B2" ) } );
		var b = new TargetBoard( shape, RuleSetPresets.Classic() );
		Assert.AreEqual( CellState.Land, b.StateAt( C( "B2" ) ) );
		Assert.AreEqual( CellState.Unknown, b.StateAt( C( "A1" ) ) );
		Assert.AreEqual( 1, b.Count( CellState.Land ) );
		Assert.AreEqual( 15, b.Count( CellState.Unknown ) );
		Assert.IsFalse( b.CanTarget( C( "B2" ) ) );
		Assert.IsTrue( b.CanTarget( C( "A1" ) ) );
		Assert.IsFalse( b.CanTarget( new Coord( 4, 0 ) ) );
		Assert.AreEqual( 0, b.ShotsFired );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => b.StateAt( new Coord( -1, 0 ) ) );
	}

	[TestMethod]
	public void MissAndHitUpdateStateAndCounts()
	{
		var b = new TargetBoard( new GridShape( 10, 10 ), RuleSetPresets.Classic() );
		b.Apply( C( "A1" ), ShotResult.Miss );
		b.Apply( C( "B1" ), ShotResult.Hit );
		Assert.AreEqual( CellState.Miss, b.StateAt( C( "A1" ) ) );
		Assert.AreEqual( CellState.Hit, b.StateAt( C( "B1" ) ) );
		Assert.AreEqual( 2, b.ShotsFired );
		Assert.AreEqual( 1, b.UnresolvedHits );
		Assert.AreEqual( 98, b.Count( CellState.Unknown ) );
		Assert.IsFalse( b.CanTarget( C( "A1" ) ) );
	}

	[TestMethod]
	public void IllegalShotsThrow()
	{
		var b = new TargetBoard( new GridShape( 3, 3, new[] { C( "A1" ) } ), RuleSetPresets.Classic() );
		Assert.ThrowsExactly<InvalidOperationException>( () => b.Apply( C( "A1" ), ShotResult.Miss ) );
		Assert.ThrowsExactly<InvalidOperationException>( () => b.Apply( new Coord( 5, 5 ), ShotResult.Miss ) );
		b.Apply( C( "B2" ), ShotResult.Miss );
		Assert.ThrowsExactly<InvalidOperationException>( () => b.Apply( C( "B2" ), ShotResult.Hit ) );
	}

	[TestMethod]
	public void SunkWithPlacementMarksWholeShip()
	{
		var b = new TargetBoard( new GridShape( 10, 10 ), RuleSetPresets.Classic() );
		b.Apply( C( "A1" ), ShotResult.Hit );
		b.Apply( C( "B1" ), ShotResult.Sunk( new ShipClassId( "destroyer" ), Ship( "destroyer", "A1", Orientation.Horizontal, 2 ) ) );
		Assert.AreEqual( CellState.Sunk, b.StateAt( C( "A1" ) ) );
		Assert.AreEqual( CellState.Sunk, b.StateAt( C( "B1" ) ) );
		Assert.AreEqual( 2, b.Count( CellState.Sunk ) );
		Assert.AreEqual( 0, b.UnresolvedHits );
		CollectionAssert.AreEqual( new[] { new ShipClassId( "destroyer" ) }, b.SunkClasses.ToList() );
		Assert.AreEqual( 1, b.SunkShipCount );
		Assert.AreEqual( 4, b.RemainingShips.Count );
		Assert.IsFalse( b.RemainingShips.Any( d => d.Id.Value == "destroyer" ) );
		Assert.IsFalse( b.AllKnownSunk );
	}

	[TestMethod]
	public void SunkClassOnlyKeepsCellsAsHitButCountsClass()
	{
		var rules = RuleSetPresets.Classic();
		rules.RevealOnSunk = RevealOnSunk.ClassOnly;
		var b = new TargetBoard( new GridShape( 10, 10 ), rules );
		b.Apply( C( "A1" ), ShotResult.Hit );
		b.Apply( C( "B1" ), ShotResult.Sunk( new ShipClassId( "destroyer" ) ) );
		Assert.AreEqual( CellState.Hit, b.StateAt( C( "A1" ) ) );
		Assert.AreEqual( CellState.Hit, b.StateAt( C( "B1" ) ) );
		Assert.AreEqual( 1, b.SunkShipCount );
		Assert.AreEqual( 4, b.RemainingShips.Count );
	}

	[TestMethod]
	public void SunkWithoutRevealIsNotCounted()
	{
		var b = new TargetBoard( new GridShape( 10, 10 ), RuleSetPresets.Classic() );
		b.Apply( C( "A1" ), ShotResult.Sunk() );
		Assert.AreEqual( CellState.Hit, b.StateAt( C( "A1" ) ) );
		Assert.AreEqual( 0, b.SunkShipCount );
		Assert.AreEqual( 5, b.RemainingShips.Count );
	}

	[TestMethod]
	public void MarkSunkIgnoresOffGridAndLandCells()
	{
		var shape = new GridShape( 3, 3, new[] { C( "B1" ) } );
		var b = new TargetBoard( shape, RuleSetPresets.Classic() );
		b.MarkSunk( Ship( "cruiser", "A1", Orientation.Horizontal, 5 ) );
		Assert.AreEqual( CellState.Sunk, b.StateAt( C( "A1" ) ) );
		Assert.AreEqual( CellState.Land, b.StateAt( C( "B1" ) ) );
		Assert.AreEqual( CellState.Sunk, b.StateAt( C( "C1" ) ) );
		Assert.AreEqual( 1, b.Count( CellState.Land ) );
	}

	[TestMethod]
	public void RemainingShipsRemovesOnePerSunkAndAllKnownSunkEnds()
	{
		var rules = RuleSetPresets.Classic();
		var b = new TargetBoard( new GridShape( 10, 10 ), rules );
		var row = 0;
		foreach ( var def in rules.ExpandFleet() )
		{
			Assert.IsFalse( b.AllKnownSunk );
			b.MarkSunk( new ShipPlacement( def.Id, new Coord( 0, row++ ), Orientation.Horizontal, def.Length ) );
		}

		Assert.IsTrue( b.AllKnownSunk );
		Assert.AreEqual( 0, b.RemainingShips.Count );
		b.MarkSunk( Ship( "ufo", "A10", Orientation.Horizontal, 1 ) ); // unknown class: no crash
		Assert.AreEqual( 0, b.RemainingShips.Count );
	}

	[TestMethod]
	public void SameClassTwiceInGermanFleet()
	{
		var rules = RuleSetPresets.FullFleet();
		var b = new TargetBoard( new GridShape( 10, 10 ), rules );
		b.MarkSunk( Ship( "destroyer", "A1", Orientation.Horizontal, 2 ) );
		Assert.AreEqual( 9, b.RemainingShips.Count );
		Assert.AreEqual( 3, b.RemainingShips.Count( d => d.Id.Value == "destroyer" ) );
	}

	[TestMethod]
	public void CloneIsIndependent()
	{
		var b = new TargetBoard( new GridShape( 5, 5 ), RuleSetPresets.Classic() );
		b.Apply( C( "A1" ), ShotResult.Hit );
		var copy = b.Clone();
		copy.Apply( C( "A2" ), ShotResult.Miss );
		copy.MarkSunk( Ship( "destroyer", "A1", Orientation.Vertical, 2 ) );
		Assert.AreEqual( CellState.Hit, b.StateAt( C( "A1" ) ) );
		Assert.AreEqual( CellState.Unknown, b.StateAt( C( "A2" ) ) );
		Assert.AreEqual( 0, b.SunkShipCount );
		Assert.AreEqual( 1, copy.SunkShipCount );
		Assert.AreEqual( 1, b.ShotsFired );
		Assert.AreEqual( CellState.Sunk, copy.StateAt( C( "A1" ) ) );
	}

	[TestMethod]
	public void ShotResultValidatesItsParts()
	{
		var id = new ShipClassId( "x" );
		Assert.ThrowsExactly<ArgumentException>( () => new ShotResult( ShotOutcome.Hit, id ) );
		Assert.ThrowsExactly<ArgumentException>( () => new ShotResult( ShotOutcome.Miss, null, Ship( "x", "A1", Orientation.Horizontal, 1 ) ) );
		Assert.ThrowsExactly<ArgumentException>( () => ShotResult.Sunk( null, Ship( "x", "A1", Orientation.Horizontal, 1 ) ) );
		Assert.AreEqual( ShotOutcome.Sunk, ShotResult.Sunk( id ).Outcome );
		Assert.AreEqual( ShotResult.Hit, new ShotResult( ShotOutcome.Hit ) );
	}
}
