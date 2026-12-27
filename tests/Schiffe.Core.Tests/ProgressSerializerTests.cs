using Schiffe.Core.Progress;

namespace Schiffe.Core.Tests;

[TestClass]
public class ProgressSerializerTests
{
	[TestMethod]
	public void RoundTripKeepsEverything()
	{
		var state = new ProgressState { TotalShipsSunk = 123_456_789_012L };
		state.WonMaps.Add( "open_sea" );
		state.WonMaps.Add( "atoll" );
		state.WonRules.Add( "salvo" );
		state.Wins["online"] = 12;
		state.UnlockedAchievements.Add( Achievements.FirstWinId );
		state.UnlockedAchievements.Add( Achievements.HundredHullsId );

		var back = ProgressSerializer.Deserialize( ProgressSerializer.Serialize( state ) );

		Assert.AreEqual( 123_456_789_012L, back.TotalShipsSunk );
		CollectionAssert.AreEqual( new[] { "atoll", "open_sea" }, back.WonMaps.ToArray(), "sets are written sorted" );
		CollectionAssert.AreEqual( new[] { "salvo" }, back.WonRules.ToArray() );
		Assert.AreEqual( 12, back.TotalWins );
		Assert.AreEqual( 0, ProgressSerializer.Deserialize( "{ \"wins\": { \"online\": -3, \"vs_ai_easy\": \"many\" } }" ).TotalWins );
		CollectionAssert.AreEqual( new[] { Achievements.FirstWinId, Achievements.HundredHullsId }, back.UnlockedAchievements.ToArray() );
	}

	[TestMethod]
	public void MatchesPlayedAreKeptAndOlderFilesGiveTheWins()
	{
		var played = new ProgressState { MatchesPlayed = 3 };
		Assert.AreEqual( 3, ProgressSerializer.Deserialize( ProgressSerializer.Serialize( played ) ).MatchesPlayed );
		Assert.AreEqual( 3, played.Copy().MatchesPlayed );
		Assert.AreEqual( 5, ProgressSerializer.Deserialize( "{ \"wins\": { \"online\": 5 } }" ).MatchesPlayed );
		Assert.AreEqual( 0, ProgressSerializer.Deserialize( "{ \"matchesPlayed\": -4 }" ).MatchesPlayed );
	}

	[TestMethod]
	public void OutputIsVersionedAndStable()
	{
		var state = new ProgressState();
		state.WonMaps.Add( "open_sea" );
		var json = ProgressSerializer.Serialize( state );
		StringAssert.Contains( json, "\"progressVersion\": " + ProgressState.CurrentProgressVersion );
		Assert.AreEqual( json, ProgressSerializer.Serialize( ProgressSerializer.Deserialize( json ) ) );
	}

	[TestMethod]
	public void EmptyOrBlankInputGivesAnEmptyState()
	{
		foreach ( var input in new string?[] { null, "", "   " } )
		{
			var s = ProgressSerializer.Deserialize( input );
			Assert.AreEqual( 0, s.TotalShipsSunk );
			Assert.AreEqual( 0, s.WonMaps.Count );
			Assert.AreEqual( 0, s.UnlockedAchievements.Count );
		}
	}

	[TestMethod]
	public void CorruptJsonGivesAnEmptyStateAndNeverThrows()
	{
		foreach ( var input in new[] { "{", "not json", "{\"totalShipsSunk\": ", "[1,2]", "42", "\"text\"", "null" } )
		{
			var s = ProgressSerializer.Deserialize( input );
			Assert.AreEqual( 0, s.TotalShipsSunk, input );
			Assert.AreEqual( 0, s.UnlockedAchievements.Count, input );
		}
	}

	[TestMethod]
	public void WrongTypedFieldsKeepTheirDefaultAndTheRestStillLoads()
	{
		var json = "{ \"progressVersion\": 1, \"totalShipsSunk\": \"lots\", \"wonMaps\": \"open_sea\", \"achievements\": [\"first_win\"] }";
		var s = ProgressSerializer.Deserialize( json );

		Assert.AreEqual( 0, s.TotalShipsSunk );
		Assert.AreEqual( 0, s.WonMaps.Count, "a string is not a list" );
		CollectionAssert.AreEqual( new[] { "first_win" }, s.UnlockedAchievements.ToArray() );
	}

