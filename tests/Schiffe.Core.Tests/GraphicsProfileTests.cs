using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

[TestClass]
public class GraphicsProfileTests
{
	[TestMethod]
	public void Presets_GetCheaperFromHighToLow()
	{
		var high = GraphicsProfile.For( GraphicsQuality.High );
		var medium = GraphicsProfile.For( GraphicsQuality.Medium );
		var low = GraphicsProfile.For( GraphicsQuality.Low );

		Assert.IsTrue( high.FogDetail > medium.FogDetail && medium.FogDetail > low.FogDetail );
		Assert.IsTrue( high.ParticleScale > medium.ParticleScale && medium.ParticleScale > low.ParticleScale );
		Assert.IsTrue( medium.AntiAliasing && medium.SunShadows );
		Assert.IsFalse( low.AntiAliasing || low.SunShadows );
		Assert.IsTrue( high.OceanBands > medium.OceanBands && medium.OceanBands > low.OceanBands );
		Assert.IsTrue( high.HullFoamRate > medium.HullFoamRate && medium.HullFoamRate > low.HullFoamRate );
	}

	[TestMethod]
	public void UnknownValue_CountsAsMedium()
	{
		Assert.AreEqual( GraphicsProfile.For( GraphicsQuality.Medium ), GraphicsProfile.For( (GraphicsQuality)42 ) );
	}

	[TestMethod]
	public void Profiles_StayInRange()
	{
		foreach ( var q in System.Enum.GetValues<GraphicsQuality>() )
		{
			var p = GraphicsProfile.For( q );
			Assert.IsTrue( p.FogDetail is >= 1 and <= 3 );
			Assert.IsTrue( p.ParticleScale is > 0f and <= 1f );
			Assert.IsTrue( p.OceanBands is >= 0 and <= 32, "the shader loops over at most 32 bands" );
			Assert.IsTrue( p.HullFoamRate is >= 5f and <= 60f );
		}
	}
}
