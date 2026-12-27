using System.Threading.Tasks;
using Editor.Mcp;
using Schiffe.Core.Ai;
using Schiffe.Core.Settings;

namespace Schiffe.Game;

/// <summary>
/// Project MCP tools for the scripted network test (<c>tools/net-test.sh</c>, docs: online play). The editor is the host: the tools
/// open a lobby through the real <see cref="OnlineLobby"/> code, start the match (the second instance, spawned with the editor's
/// <c>network_spawn_instance</c>, follows into the battle scene) and report both sides' results. Both seats are played by an AI
/// through the test directives (see <see cref="OnlineDebug"/>).
/// </summary>
[McpToolset( "schiffe", "Fogbound Fleet project tools: smoke matches and the online network test" )]
public static class NetTestTool
{
	/// <summary>
	/// Opens an online lobby from the running scene (play mode, the menu scene) with the given match and test directives.
	/// Spawn the guest with <c>network_spawn_instance</c> afterwards, wait for <c>net_test_status</c> to show two connections, then
	/// call <c>net_test_start</c>.
	/// </summary>
	/// <param name="rules">Rule set id (classic, full_fleet, salvo, fleet_orders).</param>
	/// <param name="map">Map id (open_sea, archipelago, atoll).</param>
	/// <param name="difficulty">AI difficulty that plays both seats (Easy, Normal, Hard).</param>
	/// <param name="lie">Which seat lies once about a hit: none, host or guest.</param>
	/// <param name="timeScale">Scene time scale on both machines while the match runs.</param>
	/// <param name="seed">Cosmetic seed of the match.</param>
	/// <param name="quality">Optional graphics preset (Low, Medium, High) for this machine (restored by net_test_stop).</param>
	[McpTool( "net_test_host" )]
	public static object Host( string rules = "classic", string map = "open_sea", string difficulty = "Normal", string lie = "none", float timeScale = 8f, int seed = 1, string quality = "" )
	{
		if ( !Sandbox.Game.IsPlaying )
		{
			throw new Exception( "Not in play mode. Open scenes/gathering the fleet.scene and call play_start first." );
		}

		if ( !Enum.TryParse<AiDifficulty>( difficulty, true, out var diff ) )
		{
			throw new Exception( $"Unknown difficulty '{difficulty}'." );
		}

		if ( !string.IsNullOrEmpty( quality ) )
		{
			_qualityBefore ??= SettingsStore.Current.GraphicsQuality;
			SettingsStore.Current.GraphicsQuality = Enum.Parse<GraphicsQuality>( quality, true );
			SettingsStore.Commit();
		}

		OnlineDebug.AutoPlay = diff.ToString();
		OnlineDebug.LieOnce = lie == "none" ? "" : lie;
		OnlineDebug.TimeScale = timeScale;
		OnlineLobby.Directives = OnlineDebug.FromConVars();
		OnlineDebug.ClearTrace();
		var setup = new MatchSetup { RuleSetId = rules, MapId = map, Seed = (ulong)Math.Max( 1, seed ), Cinematics = CinematicsMode.Off };
		setup.Resolve( DataContentSource.Instance );
		OnlineLobby.Host( setup, friendsOnly: false );
		OnlineLobby.Room.AutoGuest = true;
		return Status();
	}

	/// <summary>Host: presses Start in the lobby. Works once the guest is ready (the test guest readies up by itself).</summary>
	[McpTool( "net_test_start" )]
	public static object Start()
	{
		if ( !OnlineLobby.BeginCountdown() )
		{
			throw new Exception( "The guest isn't ready (or not hosting): see Room in net_test_status." );
		}

		return new { Started = true };
	}

	/// <summary>Host: goes from the results back to the lobby (the test guest does so by itself after a few seconds).</summary>
	[McpTool( "net_test_lobby" )]
	public static object Lobby()
	{
		MatchLaunch.ReturnToLobby();
		return new { Returned = true };
	}

	/// <summary>Host: changes the map in the lobby, which takes the guest's Ready back.</summary>
	/// <param name="map">Map id.</param>
	[McpTool( "net_test_map" )]
	public static object ChangeMap( string map )
	{
		var changed = OnlineLobby.Room is { } room && OnlineLobby.ChangeSetup( room.Setup with { MapId = map } );
		return new { Changed = changed, Ready = OnlineLobby.Room?.GuestReady };
	}

