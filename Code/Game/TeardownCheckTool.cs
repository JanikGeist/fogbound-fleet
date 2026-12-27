using System.Threading.Tasks;
using Editor.Mcp;
using Schiffe.Core.Ai;
using Schiffe.Core.Match;
using Schiffe.Presentation;

namespace Schiffe.Game;

/// <summary>
/// Project MCP tool: the in-editor regression check for presentation teardown (a match restarted while shots are still being
/// shown must not throw, M3 polish).
/// </summary>
[McpToolset( "schiffe_teardown", "Fogbound Fleet: restart a match mid-presentation" )]
public static class TeardownCheckTool
{
	/// <summary>
	/// Plays Full-cinematics AI-vs-AI matches and restarts the match <paramref name="restarts"/> times while a volley is still on
	/// screen (queue not idle), at varied moments, then lets the last one run briefly. Read the console afterwards: it must hold no
	/// exception (before the fix a NullReferenceException in <c>GridOverlay.Set</c> via <c>BattlefieldView.ApplyShot</c>).
	/// Requires play mode in scenes/hunting ships in the fog.scene.
	/// </summary>
	/// <param name="restarts">How many restarts to attempt.</param>
	[McpTool( "teardown_check" )]
	public static async Task<object> TeardownCheck( int restarts = 12 )
	{
		var scene = Sandbox.Game.ActiveScene;
		if ( !Sandbox.Game.IsPlaying || scene is null )
		{
			throw new Exception( "Not in play mode. Open scenes/hunting ships in the fog.scene and call play_start first." );
		}

		var director = scene.GetAllComponents<MatchDirector>().FirstOrDefault() ?? throw new Exception( "No MatchDirector in the running scene." );
		MatchSetup Setup( int seed ) => new()
		{
			RuleSetId = "salvo",
			MapId = "open_sea",
			Difficulty = AiDifficulty.Normal,
			AutoPlayHuman = AiDifficulty.Normal,
			Seed = (ulong)seed,
			Cinematics = CinematicsMode.Full,
		};

		var restartedWhileBusy = 0;
		scene.TimeScale = 3f;
		director.StartMatch( Setup( 1 ) );
		for ( var i = 0; i < restarts; i++ )
		{
			// Wait until a shot is on screen, then a varying extra moment (shell in flight, impact, sinking).
			var waited = 0f;
			while ( director.Presentation.IsIdle && waited < 60f )
			{
				await GameTask.DelayRealtimeSeconds( 0.05f );
				waited += 0.05f;
			}

			await GameTask.DelayRealtimeSeconds( 0.1f * (i % 7) );
			await GameTask.MainThread();
			if ( !director.Presentation.IsIdle )
			{
				restartedWhileBusy++;
			}

			director.StartMatch( Setup( 2 + i ) );
		}

		await GameTask.DelayRealtimeSeconds( 2f );
		await GameTask.MainThread();
		scene.TimeScale = 1f;
		return new { Restarts = restarts, RestartedWhileBusy = restartedWhileBusy, director.Battlefield.FireCount, Generation = director.Battlefield.Generation };
	}
}
