using System.Globalization;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Progress;
using Schiffe.Core.Rules;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

/// <summary>Daily challenges and the anchor balance: what is picked, what counts, what is paid and what a forged value can bring.</summary>
[TestClass]
public class AnchorsTests
{
	private const long Account = 76561198000000001L;
	private static readonly DateTime First = DateTime.ParseExact( DailyChallenges.FirstDay, "yyyyMMdd", CultureInfo.InvariantCulture );
	private static readonly DateTime Now = First.AddDays( 5 ).AddHours( 18 );

	private static ServiceRecord Record( string[]? unlocked = null, params (string Name, double Sum)[] stats ) =>
		new( unlocked ?? [], stats.Select( s => new KeyValuePair<string, double>( s.Name, s.Sum ) ) );

	private static string Stat( DateTime day ) => DailyChallenges.StatPrefix + DailyChallenges.DayOf( day );

	private static double Slots( params int[] slots ) => slots.Sum( s => (double)DailyChallenges.Completion( "x", s ).Amount );

	private static DailySet Daily( params ChallengeDef[] challenges ) => new( DailyChallenges.DayOf( Now ), Account, challenges );

	/// <summary>Seat 0 fires first and hits <paramref name="hits"/> times in a row; seat 1 only misses. Then <paramref name="surrenders"/> gives up, or the two-ship fleet is sunk.</summary>
	private static MatchOutcome Match( int? surrenders = null, int hits = 1, string map = "atoll", string rules = "salvo", int localSeat = 0, MatchMode mode = MatchMode.VsAiEasy, bool verified = true )
	{
		var set = new RuleSet
		{
			Id = rules,
			Fleet = new List<FleetEntry> { new( new ShipClassDef( "destroyer", 2 ), 2 ) },
			ShotPolicy = ShotPolicy.One,
			RevealOnSunk = RevealOnSunk.ClassOnly,
		};
		var m = new MatchEngine( new MatchSettings( set, new GridShape( 10, 10 ), 7, "anchors" ) );
		m.Start();
		m.CommitFleet( 0, 2 );
		m.CommitFleet( 1, 2 );
		m.SetStartingSeat( 0 );
		var results = new[] { ShotResult.Hit, ShotResult.Sunk( new ShipClassId( "destroyer" ) ), ShotResult.Hit, ShotResult.Sunk( new ShipClassId( "destroyer" ) ) };
		for ( var i = 0; i < (surrenders is null ? results.Length : hits); i++ )
		{
			if ( i > 0 )
			{
				m.Fire( 1, new Coord( i, 5 ) );
				m.Resolve( 0, new Coord( i, 5 ), ShotResult.Miss );
			}

			m.Fire( 0, new Coord( i, 0 ) );
			m.Resolve( 1, new Coord( i, 0 ), results[i] );
		}

		if ( surrenders is { } seat )
		{
			m.Forfeit( seat );
		}

		Assert.AreEqual( MatchPhase.Finished, m.Phase );
		return new MatchOutcome( m.ToRecord(), mode, map, localSeat, verified );
	}

	private static int Advance( ChallengeDef challenge, MatchOutcome outcome, int before = 0 ) => challenge.Advance( before, outcome, MatchStats.From( outcome.Record ) );

	[TestMethod]
	public void ChallengesAreTheSameForAnAccountAllDayAndDistinct()
	{
		var changed = 0;
		for ( var d = 0; d < 400; d++ )
		{
			var day = First.AddDays( d );
			var set = DailyChallenges.For( Account, day );
			CollectionAssert.AreEqual( set.Challenges.ToList(), DailyChallenges.For( Account, day.AddHours( 23.99 ) ).Challenges.ToList() );
			Assert.AreEqual( DailyChallenges.PerDay, set.Challenges.Select( c => c.Kind ).Distinct().Count() );
			Assert.IsTrue( set.Challenges.Count( c => c.Subject is not null ) <= 1, "at most one asks for a map or rule set" );
			changed += set.Challenges.SequenceEqual( DailyChallenges.For( Account, day.AddDays( 1 ) ).Challenges ) ? 0 : 1;
		}

		Assert.IsTrue( changed > 350, $"the challenges changed on {changed} of 400 days" );
	}

