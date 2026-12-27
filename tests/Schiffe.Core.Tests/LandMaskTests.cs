using Schiffe.Core.Grid;

namespace Schiffe.Core.Tests;

[TestClass]
public class LandMaskTests
{
	[TestMethod]
	public void FormatThenParse_RoundTrips()
	{
		var land = new[] { new Coord( 0, 0 ), new Coord( 2, 1 ), new Coord( 3, 2 ) };
		var mask = LandMask.Format( 4, 3, land );
		Assert.AreEqual( "#...\n..#.\n...#", mask );
		Assert.IsTrue( LandMask.IsWellFormed( 4, 3, mask ) );
		CollectionAssert.AreEqual( land, LandMask.Parse( 4, 3, mask ) );
	}

	[TestMethod]
	public void Format_IgnoresCellsOutsideTheGrid()
	{
		Assert.AreEqual( "..\n..", LandMask.Format( 2, 2, new[] { new Coord( 5, 0 ), new Coord( -1, 1 ) } ) );
	}

	[TestMethod]
	public void FormatGridShape_UsesItsLandCells()
	{
		var shape = new GridShape( 3, 2, new[] { new Coord( 1, 1 ) } );
		Assert.AreEqual( "...\n.#.", LandMask.Format( shape ) );
	}

	[TestMethod]
	public void Parse_IsLenient_AndHandlesWindowsLineEndings()
	{
		Assert.AreEqual( 0, LandMask.Parse( 3, 3, null ).Count );
		Assert.AreEqual( 0, LandMask.Parse( 3, 3, "" ).Count );
		var land = LandMask.Parse( 2, 2, "#x#\r\n.#\r\n####" );
		CollectionAssert.AreEqual( new[] { new Coord( 0, 0 ), new Coord( 1, 1 ) }, land );
	}

	[TestMethod]
	public void IsWellFormed_RejectsWrongShapeAndCharacters()
	{
		Assert.IsFalse( LandMask.IsWellFormed( 2, 2, null ) );
		Assert.IsFalse( LandMask.IsWellFormed( 2, 2, "..\n." ) );
		Assert.IsFalse( LandMask.IsWellFormed( 2, 2, "..\n.." + "\n.." ) );
		Assert.IsFalse( LandMask.IsWellFormed( 2, 2, "..\n.x" ) );
		Assert.IsTrue( LandMask.IsWellFormed( 2, 2, "..\n.#" ) );
	}
}
