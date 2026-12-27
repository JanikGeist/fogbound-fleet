using Schiffe.Core.Settings;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

[TestClass]
public class ShotVfxTests
{
	[TestMethod]
	public void FireBudget_FlamesThenSmokeOnlyThenNothing_NeverAboveTheCap()
	{
		var used = 0;
		var full = 0;
		var smoke = 0;
		var none = 0;
		for ( var i = 0; i < 40; i++ )
		{
			var d = FireBudget.Next( used );
			used += FireBudget.Cost( d );
			Assert.IsTrue( used <= FireBudget.EmittersPerZone );
			switch ( d )
			{
				case FireDetail.Full: full++; break;
				case FireDetail.SmokeOnly: smoke++; break;
				default: none++; break;
			}
		}

		Assert.AreEqual( 7, full ); // 70 % of the 20 emitters go to flames
		Assert.AreEqual( 6, smoke ); // then smoke only up to the cap
		Assert.AreEqual( 27, none );
		Assert.AreEqual( FireDetail.SmokeOnly, FireBudget.Next( 19 ) );
		Assert.AreEqual( FireDetail.None, FireBudget.Next( 20 ) );
	}

	[TestMethod]
	public void SinkEvents_AreOrderedInsideTheSequenceAndEmptyWhenOff()
	{
		Assert.AreEqual( 0, ShotTiming.SinkEvents( CinematicsMode.Off ).Count );
		foreach ( var mode in new[] { CinematicsMode.Full, CinematicsMode.Short } )
		{
			var events = ShotTiming.SinkEvents( mode );
			var end = ShotTiming.SinkSequence( mode );
			Assert.IsTrue( events.Count >= 5 );
			for ( var i = 0; i < events.Count; i++ )
			{
				Assert.IsTrue( events[i].At > 0f && events[i].At < end );
				Assert.IsTrue( i == 0 || events[i].At >= events[i - 1].At );
			}

			Assert.AreEqual( SinkBeat.Gurgle, events[^1].Beat );
		}
	}

	[TestMethod]
	public void SinkingTakesFourToSixSecondsInFull_ShorterInShort_NoneWhenOff()
	{
		var full = ShotTiming.Total( CinematicsMode.Full, 30000f, sinks: true );
		Assert.IsTrue( ShotTiming.SinkSequence( CinematicsMode.Full ) is >= 4f and <= 6f );
		Assert.IsTrue( full < ShotTiming.SinkingTimeout );
		Assert.IsTrue( ShotTiming.SinkSequence( CinematicsMode.Short ) < ShotTiming.SinkSequence( CinematicsMode.Full ) );
		Assert.AreEqual( 0f, ShotTiming.SinkSequence( CinematicsMode.Off ) );
	}

	[TestMethod]
	public void ShotMix_LoudnessFollowsTheRole()
	{
		Assert.IsTrue( ShotMix.Volume( ShotRole.Incoming, ShotBeat.Fire ) < ShotMix.Volume( ShotRole.Outgoing, ShotBeat.Fire ) );
		Assert.IsTrue( ShotMix.Volume( ShotRole.Incoming, ShotBeat.Flight ) > ShotMix.Volume( ShotRole.Outgoing, ShotBeat.Flight ) );
		Assert.AreEqual( ShotMix.Volume( ShotRole.Outgoing, ShotBeat.Hit ), ShotMix.Volume( ShotRole.Incoming, ShotBeat.Hit ) );
		Assert.IsTrue( ShotMix.FlightPitch( ShotRole.Outgoing, 1f ) > ShotMix.FlightPitch( ShotRole.Outgoing, 0f ) );
	}

