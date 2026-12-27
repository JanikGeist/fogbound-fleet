using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

[TestClass]
public class OceanMathTests
{
	[TestMethod]
	public void SeaState_GrowsWithTheWind()
	{
		Assert.AreEqual( 0.003f + (0.00512f * 10f), OceanMath.MeanSquareSlope( 10f ), 1e-6f, "Cox and Munk" );
		Assert.IsTrue( OceanMath.MeanSquareSlope( 24f ) > OceanMath.MeanSquareSlope( 9f ) );
		Assert.AreEqual( 0f, OceanMath.Whitecaps( 2f, 1f ), "no whitecaps below Beaufort 3" );
		Assert.IsTrue( OceanMath.Whitecaps( 24f, 1.4f ) > OceanMath.Whitecaps( 12f, 1.1f ) );
		Assert.IsTrue( OceanMath.Whitecaps( 12f, 1.1f ) > OceanMath.Whitecaps( 9f, 1f ) );
		Assert.IsTrue( OceanMath.Whitecaps( 99f, 9f ) <= 2.5f );
		Assert.IsTrue( OceanMath.Gustiness( 1f ) > OceanMath.Gustiness( 24f ), "light airs are patchier than a gale" );
	}

	[TestMethod]
	public void OrbitalSpeed_IsOmegaTimesElevation()
	{
		var omega = MathF.Sqrt( OceanMath.Gravity * 2f * MathF.PI / 4000f );
		Assert.AreEqual( omega * 50f, OceanMath.OrbitalSpeed( 50f, 4000f, 1f ), 1e-3f );
		Assert.IsTrue( OceanMath.OrbitalSpeed( -50f, 4000f, 1f ) < 0f, "backwards in a trough" );
	}
}
