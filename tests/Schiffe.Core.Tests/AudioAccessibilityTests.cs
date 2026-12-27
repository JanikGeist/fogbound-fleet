using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

[TestClass]
public class AudioAccessibilityTests
{
	[TestMethod]
	public void FullRangeIsUnity()
	{
		Assert.AreEqual( 1f, AudioAccessibility.CompressorGain( DynamicRange.Full, 0.9f ) );
		Assert.AreEqual( 1f, AudioAccessibility.CompressorGain( DynamicRange.Full, 0.01f ) );
	}

	[TestMethod]
	public void ReducedLowersLoudAndRaisesQuiet()
	{
		Assert.IsTrue( 0.95f * AudioAccessibility.CompressorGain( DynamicRange.Reduced, 0.95f ) < 0.95f );
		Assert.IsTrue( 0.1f * AudioAccessibility.CompressorGain( DynamicRange.Reduced, 0.1f ) > 0.1f );
	}

	[TestMethod]
	public void ReducedNeverClipsAndNarrowsTheRange()
	{
		for ( var p = 0.01f; p <= 1f; p += 0.01f )
		{
			Assert.IsTrue( p * AudioAccessibility.CompressorGain( DynamicRange.Reduced, p ) <= 1f + 1e-5f );
		}

		var spreadIn = 0.9f / 0.1f;
		var spreadOut = 0.9f * AudioAccessibility.CompressorGain( DynamicRange.Reduced, 0.9f ) / (0.1f * AudioAccessibility.CompressorGain( DynamicRange.Reduced, 0.1f ));
		Assert.IsTrue( spreadOut < spreadIn );
	}

	[TestMethod]
	public void ReducedHandlesSilenceAndNaN()
	{
		Assert.AreEqual( AudioAccessibility.MakeUp, AudioAccessibility.CompressorGain( DynamicRange.Reduced, 0f ) );
		Assert.AreEqual( 1f, AudioAccessibility.CompressorGain( DynamicRange.Reduced, float.NaN ) );
	}

	[TestMethod]
	public void SmoothAttacksFasterThanItReleases()
	{
		var down = AudioAccessibility.Smooth( 1f, 0.5f, 0.02f );
		var up = AudioAccessibility.Smooth( 0.5f, 1f, 0.02f );
		Assert.IsTrue( 1f - down > up - 0.5f );
		Assert.AreEqual( 0.7f, AudioAccessibility.Smooth( 0.7f, 0.7f, 0.1f ), 1e-6f );
	}

	[TestMethod]
	public void DownmixAveragesChannels()
	{
		Assert.AreEqual( 0.5f, AudioAccessibility.Downmix( new[] { 1f, 0f } ), 1e-6f );
		Assert.AreEqual( 0f, AudioAccessibility.Downmix( ReadOnlySpan<float>.Empty ) );
	}

	[TestMethod]
	public void CaptionGateSuppressesRepeatsWhileShown()
	{
		var gate = new CaptionGate();
		Assert.IsTrue( gate.TryShow( CaptionKind.Thunder, 10f ) );
		Assert.IsFalse( gate.TryShow( CaptionKind.Thunder, 11f ) );
		Assert.IsTrue( gate.TryShow( CaptionKind.ShipSunk, 11f ) );
		Assert.IsTrue( gate.TryShow( CaptionKind.Thunder, 12.6f ) );
		gate.Reset();
		Assert.IsTrue( gate.TryShow( CaptionKind.Thunder, 12.7f ) );
	}

	[TestMethod]
	public void EveryCaptionHasADistinctToken()
	{
		var tokens = Enum.GetValues<CaptionKind>().Select( Captions.Token ).ToList();
		Assert.AreEqual( tokens.Count, tokens.Distinct().Count() );
	}
}
