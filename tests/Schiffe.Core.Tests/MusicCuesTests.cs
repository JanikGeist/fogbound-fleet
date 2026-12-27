using Schiffe.Core.Match;
using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

[TestClass]
public class MusicCuesTests
{
	[TestMethod]
	public void BattleIsQuietUntilAFleetIsNearlyGone()
	{
		Assert.AreEqual( MusicCue.Placement, MusicCues.InMatch( MatchPhase.Placement, 5, 5, 5 ) );
		Assert.AreEqual( MusicCue.None, MusicCues.InMatch( MatchPhase.CoinToss, 5, 5, 5 ) );
		Assert.AreEqual( MusicCue.None, MusicCues.InMatch( MatchPhase.Battle, 3, 4, 5 ) );
		Assert.AreEqual( MusicCue.Tense, MusicCues.InMatch( MatchPhase.Battle, 2, 5, 5 ) );
		Assert.AreEqual( MusicCue.Tense, MusicCues.InMatch( MatchPhase.Battle, 5, 2, 5 ) );
		Assert.AreEqual( MusicCue.None, MusicCues.InMatch( MatchPhase.Battle, 4, 10, 10 ) );
		Assert.AreEqual( MusicCue.Tense, MusicCues.InMatch( MatchPhase.Battle, 3, 10, 10 ) );
		Assert.AreEqual( MusicCue.None, MusicCues.InMatch( MatchPhase.Battle, 1, 1, 1 ), "a single ship is not nearly gone at the start" );
	}

	[TestMethod]
	public void EveryCueHasItsFile()
	{
		var assets = Path.Combine( LocalizationParityTests.RepoRootPath(), "Assets" );
		Assert.IsNull( MusicCues.Sound( MusicCue.None ) );
		foreach ( var cue in Enum.GetValues<MusicCue>().Where( c => c != MusicCue.None ) )
		{
			var sound = Path.Combine( assets, MusicCues.Sound( cue )! );
			Assert.IsTrue( File.Exists( sound ), sound );
			Assert.IsTrue( File.Exists( Path.ChangeExtension( sound, ".ogg" ) ), $"no file for {cue}" );
			Assert.IsTrue( MusicCues.Fade( cue ) > 0f );
		}

	}

	[TestMethod]
	public void MusicTakesBreaksButNotOnTheResultScreen()
	{
		var random = new Random( 5 );
		foreach ( var cue in Enum.GetValues<MusicCue>().Where( c => c != MusicCue.None ) )
		{
			var pacing = new MusicPacing( cue, () => 0.5f );
			Assert.IsTrue( pacing.Playing, $"{cue} starts with music" );
			pacing = new MusicPacing( cue, random.NextSingle );
			int quiet = 0, changes = 0;
			for ( var second = 0; second < 3600; second++ )
			{
				var before = pacing.Playing;
				pacing.Advance( 1f );
				quiet += pacing.Playing ? 0 : 1;
				changes += pacing.Playing != before ? 1 : 0;
			}

			if ( cue is MusicCue.Victory or MusicCue.Defeat )
			{
				Assert.AreEqual( 0, quiet, $"{cue} always plays" );
			}
			else
			{
				Assert.IsTrue( quiet is > 1000 and < 2000, $"{cue}: {quiet} s quiet in an hour" );
				Assert.IsTrue( changes is > 25 and < 60, $"{cue}: {changes} changes" );
			}
		}

		Assert.IsFalse( new MusicPacing( MusicCue.Placement, () => 0.1f ).Playing, "some placements start quiet" );
	}
}
