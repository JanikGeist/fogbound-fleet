using System.Globalization;
using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Match;
using Schiffe.Core.Progress;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

/// <summary>
/// How fast a new player earns anchors (ADR-0047). The Normal AI stands in for the player: four matches a day against the AI, trying the
/// rule sets and difficulties one after the other. Achievements and challenges are paid by the real rules.
/// </summary>
[TestClass]
public class AnchorPacingTests
{
	private const int Players = 24;
	private const int Days = 5;
	private const int Midrange = 300;
	private static readonly int HighEnd = ShopCatalogue.All.Max( i => i.Price );
	private static readonly DateTime First = DateTime.ParseExact( DailyChallenges.FirstDay, "yyyyMMdd", CultureInfo.InvariantCulture );

	private static readonly (string Rules, AiDifficulty Opponent)[] FirstMatches =
	{
		("classic", AiDifficulty.Easy), ("classic", AiDifficulty.Easy), ("classic", AiDifficulty.Easy), ("classic", AiDifficulty.Normal),
		("fleet_orders", AiDifficulty.Easy), ("fleet_orders", AiDifficulty.Normal), ("salvo", AiDifficulty.Easy), ("classic", AiDifficulty.Normal),
		("full_fleet", AiDifficulty.Normal), ("classic", AiDifficulty.Hard), ("salvo", AiDifficulty.Normal), ("classic", AiDifficulty.Hard),
	};

	private static ISeatController Seat( AiDifficulty difficulty, ulong seed )
	{
		var ai = AiFactory.Create( difficulty );
		return new DelegateSeatController( ( board, rules, count ) =>
		{
			var rng = new DeterministicRng( seed, (ulong)board.ShotsFired );
			return count == 1 ? new[] { ai.ChooseTarget( board, rules, rng ) } : ai.ChooseSalvo( board, rules, rng, count );
		} );
	}

	private static MatchOutcome Play( string rulesId, string mapId, AiDifficulty opponent, ulong seed )
	{
		var rules = RuleSetPresets.All().Single( r => r.Id == rulesId );
		var map = MapPresets.ById( mapId )!;
		var rng = new DeterministicRng( seed, 11 );
		var keepers = new IFleetKeeper[2];
		for ( var s = 0; s < 2; s++ )
		{
			Assert.IsTrue( AiPlacement.TryPlace( map, rules, rng, out var fleet ) );
			keepers[s] = new LocalFleetKeeper( map, rules, fleet );
		}

		var match = new MatchEngine( new MatchSettings( rules, map, seed, "pacing" ) );
		new MatchRunner( match, keepers, new[] { Seat( AiDifficulty.Normal, seed * 2 + 1 ), Seat( opponent, seed * 2 + 2 ) } ).RunToEnd();
		return new MatchOutcome( match.ToRecord(), MatchModes.VsAi( opponent ), mapId, 0, true );
	}

	/// <summary>Everything one player has earned at the end of each day.</summary>
	private static int[] Earned( int player )
	{
		var sums = new Dictionary<string, double>();
		var unlocked = new HashSet<string>();
		var state = new ProgressState();
		var earned = new int[Days];
		for ( var i = 0; i < Days * 4; i++ )
		{
			var now = First.AddDays( i / 4 ).AddHours( 18 );
			var (rules, opponent) = i < FirstMatches.Length ? FirstMatches[i]
				: (RuleSetPresets.AllIds[i % 4], i % 3 == 0 ? AiDifficulty.Hard : AiDifficulty.Normal);
			var map = i < 6 ? "open_sea" : MapPresets.AllIds[i / 2 % MapPresets.AllIds.Count];
			if ( !Compatibility.IsPlayable( MapPresets.ById( map )!, RuleSetPresets.All().Single( r => r.Id == rules ) ) )
			{
				map = "open_sea";
			}

			var outcome = Play( rules, map, opponent, (ulong)(player * 1000 + i + 1) );
			var report = ProgressReport.Build( outcome, state, false, new ServiceRecord( unlocked, sums ), DailyChallenges.For( 76561198000000001L + player, now ) );
			state = report.Progress;
			unlocked.UnionWith( report.AchievementsToUnlock );
			foreach ( var s in report.StatsToSubmit )
			{
				sums[s.Key] = sums.GetValueOrDefault( s.Key ) + s.Amount;
			}

			earned[i / 4] = new ServiceRecord( unlocked, sums ).Balance( now );
		}

		return earned;
	}

	[TestMethod]
	[TestCategory( "Simulation" )]
	public void ANewPlayerGetsAMidrangeSkinEarlyAndAHighEndSkinInTwoToThreeSessions()
	{
		var players = new int[Players][];
		Parallel.For( 0, Players, p => players[p] = Earned( p ) );
		int Median( int day ) => players.Select( p => p[day - 1] ).Order().ElementAt( Players / 2 );
		int Reached( int day, int price ) => players.Count( p => p[day - 1] >= price ) * 100 / Players;
		foreach ( var day in new[] { 1, 2, 3, 4, 5 } )
		{
			Console.WriteLine( $"day {day}: median {Median( day )}, {Reached( day, Midrange )}% reach {Midrange}, {Reached( day, HighEnd )}% reach {HighEnd}" );
		}

		Assert.IsTrue( Reached( 2, Midrange ) >= 90, "a midrange skin after two sessions" );
		Assert.IsTrue( Reached( 1, HighEnd ) == 0 && Reached( 3, HighEnd ) >= 50, "a high-end skin after two to three sessions" );
		var daily = DailyChallenges.PerDay * DailyChallenges.Reward;
		Assert.IsTrue( HighEnd / daily is >= 10 and <= 21, "then it takes weeks" );
		Assert.IsTrue( ShopCatalogue.All.Where( i => i.Kind == ShopItemKind.Colour ).All( i => i.Price <= 3 * daily ), "a colour takes days" );
	}
}