	[TestMethod]
	public void TheRefreshReplacesEveryChallengeWithoutProgressOnceADay()
	{
		for ( var d = 0; d < 200; d++ )
		{
			var day = First.AddDays( d );
			var before = DailyChallenges.For( Account, day );
			var state = new ProgressState();
			state.SetChallengeCount( before, 1, 1 );
			Assert.IsTrue( state.CanRefresh( before, null ) );
			Assert.IsTrue( state.Refresh( before, null ) );

			var after = DailyChallenges.For( Account, day, state );
			Assert.AreEqual( before.Challenges[1], after.Challenges[1], "it has progress" );
			Assert.IsFalse( before.Challenges.Contains( after.Challenges[0] ) );
			Assert.IsFalse( before.Challenges.Contains( after.Challenges[2] ) );
			Assert.AreEqual( DailyChallenges.PerDay, after.Challenges.Select( c => c.Kind ).Distinct().Count() );
			Assert.IsTrue( after.Challenges.Count( c => c.Subject is not null ) <= 1 );
			Assert.AreEqual( 1, state.ChallengeCount( after, 1, null ) );
			CollectionAssert.AreEqual( after.Challenges.ToList(), DailyChallenges.For( Account, day.AddHours( 20 ), state.Copy() ).Challenges.ToList() );

			Assert.IsFalse( state.Refresh( after, null ), "once a day" );
			Assert.IsTrue( state.HasRefreshed( after ) );
			var next = DailyChallenges.For( Account, day.AddDays( 1 ), state );
			CollectionAssert.AreEqual( DailyChallenges.For( Account, day.AddDays( 1 ) ).Challenges.ToList(), next.Challenges.ToList(), "the next day starts fresh" );
			Assert.IsTrue( state.CanRefresh( next, null ) );
			state.SetChallengeCount( next, 0, 1 );
			Assert.IsFalse( state.HasRefreshed( next ) );
		}
	}

	[TestMethod]
	public void TheRefreshLeavesChallengesTheBackendHasAsFinished()
	{
		var daily = DailyChallenges.For( Account, Now );
		var state = new ProgressState();
		Assert.IsTrue( state.Refresh( daily, Record( stats: (Stat( Now ), Slots( 0 )) ) ) );
		var after = DailyChallenges.For( Account, Now, state );
		Assert.AreEqual( daily.Challenges[0], after.Challenges[0] );
		Assert.AreNotEqual( daily.Challenges[1], after.Challenges[1] );

		var begun = new ProgressState();
		for ( var slot = 0; slot < DailyChallenges.PerDay; slot++ )
		{
			begun.SetChallengeCount( daily, slot, 1 );
		}

		Assert.IsFalse( begun.Refresh( daily, null ), "nothing to replace" );
		Assert.IsFalse( begun.HasRefreshed( daily ) );
	}

	[TestMethod]
	public void EveryChallengeIsPickedSometimeAndHasItsTexts()
	{
		var seen = Enumerable.Range( 0, 600 ).SelectMany( d => DailyChallenges.For( Account, First.AddDays( d ) ).Challenges ).Distinct().ToList();
		Assert.AreEqual( 5 + MapPresets.AllIds.Count + RuleSetPresets.AllIds.Count, seen.Count );
		var en = Directory.GetFiles( Path.Combine( LocalizationParityTests.LocalizationRoot(), "en" ) ).Select( File.ReadAllText ).ToList();
		foreach ( var c in seen )
		{
			Assert.IsTrue( en.Any( t => t.Contains( $"\"{c.TextToken}\"" ) ), c.TextToken );
			Assert.IsTrue( c.SubjectToken is null || en.Any( t => t.Contains( $"\"{c.SubjectToken}\"" ) ), c.SubjectToken );
		}
	}

