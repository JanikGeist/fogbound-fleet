using System.Diagnostics;
using Schiffe.Core.Ai;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

[TestClass]
public class AiSimulationTests
{
	public TestContext TestContext { get; set; } = null!;

	private static void AssertOrdering( int games )
	{
		var map = MapPresets.OpenSea;
		var rules = RuleSetPresets.Classic();
		var easy = AiSimulation.Average( AiDifficulty.Easy, map, rules, games );
		var normal = AiSimulation.Average( AiDifficulty.Normal, map, rules, games );
		var hard = AiSimulation.Average( AiDifficulty.Hard, map, rules, games );
		Console.WriteLine( $"Classic/OpenSea {games} games: easy {easy:F1}, normal {normal:F1}, hard {hard:F1}" );
		Assert.IsTrue( hard < normal, $"hard {hard} !< normal {normal}" );
		Assert.IsTrue( normal < easy, $"normal {normal} !< easy {easy}" );
		Assert.IsTrue( hard <= 50, $"hard avg {hard} > 50" );
	}

	[TestMethod]
	public void QuickOrdering_HardBeatsNormalBeatsEasy() => AssertOrdering( 200 );

	[TestMethod]
	[TestCategory( "Simulation" )]
	public void FullOrdering_2000Games() => AssertOrdering( 2000 );

	[TestMethod]
	[DataRow( AiDifficulty.Easy )]
	[DataRow( AiDifficulty.Normal )]
	[DataRow( AiDifficulty.Hard )]
	public void AllRulesAndMaps_TerminateWithValidTargets( AiDifficulty difficulty )
	{
		var ai = AiFactory.Create( difficulty );
		var played = 0;
		foreach ( var map in MapPresets.All() )
		{
			foreach ( var preset in RuleSetPresets.All() )
			{
				foreach ( var reveal in Enum.GetValues<RevealOnSunk>() )
				{
					foreach ( var adjacency in Enum.GetValues<AdjacencyRule>() )
					{
						var rules = preset;
						rules.RevealOnSunk = reveal;
						rules.Adjacency = adjacency;
						if ( !Compatibility.IsPlayable( map, rules ) )
						{
							continue;
						}

						for ( ulong seed = 1; seed <= 3; seed++ )
						{
							AiSimulation.PlayGame( ai, map, rules, seed );
							played++;
						}
					}
				}
			}
		}

		Assert.IsTrue( played > 100, $"only {played} games played" );
	}

	[TestMethod]
	public void FixedShotPolicy_Terminates()
	{
		var rules = RuleSetPresets.Classic();
		rules.ShotPolicy = ShotPolicy.Fixed( 3 );
		foreach ( var d in Enum.GetValues<AiDifficulty>() )
		{
			AiSimulation.PlayGame( AiFactory.Create( d ), MapPresets.OpenSea, rules, 5 );
		}
	}

	[TestMethod]
	[TestCategory( "Simulation" )]
	public void ReportAllCombinations()
	{
		foreach ( var reveal in Enum.GetValues<RevealOnSunk>() )
		{
			var rules = RuleSetPresets.Classic();
			rules.RevealOnSunk = reveal;
			Console.WriteLine( $"{reveal}: " + string.Join( ", ", Enum.GetValues<AiDifficulty>().Select( d => $"{d} {AiSimulation.Average( d, MapPresets.OpenSea, rules, 500 ):F1}" ) ) );
		}
	}

	[TestMethod]
	public void HardDecision_FastOnAtoll()
	{
		var map = MapPresets.Atoll;
		var rules = RuleSetPresets.Classic();
		var board = new TargetBoard( map, rules );
		var rng = new DeterministicRng( 7 );
		var hard = new HardAi();

		// Warm up, then time decisions on an empty board (the worst case: most placements are legal).
		hard.ChooseTarget( board, rules, rng );
		const int runs = 50;
		var sw = Stopwatch.StartNew();
		for ( var i = 0; i < runs; i++ )
		{
			hard.ChooseTarget( board, rules, rng );
		}

		sw.Stop();
		var ms = sw.Elapsed.TotalMilliseconds / runs;
		Console.WriteLine( $"Hard decision on Atoll 12x12: {ms:F3} ms" );
		Assert.IsTrue( ms <= 50, $"{ms} ms per decision" );
	}
}
