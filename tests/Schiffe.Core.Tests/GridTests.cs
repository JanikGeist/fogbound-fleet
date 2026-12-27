using Schiffe.Core.Grid;

namespace Schiffe.Core.Tests;

[TestClass]
public class GridTests
{
	[TestMethod]
	public void CoordToStringIsOneBasedLetterRow()
	{
		Assert.AreEqual( "A1", new Coord( 0, 0 ).ToString() );
		Assert.AreEqual( "C7", new Coord( 2, 6 ).ToString() );
		Assert.AreEqual( "J10", new Coord( 9, 9 ).ToString() );
		Assert.AreEqual( "(30,2)", new Coord( 30, 2 ).ToString() );
		Assert.AreEqual( "(-1,2)", new Coord( -1, 2 ).ToString() );
	}

	[TestMethod]
	public void CoordParseRoundTrips()
	{
		for ( var x = 0; x < 26; x++ )
		{
			for ( var y = 0; y < 30; y++ )
			{
				var c = new Coord( x, y );
				Assert.IsTrue( Coord.TryParse( c.ToString(), out var parsed ) );
				Assert.AreEqual( c, parsed );
			}
		}
	}

	[TestMethod]
	public void CoordParseAcceptsLowercaseAndWhitespace()
	{
		Assert.IsTrue( Coord.TryParse( " c7 ", out var c ) );
		Assert.AreEqual( new Coord( 2, 6 ), c );
	}

	[TestMethod]
	[DataRow( null )]
	[DataRow( "" )]
	[DataRow( "A" )]
	[DataRow( "A0" )]
	[DataRow( "7C" )]
	[DataRow( "A-1" )]
	[DataRow( "AA1" )]
	[DataRow( "C7x" )]
	[DataRow( "A99999999999999" )]
	public void CoordParseRejectsGarbage( string? text )
	{
		Assert.IsFalse( Coord.TryParse( text, out var c ) );
		Assert.AreEqual( default, c );
	}

	[TestMethod]
	public void CoordOrdersRowMajor()
	{
		var list = new List<Coord> { new( 1, 1 ), new( 0, 1 ), new( 5, 0 ) };
		list.Sort();
		CollectionAssert.AreEqual( new[] { new Coord( 5, 0 ), new Coord( 0, 1 ), new Coord( 1, 1 ) }, list );
	}

	[TestMethod]
	public void GridBasics()
	{
		var g = new GridShape( 4, 3, new[] { new Coord( 1, 1 ), new Coord( 1, 1 ), new Coord( 3, 2 ) } );
		Assert.AreEqual( 12, g.CellCount );
		Assert.AreEqual( 2, g.LandCount );
		Assert.AreEqual( 10, g.WaterCount );
		Assert.IsTrue( g.IsLand( new Coord( 1, 1 ) ) );
		Assert.IsFalse( g.IsWater( new Coord( 1, 1 ) ) );
		Assert.IsTrue( g.IsWater( new Coord( 0, 0 ) ) );
		Assert.IsFalse( g.IsWater( new Coord( 4, 0 ) ) );
		Assert.IsFalse( g.IsLand( new Coord( -1, 0 ) ) );
		Assert.IsFalse( g.Contains( new Coord( 0, 3 ) ) );
		Assert.AreEqual( 12, g.AllCells.Count() );
		Assert.AreEqual( 10, g.WaterCells.Count() );
		Assert.AreEqual( new Coord( 0, 0 ), g.AllCells.First() );
		Assert.AreEqual( new Coord( 3, 2 ), g.AllCells.Last() );
		CollectionAssert.AreEqual( new[] { new Coord( 1, 1 ), new Coord( 3, 2 ) }, g.LandCells.ToList() );
	}

	[TestMethod]
	public void IndexRoundTrips()
	{
		var g = new GridShape( 5, 4 );
		foreach ( var c in g.AllCells )
		{
			Assert.AreEqual( c, g.CoordOf( g.IndexOf( c ) ) );
		}
	}

	[TestMethod]
	public void EdgeDetection()
	{
		var g = new GridShape( 5, 5 );
		Assert.IsTrue( g.IsEdge( new Coord( 0, 2 ) ) );
		Assert.IsTrue( g.IsEdge( new Coord( 4, 4 ) ) );
		Assert.IsFalse( g.IsEdge( new Coord( 2, 2 ) ) );
		Assert.IsFalse( g.IsEdge( new Coord( 5, 2 ) ) );
	}

	[TestMethod]
	public void NeighboursAreClippedToTheGrid()
	{
		var g = new GridShape( 3, 3 );
		Assert.AreEqual( 4, g.Neighbours4( new Coord( 1, 1 ) ).Count() );
		Assert.AreEqual( 8, g.Neighbours8( new Coord( 1, 1 ) ).Count() );
		Assert.AreEqual( 2, g.Neighbours4( new Coord( 0, 0 ) ).Count() );
		Assert.AreEqual( 3, g.Neighbours8( new Coord( 0, 0 ) ).Count() );
		CollectionAssert.AreEquivalent(
			new[] { new Coord( 1, 0 ), new Coord( 0, 1 ) }, g.Neighbours4( new Coord( 0, 0 ) ).ToList() );
		Assert.IsFalse( g.Neighbours8( new Coord( 1, 1 ) ).Contains( new Coord( 1, 1 ) ) );
	}

	[TestMethod]
	public void InvalidGridsAreRejected()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => new GridShape( 0, 5 ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => new GridShape( 5, 0 ) );
		Assert.ThrowsExactly<ArgumentException>( () => new GridShape( 2, 2, new[] { new Coord( 2, 0 ) } ) );
	}
}
