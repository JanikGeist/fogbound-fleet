using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

/// <summary>
/// The engine-free weather maths of M6 (<see cref="WeatherMath"/>, <see cref="LightningSchedule"/>): the flash curve and its
/// photosensitivity limits, the Reduce-motion variant, thunder timing, rain levels and the seeded lightning schedule.
/// </summary>
[TestClass]
public class WeatherMathTests
{
	private static List<float> Curve( bool reduce, float until = 3f, float step = 0.002f )
	{
		var values = new List<float>();
		for ( var t = 0f; t <= until; t += step )
		{
			values.Add( WeatherMath.Flash( t, reduce ) );
		}

		return values;
	}

	private static int Peaks( List<float> values )
	{
		var peaks = 0;
		for ( var i = 1; i < values.Count - 1; i++ )
		{
			if ( values[i] > values[i - 1] && values[i] >= values[i + 1] && values[i] > 0.05f )
			{
				peaks++;
			}
		}

		return peaks;
	}

	[TestMethod]
	public void Flash_IsDarkBeforeTheStrike_AndPeaksAtOne()
	{
		Assert.AreEqual( 0f, WeatherMath.Flash( -0.1f, false ) );
		Assert.AreEqual( 0f, WeatherMath.Flash( -0.1f, true ) );
		Assert.AreEqual( 1f, Curve( false ).Max(), 0.01f );
		Assert.IsTrue( Curve( false ).All( v => v is >= 0f and <= 1f ) );
	}

	[TestMethod]
	public void Flash_HasTwoPeaks_WithinAFifthOfASecond()
	{
		var curve = Curve( false, 1.5f );
		Assert.AreEqual( 2, Peaks( curve ), "a flash and one re-strike, no more flicker" );
		Assert.IsTrue( WeatherMath.Flash( 0.04f, false ) > 0.95f, "first peak at 0.04 s" );
		Assert.IsTrue( WeatherMath.Flash( 0.19f, false ) is > 0.7f and < 0.85f, "second peak at 0.19 s" );
		Assert.IsTrue( WeatherMath.Flash( 0.12f, false ) < 0.3f, "a dip between them" );
	}

	[TestMethod]
	public void Flash_FadesOut_AndIsOverAfterItsTime()
	{
		Assert.IsTrue( WeatherMath.Flash( 1.4f, false ) < 0.01f );
		Assert.IsFalse( WeatherMath.FlashOver( 1.0f, false ) );
		Assert.IsTrue( WeatherMath.FlashOver( 1.5f, false ) );
		Assert.IsTrue( WeatherMath.Flash( 2.6f, true ) < 0.02f );
		Assert.IsFalse( WeatherMath.FlashOver( 2.0f, true ) );
		Assert.IsTrue( WeatherMath.FlashOver( 2.7f, true ) );
	}

	[TestMethod]
	public void ReduceMotion_IsOneDimSwell_WithoutFlicker()
	{
		var curve = Curve( true );
		Assert.AreEqual( 1, Peaks( curve ), "one swell" );
		Assert.IsTrue( curve.Max() <= WeatherMath.ReducedPeak + 1e-5f );
		Assert.AreEqual( WeatherMath.ReducedPeak, curve.Max(), 0.01f );

		// Gentle: never more than a fifth of the reduced peak per 50 ms (the normal flash rises fully in 40 ms).
		const float step = 0.002f;
		for ( var i = 25; i < curve.Count; i++ )
		{
			Assert.IsTrue( MathF.Abs( curve[i] - curve[i - 25] ) <= WeatherMath.ReducedPeak * 0.2f, $"too fast at {i * step:0.000} s" );
		}
	}

	[TestMethod]
	public void Thunder_ComesLater_AndQuieter_FromFarStrikes()
	{
		Assert.AreEqual( 0.8f, WeatherMath.ThunderDelay( 0f ), 1e-5f );
		Assert.AreEqual( 4.5f, WeatherMath.ThunderDelay( 1f ), 1e-5f );
		Assert.AreEqual( 4.5f, WeatherMath.ThunderDelay( 3f ), 1e-5f, "clamped" );
		Assert.AreEqual( 0.8f, WeatherMath.ThunderDelay( -1f ), 1e-5f, "clamped" );
		Assert.AreEqual( 1f, WeatherMath.ThunderVolume( 0f ), 1e-5f );
		Assert.IsTrue( WeatherMath.ThunderVolume( 1f ) < WeatherMath.ThunderVolume( 0.5f ) );
		Assert.IsTrue( WeatherMath.ThunderVolume( 5f ) > 0.4f, "clamped, still audible" );
	}

	[TestMethod]
	public void Rain_IsOffWhenDry_AndGrowsWithStrength()
	{
		Assert.AreEqual( 0f, WeatherMath.RainVolume( 0.005f ) );
		Assert.IsTrue( WeatherMath.RainVolume( 1f ) <= 0.7f + 1e-5f );
		Assert.IsTrue( WeatherMath.RainVolume( 1f ) > WeatherMath.RainVolume( 0.6f ) );
	}

	private static List<(float At, float Distance)> Run( ulong seed, float perMinute, float seconds, float dt = 0.05f )
	{
		var schedule = new LightningSchedule( seed );
		var strikes = new List<(float, float)>();
		for ( var t = 0f; t < seconds; t += dt )
		{
			if ( schedule.Advance( dt, perMinute, out var distance ) )
			{
				strikes.Add( (t, distance) );
			}
		}

		Assert.AreEqual( strikes.Count, schedule.Strikes );
		return strikes;
	}

	[TestMethod]
	public void Lightning_IsTheSameForTheSameSeed()
	{
		var a = Run( 77, 5f, 300f );
		var b = Run( 77, 5f, 300f );
		var c = Run( 78, 5f, 300f );
		CollectionAssert.AreEqual( a, b );
		CollectionAssert.AreNotEqual( a, c );
	}

	[TestMethod]
	public void Lightning_KeepsTheMinimumGap_AtAnyRate()
	{
		foreach ( var rate in new[] { 1f, 5f, 8f, 60f } )
		{
			var strikes = Run( 5, rate, 600f );
			Assert.IsTrue( strikes.Count > 0 );
			for ( var i = 1; i < strikes.Count; i++ )
			{
				Assert.IsTrue( strikes[i].At - strikes[i - 1].At >= LightningSchedule.MinGap - 0.06f, $"rate {rate}: gap {strikes[i].At - strikes[i - 1].At}" );
			}

			Assert.IsTrue( strikes.All( s => s.Distance is >= 0f and < 1f ) );
		}
	}

	[TestMethod]
	public void Lightning_FollowsTheRate()
	{
		var strikes = Run( 9, 5f, 600f ).Count; // mean gap 12 s
		Assert.IsTrue( strikes is >= 35 and <= 65, $"{strikes} strikes in 10 minutes at 5/min" );
		Assert.IsTrue( Run( 9, 1f, 600f ).Count < strikes );
	}

	[TestMethod]
	public void Lightning_StopsWithoutRate_AndRestartsWithAFreshGap()
	{
		Assert.AreEqual( 0, Run( 3, 0f, 600f ).Count );

		var schedule = new LightningSchedule( 3 );
		var struck = false;
		for ( var t = 0f; t < 60f; t += 0.1f )
		{
			struck |= schedule.Advance( 0.1f, 8f, out _ );
		}

		Assert.IsTrue( struck );
		Assert.IsFalse( schedule.Advance( 1000f, 0f, out _ ), "no rate, no strike even after a long time" );
		Assert.IsFalse( schedule.Advance( 0.1f, 8f, out _ ), "the rate is back: a new gap is drawn first" );
	}
}
