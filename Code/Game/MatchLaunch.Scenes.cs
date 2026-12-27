namespace Schiffe.Game;

/// <summary>Scene switching of the menu ↔ battle flow (the engine part of <see cref="MatchLaunch"/>).</summary>
public static partial class MatchLaunch
{
	/// <summary>Path of the main menu scene.</summary>
	public const string MenuScene = "scenes/gathering the fleet.scene";

	/// <summary>Path of the battle scene.</summary>
	public const string BattleScene = "scenes/hunting ships in the fog.scene";

	/// <summary>Loads the battle scene and starts a match with <paramref name="setup"/> (taken by the <c>MatchDirector</c>).</summary>
	public static void Start( MatchSetup setup )
	{
		Next = setup;
		NextOnline = null;
		Load( BattleScene );
	}

	/// <summary>Leaves the battle (or any scene) for the main menu. Drops a pending setup.</summary>
	public static void ReturnToMenu()
	{
		Next = null;
		NextOnline = null;
		OnlineLobby.Leave();
		Load( MenuScene );
	}

	/// <summary>
	/// Goes from a finished online match back to its lobby. Only this machine changes the scene: the other player stays at the results
	/// until they go back themselves.
	/// </summary>
	public static void ReturnToLobby()
	{
		Next = null;
		NextOnline = null;
		Log.Info( "Back to the lobby" );
		Sandbox.Game.ActiveScene.Load( MenuScene );
	}

	/// <summary>Loads a scene. As the host of a lobby this changes the scene for every connected client too.</summary>
	public static void Load( string path )
	{
		Log.Info( $"Loading {path}" );
		if ( Sandbox.Networking.IsActive && Sandbox.Networking.IsHost )
		{
			var options = new SceneLoadOptions { ShowLoadingScreen = false };
			options.SetScene( path );
			Sandbox.Game.ChangeScene( options );
			return;
		}

		Sandbox.Game.ActiveScene.Load( path );
	}
}