	[TestMethod]
	public void TimeUntilTheNextChallengesEndsAtMidnightUtc()
	{
		Assert.AreEqual( TimeSpan.FromHours( 6 ), DailyChallenges.UntilNext( Now ) );
		Assert.AreEqual( TimeSpan.FromDays( 1 ), DailyChallenges.UntilNext( First ) );
	}

	[TestMethod]
	public void ChallengesCountWhatTheMatchRecorded()
	{
		var win = Match();
		Assert.AreEqual( 1, Advance( new( ChallengeKind.Win, 1 ), win ) );
		Assert.AreEqual( 0, Advance( new( ChallengeKind.Win, 1 ), Match( localSeat: 1 ) ) );
		Assert.AreEqual( 1, Advance( new( ChallengeKind.Play, 2 ), Match( localSeat: 1 ) ), "a lost match counts" );
		Assert.AreEqual( 5, Advance( new( ChallengeKind.SinkShips, 10 ), win, before: 3 ) );
		Assert.AreEqual( 10, Advance( new( ChallengeKind.SinkShips, 10 ), win, before: 9 ), "never above the target" );
		Assert.AreEqual( 4, Advance( new( ChallengeKind.LandHits, 30 ), win ), "sinking shots are hits" );
		Assert.AreEqual( 3, Advance( new( ChallengeKind.HitStreak, 3 ), win ) );
		Assert.AreEqual( 2, Advance( new( ChallengeKind.HitStreak, 3 ), Match( surrenders: 1, hits: 1 ), before: 2 ), "streaks are not added up" );
		Assert.AreEqual( 1, Advance( new( ChallengeKind.PlayMap, 1, "atoll" ), win ) );
		Assert.AreEqual( 0, Advance( new( ChallengeKind.PlayMap, 1, "open_sea" ), win ) );
		Assert.AreEqual( 1, Advance( new( ChallengeKind.PlayRules, 1, "salvo" ), win ) );
		Assert.AreEqual( 0, Advance( new( ChallengeKind.PlayRules, 1, "classic" ), win ) );
	}

	[TestMethod]
	public void SurrenderingDoesNotCountAsPlaying()
	{
		foreach ( var c in new ChallengeDef[] { new( ChallengeKind.Play, 2 ), new( ChallengeKind.PlayMap, 1, "atoll" ), new( ChallengeKind.PlayRules, 1, "salvo" ) } )
		{
			Assert.AreEqual( 0, Advance( c, Match( surrenders: 0 ) ), c.Kind.ToString() );
			Assert.AreEqual( 1, Advance( c, Match( surrenders: 1 ) ), "the opponent gave up" );
		}
	}

