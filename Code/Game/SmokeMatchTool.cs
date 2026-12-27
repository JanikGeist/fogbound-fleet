using System.Threading.Tasks;
using Editor.Mcp;
using Schiffe.Core.Ai;

namespace Schiffe.Game;

/// <summary>Project MCP tools for automation (architecture §10, in-engine smoke test).</summary>
[McpToolset( "schiffe", "Fogbound Fleet project tools: seeded smoke matches in the battle scene" )]
public static class SmokeMatchTool
{
	/// <summary>
	/// Plays seeded AI-vs-AI matches in the running battle scene at accelerated speed and reports, per match: finished,
	/// winner seat, turns, shots, rejected match commands, console errors/warnings, presentation timeouts and
	/// hidden-information violations. Passed is true only if every match finished with all of those at zero.
	/// Requires play mode in scenes/hunting ships in the fog.scene (play_start with it open); the battle scene's running match is replaced.
	/// Takes about 5–30 s per match.
	/// </summary>
	/// <param name="rules">Rule set id (classic, full_fleet, salvo) or "all" for all three. Default all.</param>
	/// <param name="map">Map id (open_sea, archipelago, atoll, strait, drift_ice, three_brothers) or "all". Default open_sea.</param>
	/// <param name="difficulty">AI difficulty of both seats (Easy, Normal, Hard). Default Normal.</param>
	/// <param name="seed">Match seed. Default 1.</param>
	/// <param name="cinematics">Off (default, fastest), Short or Full: Short/Full also exercise the shot sequences.</param>
	/// <param name="timeScale">Scene time scale while the run lasts (restored to 1 after). Default 8.</param>
	/// <param name="timeoutSeconds">Real-time limit per match. Default 120.</param>
	[McpTool( "smoke_match" )]
	public static async Task<object> SmokeMatch( string rules = "all", string map = "open_sea", string difficulty = "Normal",
		int seed = 1, string cinematics = "Off", float timeScale = 8f, int timeoutSeconds = 120 )
	{
		var scene = Sandbox.Game.ActiveScene;
		if ( !Sandbox.Game.IsPlaying || scene is null )
		{
			throw new Exception( "Not in play mode. Open scenes/hunting ships in the fog.scene and call play_start first." );
		}

		var director = scene.GetAllComponents<MatchDirector>().FirstOrDefault()
			?? throw new Exception( $"No MatchDirector in the running scene '{scene.Name}'. Open scenes/hunting ships in the fog.scene, then play_start." );

		if ( !Enum.TryParse<AiDifficulty>( difficulty, true, out var diff ) )
		{
			throw new Exception( $"Unknown difficulty '{difficulty}'. Use Easy, Normal or Hard." );
		}

		if ( !Enum.TryParse<CinematicsMode>( cinematics, true, out var cine ) )
		{
			throw new Exception( $"Unknown cinematics '{cinematics}'. Use Off, Short or Full." );
		}

		var ruleIds = rules == "all" ? new[] { "classic", "full_fleet", "salvo", "fleet_orders" } : new[] { rules };
		var mapIds = map == "all" ? Schiffe.Core.Rules.MapPresets.AllIds.ToArray() : new[] { map };
		var matches = new List<MatchSetup>();
		foreach ( var r in ruleIds )
		{
			foreach ( var m in mapIds )
			{
				var s = new MatchSetup
				{
					RuleSetId = r,
					MapId = m,
					Difficulty = diff,
					AutoPlayHuman = diff,
					Seed = (ulong)Math.Max( 0, seed ),
					Cinematics = cine,
				};
				s.Resolve( director.ContentSource ); // fail fast on unknown ids, before the run starts
				matches.Add( s );
			}
		}

		var run = director.StartSmoke( matches, Math.Clamp( timeScale, 0.1f, 50f ), Math.Max( 5, timeoutSeconds ) );
		var limit = (Math.Max( 5, timeoutSeconds ) * matches.Count) + 15;
		var waited = 0f;
		while ( !run.IsDone && waited < limit )
		{
			await GameTask.DelayRealtimeSeconds( 0.25f );
			waited += 0.25f;
		}

		await GameTask.MainThread();
		if ( !run.IsDone )
		{
			run.Abort( "tool wait limit reached" );
		}

		return new
		{
			Passed = run.AbortReason is null && run.Results.Count == matches.Count && run.Results.All( x => x.Passed ),
			run.AbortReason,
			Matches = run.Results,
		};
	}
}