	[TestMethod]
	public void ShotMix_GunVoiceFollowsTheShipClass()
	{
		Assert.AreEqual( GunSize.Small, ShotMix.GunFor( "destroyer" ) );
		Assert.AreEqual( GunSize.Small, ShotMix.GunFor( "submarine" ) );
		Assert.AreEqual( GunSize.Medium, ShotMix.GunFor( "cruiser" ) );
		Assert.AreEqual( GunSize.Large, ShotMix.GunFor( "battleship" ) );
		Assert.AreEqual( GunSize.AntiAir, ShotMix.GunFor( "carrier" ) );
		Assert.AreEqual( GunSize.Medium, ShotMix.GunFor( null ), "an unknown ship must not leak its class" );
	}

	[TestMethod]
	public void ShotMix_ShellRushEndsWhenTheShellLands()
	{
		foreach ( var role in new[] { ShotRole.Outgoing, ShotRole.Incoming } )
		{
			foreach ( var flight in new[] { 0.27f, 0.6f, 1.1f, 1.6f } )
			{
				var seek = ShotMix.RushSeek( role, flight );
				Assert.IsTrue( seek is >= 0f and < ShotMix.RushSeconds );

				// The file time left at the start equals what the pitch ramp consumes during the flight (or more, when it is clamped).
				var consumed = flight * (ShotMix.FlightPitchStart( role ) + 0.2f);
				Assert.IsTrue( System.Math.Abs( (ShotMix.RushSeconds - seek) - consumed ) < 0.11f || seek == 0f );
			}
		}

		Assert.AreEqual( 0f, ShotMix.RushSeek( ShotRole.Outgoing, 2.5f ), "a long flight plays the whole rush" );
		Assert.IsTrue( ShotMix.RushSeek( ShotRole.Outgoing, 0.3f ) > ShotMix.RushSeek( ShotRole.Outgoing, 1.0f ), "a shorter flight starts later in the file" );
	}

	[TestMethod]
	public void ShotMix_LoneFireIsSmall_ClusterIsLarge()
	{
		Assert.IsFalse( ShotMix.IsFireCluster( 0 ) );
		Assert.IsFalse( ShotMix.IsFireCluster( 1 ) );
		Assert.IsTrue( ShotMix.IsFireCluster( 2 ) );
	}

	[TestMethod]
	public void FiringOrder_IsAPermutation_AndEveryShipCanFireFirst()
	{
		var rng = new System.Random( 1 );
		var first = new HashSet<int>();
		for ( var n = 0; n < 200; n++ )
		{
			var order = ShotMix.FiringOrder( 5, rng );
			CollectionAssert.AreEquivalent( new[] { 0, 1, 2, 3, 4 }, order.ToArray() );
			first.Add( order[0] );
		}

		Assert.AreEqual( 5, first.Count );
		Assert.AreEqual( 0, ShotMix.FiringOrder( 0, rng ).Count );
	}

	[TestMethod]
	public void Nearest_PicksTheSmallestDistances()
	{
		var n = ShotMix.Nearest( new[] { 5f, 1f, 9f, 3f, 7f }, 3 );
		CollectionAssert.AreEqual( new[] { 1, 3, 0 }, n.ToArray() );
		Assert.AreEqual( 2, ShotMix.Nearest( new[] { 2f, 1f }, 6 ).Count );
	}

	[TestMethod]
	public void WindVolume_GrowsWithTheWindAndStaysBounded()
	{
		Assert.AreEqual( 0f, AmbienceMix.WindVolume( 0.5f ) );
		Assert.IsTrue( AmbienceMix.WindVolume( 6f ) > AmbienceMix.WindVolume( 2f ) );
		Assert.AreEqual( 0.8f, AmbienceMix.WindVolume( 90f ) );
	}

	[TestMethod]
	public void SeaBed_FollowsTheAmbienceIdAndDefaultsToClear()
	{
		Assert.AreEqual( SoundIds.SeaStorm, SoundIds.SeaBed( "sea_storm" ) );
		Assert.AreEqual( SoundIds.SeaCalm, SoundIds.SeaBed( "sea_calm" ) );
		Assert.AreEqual( SoundIds.SeaClear, SoundIds.SeaBed( "" ) );
		Assert.AreEqual( SoundIds.SeaClear, SoundIds.SeaBed( null ) );
	}

