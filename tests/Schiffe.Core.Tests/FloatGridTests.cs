using Schiffe.Core.Grid;
using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

[TestClass]
public class FloatGridTests
{
	private static readonly ZoneGridMath Math12 = new( 12, 12, 1600f );

	[TestMethod]
	public void Labels_RunAToLAndOneToTwelve()
	{
		var buoys = FloatGridMath.CoordBuoys( Math12 );
		Assert.AreEqual( 24, buoys.Count );
		Assert.AreEqual( "A", buoys[0].Label );
		Assert.AreEqual( "L", buoys[11].Label );
		Assert.AreEqual( "1", buoys[12].Label );
		Assert.AreEqual( "12", buoys[23].Label );
	}

	[TestMethod]
	public void LetterBuoys_LieBeyondTheNearEdge_AndNumberBuoysBeyondTheLeftEdge()
	{
		var buoys = FloatGridMath.CoordBuoys( Math12 );
		var (ex, ey) = Math12.Extent;
		foreach ( var b in buoys.Take( 12 ) )
		{
			Assert.IsTrue( b.X < -ex * 0.5f, "letters sit beyond the near (−X) edge" );
			Assert.IsTrue( System.Math.Abs( b.Y ) < ey * 0.5f );
		}

		foreach ( var b in buoys.Skip( 12 ) )
		{
			Assert.IsTrue( b.Y > ey * 0.5f, "numbers sit beyond the left (+Y) edge" );
			Assert.IsTrue( System.Math.Abs( b.X ) < ex * 0.5f );
		}

		// A is on the camera's left (+Y), L on its right, exactly as the cells are.
		Assert.IsTrue( buoys[0].Y > buoys[11].Y );
		Assert.IsTrue( buoys[12].X > buoys[23].X, "row 1 is the far row" );
	}

	[TestMethod]
	public void OpenWater_HasTheExpectedBeadCounts_AndNoneTwice()
	{
		var lines = FloatGridMath.LineBeads( Math12, _ => false );
		var border = FloatGridMath.BorderBeads( Math12, _ => false );

		// Inner lattice: 22 inner lines of 23 interior beads, 121 crossings shared: 385.
		Assert.IsTrue( lines.Count is > 350 and < 420, $"line beads: {lines.Count}" );
		Assert.AreEqual( 4 * 12 * 4, border.Count );
		Assert.AreEqual( lines.Count, lines.Distinct().Count() );
		foreach ( var l in lines )
		{
			Assert.IsFalse( border.Any( b => System.Math.Abs( b.X - l.X ) < 1f && System.Math.Abs( b.Y - l.Y ) < 1f ), "no bead under a border bead" );
		}
	}

	[TestMethod]
	public void BordersBetweenTwoLandCells_GetNoBeads()
	{
		var open = FloatGridMath.LineBeads( Math12, _ => false );
		var island = FloatGridMath.LineBeads( Math12, c => c.X is 5 or 6 && c.Y is 5 or 6 );
		Assert.IsTrue( island.Count < open.Count );
	}

	[TestMethod]
	public void Corners_AreTheFourZoneCorners()
	{
		var (ex, ey) = Math12.Extent;
		var corners = FloatGridMath.Corners( Math12 );
		Assert.AreEqual( 4, corners.Length );
		Assert.IsTrue( corners.All( c => System.Math.Abs( c.X ) == ex * 0.5f && System.Math.Abs( c.Y ) == ey * 0.5f ) );
	}
}