	[TestMethod]
	public void NonStringListEntriesAreSkipped()
	{
		var json = "{ \"wonMaps\": [\"atoll\", 5, null, \"\", \"  \", {\"x\":1}, true], \"achievements\": [] }";
		var s = ProgressSerializer.Deserialize( json );
		CollectionAssert.AreEqual( new[] { "atoll" }, s.WonMaps.ToArray() );
	}

	[TestMethod]
	public void NegativeSunkShipsClampToZero()
	{
		var s = ProgressSerializer.Deserialize( "{ \"totalShipsSunk\": -4 }" );
		Assert.AreEqual( 0, s.TotalShipsSunk );
	}

	[TestMethod]
	public void UnknownFieldsAreDroppedOnTheNextSave()
	{
		var s = ProgressSerializer.Deserialize( "{ \"progressVersion\": 1, \"futureField\": { \"a\": 1 }, \"totalShipsSunk\": 3 }" );
		var saved = ProgressSerializer.Serialize( s );
		StringAssert.DoesNotMatch( saved, new System.Text.RegularExpressions.Regex( "futureField" ) );
		Assert.AreEqual( 3, ProgressSerializer.Deserialize( saved ).TotalShipsSunk );
	}

	[TestMethod]
	public void FileFromANewerBuildIsReadBestEffort()
	{
		var s = ProgressSerializer.Deserialize( "{ \"progressVersion\": 99, \"totalShipsSunk\": 7, \"achievements\": [\"online_win\"] }" );
		Assert.AreEqual( 7, s.TotalShipsSunk );
		CollectionAssert.AreEqual( new[] { "online_win" }, s.UnlockedAchievements.ToArray() );
	}