	[TestMethod]
	public void Stings_ComeMoreOftenAndLouderInRoughWeather()
	{
		Assert.IsTrue( AmbienceMix.CrashInterval( 130f ).Max < AmbienceMix.CrashInterval( 8f ).Min );
		Assert.IsTrue( AmbienceMix.CrashVolume( 130f ) > AmbienceMix.CrashVolume( 8f ) );
		Assert.AreEqual( (0f, 0f), AmbienceMix.GustInterval( 1f ) );
		Assert.IsTrue( AmbienceMix.GustInterval( 24f ).Min < AmbienceMix.GustInterval( 6f ).Min );
		Assert.AreEqual( 0.8f, AmbienceMix.GustVolume( 90f ), 0.0001f );
	}

	[TestMethod]
	public void FireBudget_CapFollowsTheQualityAndNeverPassesTwenty()
	{
		Assert.AreEqual( 10, FireBudget.CapFor( GraphicsQuality.Low ) );
		Assert.AreEqual( 16, FireBudget.CapFor( GraphicsQuality.Medium ) );
		Assert.AreEqual( 20, FireBudget.CapFor( GraphicsQuality.High ) );
		foreach ( var q in new[] { GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High } )
		{
			var cap = FireBudget.CapFor( q );
			var used = 0;
			var smokeOnly = 0;
			for ( var i = 0; i < 50; i++ )
			{
				var d = FireBudget.Next( used, cap );
				used += FireBudget.Cost( d );
				smokeOnly += d == FireDetail.SmokeOnly ? 1 : 0;
				Assert.IsTrue( used <= cap );
			}

			Assert.IsTrue( used >= cap - 1, "the cap is used up" );
			Assert.IsTrue( smokeOnly >= 2, "the smoke-only fallback exists" );
		}

		Assert.AreEqual( FireDetail.None, FireBudget.Next( 0, 0 ) );
		Assert.AreEqual( FireDetail.Full, FireBudget.Next( -5, 99 ) ); // a bad count counts as empty, a bad cap is clamped to 20
	}

	[TestMethod]
	public void VfxMath_FlashGrowsWithTheGun_ReduceMotionSoftensLights()
	{
		Assert.IsTrue( VfxMath.MuzzleSize( GunSize.Large ) > VfxMath.MuzzleSize( GunSize.Medium ) );
		Assert.IsTrue( VfxMath.MuzzleSize( GunSize.Medium ) > VfxMath.MuzzleSize( GunSize.Small ) );
		Assert.AreEqual( 1f, VfxMath.LightStrength( false ) );
		Assert.IsTrue( VfxMath.LightStrength( true ) < 0.5f );
		Assert.AreEqual( 0f, VfxMath.FlickerDepth( true ) );
		Assert.AreEqual( 1f, VfxMath.FlickerDepth( false ) );
	}

	[TestMethod]
	public void VfxMath_SmokeIsLiftedInGloomAndDarkenedInMist_AndStaysInRange()
	{
		Assert.AreEqual( 0.1f, VfxMath.SmokeTone( 0.1f, 0f, 0f ), 1e-5f );
		Assert.IsTrue( VfxMath.SmokeTone( 0.1f, 1f, 0f ) > 0.25f ); // storm: dark smoke still shows on dark water
		Assert.IsTrue( VfxMath.SmokeTone( 0.8f, 0f, 1f ) < 0.6f ); // mist: pale smoke does not vanish in pale haze
		Assert.AreEqual( 1f, VfxMath.SmokeTone( 0.95f, 1f, 0f ) ); // clamped
		Assert.AreEqual( 0f, VfxMath.SmokeTone( -1f, 0f, 0f ) );
	}
}
