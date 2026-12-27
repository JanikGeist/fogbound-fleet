using System.Diagnostics;
using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Tests;

/// <summary>AI vs AI through the real <see cref="MatchEngine"/> and <see cref="MatchRunner"/>.</summary>
[TestClass]
public class MatchSimulationTests
{
	private sealed record Combo( GridShape Map, RuleSet Rules );

	private sealed class Stats
	{
		public int Games;
		public int Finished;
		public int ExtraShotTurns;
		public int Salvos;
		public int Replayed;
	}

	private static readonly (AiDifficulty, AiDifficulty)[] Pairings = BuildPairings();

	private static (AiDifficulty, AiDifficulty)[] BuildPairings()
	{
		var list = new List<(AiDifficulty, AiDifficulty)>();
		foreach ( var a in Enum.GetValues<AiDifficulty>() )
		{
			foreach ( var b in Enum.GetValues<AiDifficulty>() )
			{
				list.Add( (a, b) );
			}
		}

		return list.ToArray();
	}

	/// <summary>Every map x rule preset x reveal mode that is playable.</summary>
	private static List<Combo> Combos()
	{
		var list = new List<Combo>();
		foreach ( var map in MapPresets.All() )
		{
			foreach ( var preset in RuleSetPresets.All() )
			{
				foreach ( var reveal in Enum.GetValues<RevealOnSunk>() )
				{
					var rules = RuleSetPresets.All().Single( r => r.Id == preset.Id ); // a fresh copy: the reveal mode is changed below
					rules.RevealOnSunk = reveal;
					if ( Compatibility.IsPlayable( map, rules ) )
					{
						list.Add( new Combo( map, rules ) );
					}
				}
			}
		}

		return list;
	}

	private static ISeatController AiSeat( IAiStrategy ai, ulong seed ) =>
		new DelegateSeatController( ( board, rules, count ) =>
			count == 1
				? new[] { ai.ChooseTarget( board, rules, new DeterministicRng( seed, (ulong)board.ShotsFired ) ) }
				: ai.ChooseSalvo( board, rules, new DeterministicRng( seed, (ulong)board.ShotsFired ), count ) );

	private static void PlayGame( int index, List<Combo> combos, Stats stats, bool replayCheck )
	{
		var combo = combos[(index / Pairings.Length) % combos.Count];
		var (d0, d1) = Pairings[index % Pairings.Length];
		var seed = 50_000UL + (ulong)index;
		var label = $"game {index} ({combo.Rules.Id}, {combo.Map.Width}x{combo.Map.Height}, {combo.Rules.RevealOnSunk}, {d0} vs {d1}, seed {seed})";

		var placeRng = new DeterministicRng( seed, 11 );
		var keepers = new IFleetKeeper[2];
		for ( var s = 0; s < 2; s++ )
		{
			Assert.IsTrue( AiPlacement.TryPlace( combo.Map, combo.Rules, placeRng, out var fleet ), "placement failed: " + label );
			keepers[s] = new LocalFleetKeeper( combo.Map, combo.Rules, fleet );
		}

		var controllers = new[] { AiSeat( AiFactory.Create( d0 ), seed * 2 + 1 ), AiSeat( AiFactory.Create( d1 ), seed * 2 + 2 ) };
		var fired = new int[2];
		var maxVolley = 1;
		var match = new MatchEngine( new MatchSettings( combo.Rules, combo.Map, seed, "sim-" + index ) );
		var runner = new MatchRunner( match, keepers, controllers, e =>
		{
			if ( e is ShotFired f )
			{
				fired[f.Attacker]++;
				maxVolley = Math.Max( maxVolley, f.VolleySize );
			}
			else if ( e is TurnStarted { Cause: TurnCause.ExtraShot } )
			{
				stats.ExtraShotTurns++;
			}
		} );

		try
		{
			runner.RunToEnd(); // throws on any rejected command or a match that does not end
		}
		catch ( InvalidOperationException ex )
		{
			Assert.Fail( $"{ex.Message}: {label}" );
		}

		Assert.AreEqual( MatchPhase.Finished, match.Phase, label );
		Assert.AreEqual( FinishReason.FleetDestroyed, match.Reason, label );
		Assert.AreEqual( 0, match.ShipsAfloat( 1 - match.Winner ), label );
		stats.Games++;
		stats.Finished++;
		if ( maxVolley > 1 )
		{
			stats.Salvos++;
		}

		if ( replayCheck )
		{
			var json = match.ToRecord().ToJson();
			var parsed = MatchRecord.FromJson( json );
			var replay = MatchReplayer.Replay( parsed );
			Assert.IsTrue( replay.Success, "replay failed: " + label );
			Assert.AreEqual( match.Winner, replay.Match.Winner, label );
			Assert.AreEqual( json, replay.Match.ToRecord().ToJson(), label );
			stats.Replayed++;
		}
	}

	private static Stats Run( int games, int replayEvery )
	{
		var combos = Combos();
		var stats = new Stats();
		var sw = Stopwatch.StartNew();
		for ( var i = 0; i < games; i++ )
		{
			PlayGame( i, combos, stats, i % replayEvery == 0 );
		}

		sw.Stop();
		Console.WriteLine( $"{stats.Games} games over {combos.Count} map/rule/reveal combos x {Pairings.Length} pairings in {sw.Elapsed.TotalSeconds:F1}s; " +
			$"finished {stats.Finished}, salvo games {stats.Salvos}, extra-shot turns {stats.ExtraShotTurns}, replayed {stats.Replayed}" );
		return stats;
	}

	[TestMethod]
	public void FastAiVsAi_AllFinishWithoutRejectedCommands()
	{
		var stats = Run( 300, 10 );
		Assert.AreEqual( 300, stats.Finished );
		Assert.IsTrue( stats.ExtraShotTurns > 0, "extra shot rule never exercised" );
		Assert.IsTrue( stats.Salvos > 0, "salvo rule never exercised" );
		Assert.IsTrue( stats.Replayed >= 30 );
	}

	[TestMethod]
	[TestCategory( "Simulation" )]
	public void Full_10000AiVsAiGames()
	{
		var stats = Run( 10_000, 20 );
		Assert.AreEqual( 10_000, stats.Finished );
		Assert.IsTrue( stats.ExtraShotTurns > 0 );
		Assert.IsTrue( stats.Salvos > 0 );
		Assert.IsTrue( stats.Replayed >= 500 );
	}
}