	[TestMethod]
	public void SerializeRefusesNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>( () => ProgressSerializer.Serialize( null! ) );
	}

	[TestMethod]
	public void CopyIsIndependentOfTheOriginal()
	{
		var state = new ProgressState { TotalShipsSunk = 5 };
		state.WonMaps.Add( "open_sea" );
		var copy = state.Copy();
		copy.WonMaps.Add( "atoll" );
		copy.UnlockedAchievements.Add( Achievements.FirstWinId );
		copy.TotalShipsSunk = 9;

		Assert.AreEqual( 1, state.WonMaps.Count );
		Assert.AreEqual( 0, state.UnlockedAchievements.Count );
		Assert.AreEqual( 5, state.TotalShipsSunk );
	}

	[TestMethod]
	public void SeenHintsRoundTripAndOlderFilesHaveNone()
	{
		var state = new ProgressState();
		Assert.IsTrue( state.MarkSeen( Hints.BattleControls ) );
		Assert.IsTrue( state.MarkSeen( Hints.PlacementControls ) );

		var back = ProgressSerializer.Deserialize( ProgressSerializer.Serialize( state ) );
		Assert.IsTrue( back.HasSeen( Hints.BattleControls ) );
		Assert.IsTrue( back.HasSeen( Hints.PlacementControls ) );

		var old = ProgressSerializer.Deserialize( "{ \"progressVersion\": 1, \"totalShipsSunk\": 2 }" );
		Assert.IsFalse( old.HasSeen( Hints.BattleControls ), "a file from before the hints shows them once" );
		Assert.AreEqual( 2, old.TotalShipsSunk );
	}

	[TestMethod]
	public void MarkSeenIsIdempotentAndRefusesBlankIds()
	{
		var state = new ProgressState();
		Assert.IsTrue( state.MarkSeen( Hints.BattleControls ) );
		Assert.IsFalse( state.MarkSeen( Hints.BattleControls ), "already recorded: nothing to save" );
		Assert.AreEqual( 1, state.SeenHints.Count );
		Assert.ThrowsExactly<ArgumentException>( () => state.MarkSeen( " " ) );
	}

	[TestMethod]
	public void WrongTypedSeenHintsKeepTheRestOfTheFile()
	{
		var s = ProgressSerializer.Deserialize( "{ \"seenHints\": \"controls.battle\", \"achievements\": [\"first_win\"] }" );
		Assert.AreEqual( 0, s.SeenHints.Count );
		CollectionAssert.AreEqual( new[] { "first_win" }, s.UnlockedAchievements.ToArray() );
	}

	[TestMethod]
	public void CopyKeepsSeenHintsIndependently()
	{
		var state = new ProgressState();
		state.MarkSeen( Hints.PlacementControls );
		var copy = state.Copy();
		copy.MarkSeen( Hints.BattleControls );

		Assert.IsTrue( copy.HasSeen( Hints.PlacementControls ), "a match report must not forget acknowledged hints" );
		Assert.IsFalse( state.HasSeen( Hints.BattleControls ) );
	}

	[TestMethod]
	public void DailyCountsRoundTripAndSurviveBadValues()
	{
		var state = new ProgressState { DailyKey = "20261222-7" };
		state.DailyCounts[1] = 4;
		var back = ProgressSerializer.Deserialize( ProgressSerializer.Serialize( state ) );
		Assert.AreEqual( "20261222-7", back.DailyKey );
		CollectionAssert.AreEqual( new[] { 0, 4, 0 }, back.DailyCounts );

		var bad = ProgressSerializer.Deserialize( "{ \"dailyKey\": \"x\", \"dailyCounts\": [\"a\", -3, 5, 9, 9], \"totalShipsSunk\": 2 }" );
		CollectionAssert.AreEqual( new[] { 0, 0, 5 }, bad.DailyCounts );
		Assert.AreEqual( 2, bad.TotalShipsSunk );
	}

	[TestMethod]
	public void LocalizationTokensExistInEnglishAndGerman()
	{
		var root = LocalizationParityTests.LocalizationRoot();
		var en = ReadKeys( System.IO.Path.Combine( root, "en", "achievements.json" ) );
		var de = ReadKeys( System.IO.Path.Combine( root, "de", "achievements.json" ) );

		CollectionAssert.AreEquivalent( en.Keys.ToList(), de.Keys.ToList() );
		foreach ( var def in Achievements.All )
		{
			Assert.IsTrue( en.ContainsKey( def.NameToken ), def.NameToken );
			Assert.IsTrue( en.ContainsKey( def.DescriptionToken ), def.DescriptionToken );
			Assert.IsTrue( de.ContainsKey( def.NameToken ), def.NameToken );
			Assert.IsTrue( de.ContainsKey( def.DescriptionToken ), def.DescriptionToken );
		}
	}

	private static Dictionary<string, string> ReadKeys( string path )
	{
		using var doc = System.Text.Json.JsonDocument.Parse( System.IO.File.ReadAllText( path ) );
		var map = new Dictionary<string, string>();
		foreach ( var p in doc.RootElement.EnumerateObject() )
		{
			Assert.IsFalse( string.IsNullOrWhiteSpace( p.Value.GetString() ), p.Name );
			map.Add( p.Name, p.Value.GetString()! );
		}

		return map;
	}

	[TestMethod]
	public void ReplacedChallengesSurviveARoundTripAndBadEntriesAreSkipped()
	{
		var state = new ProgressState { DailyKey = "20261224-1" };
		state.DailyReplaced[2] = true;
		CollectionAssert.AreEqual( new[] { false, false, true }, ProgressSerializer.Deserialize( ProgressSerializer.Serialize( state ) ).DailyReplaced );

		var bad = ProgressSerializer.Deserialize( "{ \"dailyKey\": \"20261224-1\", \"dailyCounts\": [1, 0, 0], \"dailyReplaced\": [\"x\", -1, 1, 9] }" );
		CollectionAssert.AreEqual( new[] { false, true, false }, bad.DailyReplaced );
		var old = ProgressSerializer.Deserialize( "{ \"dailyKey\": \"20261224-1\", \"dailyCounts\": [1, 0, 0] }" );
		Assert.IsFalse( old.DailyReplaced.Any( r => r ) );
	}
}
