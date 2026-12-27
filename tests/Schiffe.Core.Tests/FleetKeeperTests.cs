using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Tests;

[TestClass]
public class FleetKeeperTests
{
	private static readonly GridShape Grid = new( 10, 10, new[] { new Coord( 9, 9 ) } );

	private static LocalFleetKeeper Keeper( RevealOnSunk reveal = RevealOnSunk.ClassAndPosition )
	{
		var rules = RuleSetPresets.Classic();
		rules.RevealOnSunk = reveal;
		var fleet = new Fleet( new[]
		{
			new ShipPlacement( new ShipClassId( "destroyer" ), new Coord( 0, 0 ), Orientation.Horizontal, 2 ),
			new ShipPlacement( new ShipClassId( "cruiser" ), new Coord( 0, 2 ), Orientation.Vertical, 3 ),
		} );
		return new LocalFleetKeeper( Grid, rules, fleet );
	}

	[TestMethod]
	public void AnswersMissHitSunk()
	{
		IFleetKeeper k = Keeper();
		Assert.AreEqual( ShotResult.Miss, k.Answer( new Coord( 5, 5 ) ) );
		Assert.AreEqual( ShotResult.Hit, k.Answer( new Coord( 0, 0 ) ) );
		var sunk = k.Answer( new Coord( 1, 0 ) );
		Assert.AreEqual( ShotOutcome.Sunk, sunk.Outcome );
		Assert.AreEqual( new ShipClassId( "destroyer" ), sunk.SunkClass );
		Assert.AreEqual( new Coord( 0, 0 ), sunk.SunkPlacement!.Origin );
		Assert.AreEqual( 1, k.ShipsAfloat );
		Assert.IsFalse( k.AllSunk );
	}

	[TestMethod]
	public void AllSunkAfterLastShip()
	{
		var k = Keeper();
		foreach ( var c in k.Fleet.Ships.SelectMany( s => s.Cells ) )
		{
			Assert.IsFalse( k.AllSunk );
			k.Answer( c );
		}

		Assert.IsTrue( k.AllSunk );
		Assert.AreEqual( 0, k.ShipsAfloat );
		Assert.IsTrue( k.IsSunk( 0 ) );
		Assert.IsTrue( k.IsSunk( 1 ) );
		Assert.AreEqual( 3, k.HitsOn( 1 ) );
	}

	[TestMethod]
	public void RevealRulesShapeTheAnswer()
	{
		var classOnly = Keeper( RevealOnSunk.ClassOnly );
		classOnly.Answer( new Coord( 0, 0 ) );
		var r = classOnly.Answer( new Coord( 1, 0 ) );
		Assert.AreEqual( ShotOutcome.Sunk, r.Outcome );
		Assert.IsNotNull( r.SunkClass );
		Assert.IsNull( r.SunkPlacement );

		var nothing = Keeper( RevealOnSunk.Nothing );
		nothing.Answer( new Coord( 0, 0 ) );
		Assert.AreEqual( ShotResult.Hit, nothing.Answer( new Coord( 1, 0 ) ) );
		Assert.AreEqual( 1, nothing.ShipsAfloat, "still tracks the sinking internally" );
	}

	[TestMethod]
	public void RejectsLandOffGridAndRepeats()
	{
		var k = Keeper();
		Assert.ThrowsExactly<ArgumentException>( () => k.Answer( new Coord( 9, 9 ) ) );
		Assert.ThrowsExactly<ArgumentException>( () => k.Answer( new Coord( 10, 0 ) ) );
		k.Answer( new Coord( 0, 0 ) );
		Assert.ThrowsExactly<InvalidOperationException>( () => k.Answer( new Coord( 0, 0 ) ) );
		Assert.AreEqual( 1, k.HitsOn( 0 ), "a rejected repeat must not count" );
	}

	[TestMethod]
	public void KeeperAndBoardStayConsistentOverAFullGame()
	{
		var rules = RuleSetPresets.Classic();
		var shape = MapPresets.Archipelago;
		Assert.IsTrue( RandomPlacer.TryPlace( shape, rules, new Util.DeterministicRng( 5 ), out var fleet ) );
		var keeper = new LocalFleetKeeper( shape, rules, fleet );
		var board = new TargetBoard( shape, rules );
		foreach ( var c in shape.WaterCells )
		{
			board.Apply( c, keeper.Answer( c ) );
		}

		Assert.IsTrue( keeper.AllSunk );
		Assert.IsTrue( board.AllKnownSunk );
		Assert.AreEqual( 17, board.Count( CellState.Sunk ) );
		Assert.AreEqual( shape.WaterCount - 17, board.Count( CellState.Miss ) );
		Assert.AreEqual( 0, board.Count( CellState.Hit ) );
	}
}
