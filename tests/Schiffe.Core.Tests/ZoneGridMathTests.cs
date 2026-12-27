using Schiffe.Core.Grid;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

[TestClass]
public class ZoneGridMathTests
{
	private static readonly ZoneGridMath Math10 = new( 10, 10, 1600f );

	[TestMethod]
	public void A1_IsTheFarLeftCorner()
	{
		// +X is away from the camera, +Y is left: A1 has the largest X and Y.
		var (x, y) = Math10.CellCentre( new Coord( 0, 0 ) );
		Assert.AreEqual( 7200f, x, 0.01f );
		Assert.AreEqual( 7200f, y, 0.01f );

		var (jx, jy) = Math10.CellCentre( new Coord( 9, 9 ) );
		Assert.AreEqual( -7200f, jx, 0.01f );
		Assert.AreEqual( -7200f, jy, 0.01f );
	}

	[TestMethod]
	public void CellCentre_RoundTrips_ForUnevenGrids()
	{
		var math = new ZoneGridMath( 12, 11, 1600f );
		for ( var row = 0; row < 11; row++ )
		{
			for ( var col = 0; col < 12; col++ )
			{
				var c = new Coord( col, row );
				var (x, y) = math.CellCentre( c );
				Assert.IsTrue( math.TryCellAt( x, y, out var back ) );
				Assert.AreEqual( c, back );
				// Near the corners of the cell too.
				Assert.IsTrue( math.TryCellAt( x + 790f, y - 790f, out back ) );
				Assert.AreEqual( c, back );
			}
		}
	}

	[TestMethod]
	public void TryCellAt_OutsideTheZone_IsFalse()
	{
		Assert.IsFalse( Math10.TryCellAt( 8001f, 0f, out _ ) );
		Assert.IsFalse( Math10.TryCellAt( 0f, -8001f, out _ ) );
		Assert.IsTrue( Math10.TryCellAt( 7999f, 7999f, out var a1 ) );
		Assert.AreEqual( new Coord( 0, 0 ), a1 );
	}

	[TestMethod]
	public void OverlayTexture_IsMirroredOnBothAxes_F3()
	{
		const int ppc = 8;
		var (w, h) = Math10.TextureSize( ppc );
		// Pixel (0, 0) is the near-right corner: the last column and row.
		Assert.AreEqual( new Coord( 9, 9 ), Math10.PixelToCell( 0, 0, ppc ).Cell );
		Assert.AreEqual( new Coord( 0, 0 ), Math10.PixelToCell( w - 1, h - 1, ppc ).Cell );
	}

	[TestMethod]
	public void EveryOverlayPixel_LandsOnTheCellItIsDrawnFor()
	{
		// The engine projects the texture with U along +X and V along +Y (PixelToLocal). Whatever cell a pixel is drawn
		// for must be the cell under it in the world, otherwise markers appear in the wrong place (PoC F3).
		foreach ( var math in new[] { Math10, new ZoneGridMath( 11, 11, 1600f ), new ZoneGridMath( 12, 9, 100f ) } )
		{
			const int ppc = 6;
			var (w, h) = math.TextureSize( ppc );
			for ( var py = 0; py < h; py++ )
			{
				for ( var px = 0; px < w; px++ )
				{
					var drawn = math.PixelToCell( px, py, ppc ).Cell;
					var (x, y) = math.PixelToLocal( px, py, ppc );
					Assert.IsTrue( math.TryCellAt( x, y, out var under ) );
					Assert.AreEqual( drawn, under, $"pixel {px},{py}" );
				}
			}
		}
	}

	[TestMethod]
	public void Tiles_AgreeWithPerPixelMapping()
	{
		var math = new ZoneGridMath( 11, 10, 1600f );
		const int ppc = 12;
		foreach ( var c in new[] { new Coord( 0, 0 ), new Coord( 10, 9 ), new Coord( 3, 7 ) } )
		{
			var (px0, py0) = math.CellPixelOrigin( c, ppc );
			for ( var ty = 0; ty < ppc; ty++ )
			{
				for ( var tx = 0; tx < ppc; tx++ )
				{
					var (cell, across, down) = math.PixelToCell( px0 + tx, py0 + ty, ppc );
					var (ta, td) = ZoneGridMath.TilePixel( tx, ty, ppc );
					Assert.AreEqual( c, cell );
					Assert.AreEqual( across, ta, 1e-4f );
					Assert.AreEqual( down, td, 1e-4f );
				}
			}
		}
	}

	[TestMethod]
	public void InvalidSize_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => new ZoneGridMath( 0, 10, 1f ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => new ZoneGridMath( 10, 10, 0f ) );
	}

	[TestMethod]
	public void ShotTiming_FullShotStaysInTheFeedbackBudget()
	{
		// GDD §6.2: feedback per shot ≤ 2.5 s by default; architecture §5.4 timeouts 3 s / 8 s.
		Assert.IsTrue( ShotTiming.Total( CinematicsMode.Full, 30000f, sinks: false ) <= 2.5f );
		Assert.IsTrue( ShotTiming.Total( CinematicsMode.Full, 200000f, sinks: false ) < ShotTiming.Timeout );
		Assert.IsTrue( ShotTiming.Total( CinematicsMode.Full, 200000f, sinks: true ) < ShotTiming.SinkingTimeout );
		Assert.IsTrue( ShotTiming.Total( CinematicsMode.Short, 30000f, false ) < ShotTiming.Total( CinematicsMode.Full, 30000f, false ) );
		Assert.AreEqual( 0f, ShotTiming.Total( CinematicsMode.Off, 30000f, true ) );
	}
}