	/// <summary>Host: removes the guest from the lobby.</summary>
	[McpTool( "net_test_remove" )]
	public static object Remove()
	{
		OnlineLobby.RemoveGuest();
		return new { Seat = OnlineLobby.OpponentName };
	}

	private static GraphicsQuality? _qualityBefore;

	/// <summary>Leaves the lobby and returns to the menu (ends the test session).</summary>
	[McpTool( "net_test_stop" )]
	public static object Stop()
	{
		OnlineDebug.AutoPlay = "";
		OnlineDebug.LieOnce = "";
		OnlineDebug.TimeScale = 1f;
		OnlineLobby.Directives = new();
		if ( Sandbox.Game.ActiveScene is { } scene )
		{
			scene.TimeScale = 1f;
		}

		if ( _qualityBefore is { } q )
		{
			SettingsStore.Current.GraphicsQuality = q;
			SettingsStore.Commit();
			_qualityBefore = null;
		}

		OnlineLobby.Leave();
		return new { Left = true };
	}

	/// <summary>Asks the guest's instance for its state through a debug RPC and returns its answer.</summary>
	[McpTool( "net_test_probe" )]
	public static async Task<object> Probe()
	{
		var net = Sandbox.Game.ActiveScene?.GetAllComponents<MatchNet>().FirstOrDefault() ?? throw new Exception( "No MatchNet in the scene." );
		net.Probe();
		await GameTask.DelayRealtimeSeconds( 1.5f );
		await GameTask.MainThread();
		return new { Reply = net.ProbeReply };
	}

	/// <summary>The trace files both instances wrote (see <see cref="OnlineDebug.Trace"/>).</summary>
	[McpTool( "net_test_trace" )]
	public static object Trace()
	{
		string Read( string f ) => FileSystem.Data.FileExists( f ) ? FileSystem.Data.ReadAllText( f ) : "";
		return new { Host = Read( "net-trace-host.log" ), Guest = Read( "net-trace-guest.log" ) };
	}

	/// <summary>Where the test is: connections, scene, the host's session and the guest's own report.</summary>
	[McpTool( "net_test_status" )]
	public static object Status()
	{
		var scene = Sandbox.Game.ActiveScene;
		var director = scene?.GetAllComponents<MatchDirector>().FirstOrDefault();
		var online = director?.Online;
		return new
		{
			Scene = scene?.Name,
			Networking.IsActive,
			Networking.IsHost,
			Connections = Connection.All.Count( c => c.IsActive ),
			Hosting = OnlineLobby.IsHosting,
			OpponentName = OnlineLobby.OpponentName,
			Room = OnlineLobby.Room is { } room ? new { room.Setup?.MapId, room.Revision, room.PeerPresent, room.PeerInLobby, room.GuestReady, room.InMatch, room.CanStart, room.WonLast, room.SecondsLeft } : null,
			Phase = online?.Phase.ToString(),
			SessionPhase = online?.Core.Phase.ToString(),
			Round = online is null ? 0 : 1,
			Finished = online?.Result is not null,
			Result = online?.Result is { } r ? new { r.Winner, Reason = r.Reason.ToString(), r.Culprit, r.Verified, r.Detail } : null,
			WinnerView = online?.WinnerView,
			CulpritView = online?.CulpritView,
			Turns = online?.Turns,
			PeerVerdict = online?.Core.PeerVerdict is { } v ? new { v.Winner, Reason = v.Reason.ToString(), v.Culprit } : null,
			VerdictDisagrees = online?.VerdictDisagrees,
			Rejected = online?.RejectedCommands,
			HostNames = online is null ? null : new { Local = online.LocalInfo.Name, Opponent = online.OpponentInfo.Name },
			GuestReport = director?.Net?.GuestReport,
			Frames = director?.Net is { } n ? new { n.FramesSent, n.FramesReceived } : null,
			HostErrors = director?.Components.Get<SmokeLogCounter>()?.Errors,
		};
	}
}
