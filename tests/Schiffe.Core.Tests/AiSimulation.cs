using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

/// <summary>
/// Plays one AI against a random fleet without the match engine: a <see cref="LocalFleetKeeper"/> answers, the
/// strategy only ever sees the <see cref="TargetBoard"/>.
/// </summary>
internal static class AiSimulation
{
	/// <summary>Runs one game and returns the number of shots until every ship is sunk.</summary>
	public static int PlayGame( IAiStrategy ai, GridShape map, RuleSet rules, ulong seed )
	{
		var placeRng = new DeterministicRng( seed, 1 );
		var aiRng = new DeterministicRng( seed, 2 );
		Assert.IsTrue( AiPlacement.TryPlace( map, rules, placeRng, out var fleet ), $"placement failed ({rules.Id}, seed {seed})" );

		var keeper = new LocalFleetKeeper( map, rules, fleet );
		var board = new TargetBoard( map, rules );
		var shots = 0;
		var budget = map.WaterCount;
		while ( !keeper.AllSunk )
		{
			var count = rules.ShotPolicy.Kind == ShotPolicyKind.One ? 1 : Math.Max( 1, rules.ShotPolicy.ShotsFor( rules.ShipCount ) );
			var targets = count == 1
				? new[] { ai.ChooseTarget( board, rules, aiRng ) }
				: ai.ChooseSalvo( board, rules, aiRng, count ).ToArray();
			Assert.IsTrue( targets.Length > 0, "AI returned no target" );
			Assert.AreEqual( targets.Length, targets.Distinct().Count(), "salvo cells must be distinct" );
			foreach ( var t in targets )
			{
				Assert.IsTrue( board.CanTarget( t ), $"invalid target {t} ({rules.Id}, seed {seed})" );
				board.Apply( t, keeper.Answer( t ) );
				shots++;
				if ( keeper.AllSunk )
				{
					break;
				}
			}

			Assert.IsTrue( shots <= budget, "more shots than water cells" );
		}

		return shots;
	}

	/// <summary>Average shots over <paramref name="games"/> seeded games.</summary>
	public static double Average( AiDifficulty difficulty, GridShape map, RuleSet rules, int games, ulong seedBase = 1000 )
	{
		var ai = AiFactory.Create( difficulty );
		long total = 0;
		for ( var i = 0; i < games; i++ )
		{
			total += PlayGame( ai, map, rules, seedBase + (ulong)i );
		}

		return (double)total / games;
	}
}