	[TestMethod]
	public void EachSlotOfTheDayStatIsReadOnItsOwn()
	{
		Assert.IsTrue( DailyChallenges.IsDone( Slots( 0, 2 ), 0 ) );
		Assert.IsFalse( DailyChallenges.IsDone( Slots( 0, 2 ), 1 ) );
		Assert.IsTrue( DailyChallenges.IsDone( Slots( 0, 2 ), 2 ) );
		Assert.IsFalse( DailyChallenges.IsDone( Slots( 0, 0, 0 ), 1 ), "sending one again finishes no other" );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => DailyChallenges.Completion( "20261222", 3 ) );
	}

	[TestMethod]
	public void BalanceAddsUpAchievementsAndChallenges()
	{
		var record = Record( [Achievements.FirstWinId, Achievements.HardWinId, "unknown"], (Stat( First ), Slots( 0, 1, 2 )), (Stat( Now ), Slots( 1, 1 )), ("online.hits", 900) );
		Assert.AreEqual( 200, record.AchievementAnchors );
		Assert.AreEqual( 200 + 45 + 15, record.Balance( Now ) );
		Assert.AreEqual( 0, Record().Balance( Now ) );
		Assert.AreEqual( 2725, Achievements.All.Sum( a => a.Anchors ) );
	}

	[TestMethod]
	public void ForgedStatsNeverPayMoreThanPlayingEverything()
	{
		foreach ( var forged in new[] { 999_999_999, 1e14, 1e30, double.PositiveInfinity, double.NaN, -5, 0.5 } )
		{
			var paid = Record( null, (Stat( Now ), forged) ).Balance( Now );
			Assert.IsTrue( paid is >= 0 and <= 45, $"{forged} paid {paid}" );
		}

		var everyDay = Enumerable.Range( -400, 1200 ).Select( d => (Stat( First.AddDays( d ) ), 999_999_999.0) )
			.Append( ("daily.99999999", 999_999_999) ).Append( ("daily.", 999_999_999) ).Append( ("daily.2026122 ", 999_999_999) ).ToArray();
		Assert.AreEqual( 6 * 45, Record( null, everyDay ).Balance( Now ), "only the days from the first day up to today" );
	}

	[TestMethod]
	public void AMatchFinishesChallengesAndPaysOnceConfirmed()
	{
		var daily = Daily( new( ChallengeKind.Win, 1 ), new( ChallengeKind.SinkShips, 10 ), new( ChallengeKind.PlayMap, 1, "open_sea" ) );
		var report = ProgressReport.Build( Match(), new ProgressState(), automated: false, Record(), daily );

		CollectionAssert.AreEqual( new[] { true, true, false }, report.Challenges.Select( c => c.Moved ).ToList() );
		CollectionAssert.AreEqual( new[] { 0 }, report.Payout.Slots.ToList() );
		Assert.AreEqual( Achievements.All.Where( a => report.NewlyUnlocked.Contains( a.Id ) ).Sum( a => a.Anchors ) + 15, report.Payout.Amount );
		Assert.AreEqual( 1, report.StatsToSubmit.Single( s => s.Key == Stat( Now ) ).Amount );
		Assert.AreEqual( 2, report.Progress.ChallengeCount( daily, 1, null ) );

		Assert.IsFalse( report.Payout.IsConfirmedBy( Record( report.NewlyUnlocked.ToArray() ) ), "the challenge is still missing" );
		Assert.IsTrue( report.Payout.IsConfirmedBy( Record( report.NewlyUnlocked.ToArray(), (Stat( Now ), 1) ) ) );

		var again = ProgressReport.Build( Match(), report.Progress, automated: false, Record( report.NewlyUnlocked.ToArray(), (Stat( Now ), 1) ), daily );
		Assert.IsTrue( again.Payout.IsEmpty, "nothing is paid twice" );
		Assert.AreEqual( 4, again.Progress.ChallengeCount( daily, 1, null ) );
	}

	[TestMethod]
	public void AChallengeFinishedOnAnotherPcIsDoneHereToo()
	{
		var daily = Daily( new( ChallengeKind.Win, 1 ), new( ChallengeKind.Play, 2 ), new( ChallengeKind.LandHits, 30 ) );
		var confirmed = Record( null, (Stat( Now ), Slots( 0 )) );
		Assert.AreEqual( 1, new ProgressState().ChallengeCount( daily, 0, confirmed ) );
		var report = ProgressReport.Build( Match(), new ProgressState(), automated: false, confirmed, daily );
		Assert.AreEqual( 0, report.Payout.Slots.Count );
	}

	[TestMethod]
	public void UncountedAndAutomatedMatchesPayNothing()
	{
		var daily = Daily( new( ChallengeKind.Win, 1 ), new( ChallengeKind.Play, 2 ), new( ChallengeKind.LandHits, 30 ) );
		var unverified = ProgressReport.Build( Match( mode: MatchMode.Online, verified: false ), new ProgressState(), automated: false, Record(), daily );
		Assert.IsTrue( unverified.Payout.IsEmpty );
		Assert.AreEqual( 0, unverified.Challenges.Count );

		var automated = ProgressReport.Build( Match(), new ProgressState(), automated: true, Record(), daily );
		Assert.IsFalse( automated.Payout.IsEmpty, "shown on the result screen" );
		Assert.AreEqual( 0, automated.StatsToSubmit.Count );
	}

	[TestMethod]
	public void CountsBelongToOneDayAndOneAccount()
	{
		var daily = Daily( new( ChallengeKind.Win, 1 ), new( ChallengeKind.Play, 2 ), new( ChallengeKind.LandHits, 30 ) );
		var state = new ProgressState();
		state.SetChallengeCount( daily, 0, 1 );
		state.SetChallengeCount( daily, 2, 12 );
		CollectionAssert.AreEqual( new[] { 0 }, DailyChallenges.Unconfirmed( state, daily, Record() ).ToList() );
		Assert.AreEqual( 0, DailyChallenges.Unconfirmed( state, daily, Record( null, (Stat( Now ), 1) ) ).Count );

		var tomorrow = daily with { Day = DailyChallenges.DayOf( Now.AddDays( 1 ) ) };
		var sibling = daily with { AccountId = Account + 1 };
		foreach ( var other in new[] { tomorrow, sibling } )
		{
			Assert.AreEqual( 0, state.ChallengeCount( other, 2, null ) );
			Assert.AreEqual( 0, DailyChallenges.Unconfirmed( state, other, Record() ).Count );
		}

		state.SetChallengeCount( tomorrow, 1, 1 );
		Assert.AreEqual( 0, state.ChallengeCount( tomorrow, 2, null ), "a new day clears the old counts" );
	}

	[TestMethod]
	public void CumulativeAchievementsUseTheServiceTotals()
	{
		var edited = new ProgressState { TotalShipsSunk = 5000 };
		var sunk98 = Record( null, ("vs_ai_easy.ships_sunk", 60), ("online.ships_sunk", 38) );
		CollectionAssert.Contains( ProgressReport.Build( Match(), new ProgressState(), false, sunk98 ).AchievementsToUnlock.ToList(), Achievements.HundredHullsId );
		var sunk97 = Record( null, ("vs_ai_easy.ships_sunk", 97) );
		CollectionAssert.DoesNotContain( ProgressReport.Build( Match(), edited, false, sunk97 ).AchievementsToUnlock.ToList(), Achievements.HundredHullsId );

		var edits = new ProgressState();
		edits.Wins["vs_ai_hard"] = 500;
		edits.WonRules.UnionWith( RuleSetPresets.AllIds );
		var nineWins = Record( null, ("vs_ai_easy.games_won", 3), ("vs_ai_hard.games_won", 6), ("online.classic.games_won", 1), ("vs_ai_easy.full_fleet.games_won", 1), ("vs_ai_hard.fleet_orders.games_won", 2) );
		var byWins = ProgressReport.Build( Match( rules: "salvo" ), edits, false, nineWins ).AchievementsToUnlock.ToList();
		CollectionAssert.Contains( byWins, Achievements.TenWinsId );
		CollectionAssert.Contains( byWins, Achievements.AllRulesId );
		CollectionAssert.DoesNotContain( byWins, Achievements.HardTenId, "the file doesn't count" );
		CollectionAssert.DoesNotContain( byWins, Achievements.FiftyWinsId );

		var maps = Record( null, ("vs_ai_hard.map_wins.open_sea", 1), ("online.map_wins.archipelago", 2), ("online.map_wins.strait", 1),
			("vs_ai_easy.map_wins.drift_ice", 1), ("vs_ai_normal.map_wins.three_brothers", 1) );
		CollectionAssert.Contains( ProgressReport.Build( Match(), new ProgressState(), false, maps ).AchievementsToUnlock.ToList(), Achievements.LighthouseKeeperId );
	}
}
