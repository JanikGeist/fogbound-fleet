using Schiffe.Core.Online;
using Schiffe.UI;

namespace Schiffe.Game;

/// <summary>
/// Keeps a guest in the game when the host goes away (ADR-0045). The engine closes the whole game on a guest whose session ends,
/// so the guest has to leave the session itself first. Two ways to learn that the host is gone:
/// the engine hands the session to us (<see cref="OnBecameHost"/>: the host left the match, the lobby or the game), or the host's
/// connection vanishes (crash; the engine waits 2 s before it closes the game). Either way a running match ends with the host's
/// forfeit and its result stays on screen; without a match the guest lands on its own menu with a message.
/// </summary>
public sealed class HostWatch : GameObjectSystem<HostWatch>, Component.INetworkListener
{
	/// <summary>How long the host may be missing before we leave. Must stay below the engine's 2 s.</summary>
	private const float LostGrace = 0.75f;

	private bool _hostSeen;
	private bool _handedOver;
	private RealTimeSince _sinceHost;
	private readonly HashSet<Guid> _ownRoots = new();

	/// <summary>Created by the engine for every scene.</summary>
	public HostWatch( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, -100, Tick, "HostWatch" );
	}

	/// <summary>The host left and the engine made us the host. We only want out: handled at the next update, outside the handover.</summary>
	void Component.INetworkListener.OnBecameHost( Connection previousHost ) => _handedOver = true;

	private void Tick()
	{
		if ( Scene.IsEditor )
		{
			return;
		}

		KeepScenesApart();
		if ( _handedOver )
		{
			LeaveSession( "handed over" );
			return;
		}

		if ( !Networking.IsActive )
		{
			_hostSeen = false;
			return;
		}

		if ( Networking.IsHost )
		{
			KeepSceneOutOfHandover();
			return;
		}

		if ( Connection.All.Any( c => c != Connection.Local && c.IsHost && c.IsActive ) )
		{
			_hostSeen = true;
			_sinceHost = 0;
		}
		else if ( _hostSeen && _sinceHost > LostGrace )
		{
			LeaveSession( "connection lost" );
		}
	}

	/// <summary>
	/// The menu and the battle are never up together. If a handover has brought the other one along all the same (a host that runs an older
	/// version doesn't hold it back), whatever came with it goes again: two seas, two suns and two interfaces on top of each other are unplayable.
	/// </summary>
	private void KeepScenesApart()
	{
		if ( Scene.GetAllComponents<MenuRoot>().Any() && Scene.GetAllComponents<MatchDirector>().Any() )
		{
			var foreign = Scene.Children.Where( c => !_ownRoots.Contains( c.Id ) ).ToList();
			if ( foreign.Count < Scene.Children.Count )
			{
				Log.Info( $"Removing {foreign.Count} objects of the host's scene" );
				foreach ( var root in foreign )
				{
					root.Destroy();
				}
			}

			return;
		}

		_ownRoots.Clear();
		foreach ( var root in Scene.Children )
		{
			_ownRoots.Add( root.Id );
		}
	}

	private void LeaveSession( string how )
	{
		_handedOver = false;
		_hostSeen = false;
		Log.Info( $"The host is gone ({how}): leaving the session" );
		Networking.Disconnect();

		OnlineDebug.Trace( $"host gone ({how}): scene {Scene.Name}, {Scene.Children.Count} roots" );
		var net = Scene.GetAllComponents<MatchNet>().FirstOrDefault();
		if ( net is not null && net.HostLeft() )
		{
			OnlineDebug.Trace( $"host gone: result {net.Coordinator.Current.Result}" );
			return; // the result screen (or the version message) is up; its button leads to the menu
		}

		OnlineLobby.SetError( "online.error.left" );
		MatchLaunch.ReturnToMenu();
	}

	/// <summary>
	/// The handover adds the host's scene objects to the guest's running scene. During a match both scenes are complete and
	/// hold their own view (the host's has the host's ships), so nothing may be copied. The same goes for a host that is back in the lobby
	/// while the guest still looks at the results: the whole menu would land on top of the guest's battle. Otherwise the flag comes off
	/// again: someone who joins needs the scene.
	/// </summary>
	private void KeepSceneOutOfHandover()
	{
		var match = OnlineLobby.Opponent is not null
			&& (Scene.GetAllComponents<MatchNet>().FirstOrDefault() is { } net ? net.Coordinator?.Current is not null : OnlineLobby.Room is { PeerInBattle: true });
		foreach ( var root in Scene.Children )
		{
			if ( root.Flags.Contains( GameObjectFlags.NotNetworked ) != match )
			{
				root.Flags = root.Flags.WithFlag( GameObjectFlags.NotNetworked, match );
			}
		}
	}
}
