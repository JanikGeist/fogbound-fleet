using Schiffe.Core.Online;

namespace Schiffe.Game;

/// <summary>
/// Carries the <see cref="LobbyRoom"/> of <see cref="OnlineLobby"/> between the two machines and keeps it true to the engine: who is
/// connected, whether this player looks at the lobby or at a match, and the start of the match when the countdown is over.
/// The messages are static RPCs, so they arrive whatever scene each side is in: after a match both players go back to the lobby on
/// their own, and for a while one is in the menu scene and the other still at the results (ADR-0046).
/// </summary>
public sealed class LobbySync : GameObjectSystem<LobbySync>
{
	/// <summary>Seconds between two states while nothing happens (a change is sent at once).</summary>
	private const float Heartbeat = 0.5f;

	/// <summary>How long a guest may be stuck in a battle scene without a match before it goes to the lobby by itself.</summary>
	private const float StrayGrace = 3f;

	private MatchDirector _director;
	private RealTimeSince _sinceStray;

	/// <summary>Created by the engine for every scene.</summary>
	public LobbySync( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, -90, Tick, "LobbySync" );
	}

	private void Tick()
	{
		if ( Scene.IsEditor )
		{
			return;
		}

		OnlineLobby.Tick();
		if ( OnlineLobby.Room is not { } room || !Networking.IsActive || Networking.IsHost != room.IsHost )
		{
			return;
		}

		_director = _director.IsValid() ? _director : Scene.GetAllComponents<MatchDirector>().FirstOrDefault();
		var inBattle = _director.IsValid();
		room.InLobby = !inBattle;
		if ( room.IsHost )
		{
			// Set by the countdown before the scene changes; over once the result is on screen.
			room.InMatch = inBattle ? !_director.ResultReady : room.InMatch;
			if ( room.Tick() )
			{
				Send( room );
				room.InMatch = OnlineLobby.StartMatch();
				return;
			}
		}
		else
		{
			FollowTestDirective( room );
			LeaveStrayBattle( room, inBattle );
		}

		if ( (room.Title, room.Flag) is var worn && worn != (Loadout.Title, Loadout.Flag) )
		{
			(room.Title, room.Flag) = (Loadout.Title, Loadout.Flag);
			OnlineLobby.RoomDirty = true;
		}

		if ( OnlineLobby.RoomDirty || OnlineLobby.SinceSent > Heartbeat )
		{
			Send( room );
		}
	}

	/// <summary>
	/// A guest that joins while the host is still at the results of its last match gets the host's battle scene, but no match.
	/// The lobby is where it belongs.
	/// </summary>
	private void LeaveStrayBattle( LobbyRoom room, bool inBattle )
	{
		if ( !inBattle || _director.Session is not null || room.Setup is null || room.HostInMatch )
		{
			_sinceStray = 0;
		}
		else if ( _sinceStray > StrayGrace )
		{
			_sinceStray = 0;
			MatchLaunch.ReturnToLobby();
		}
	}

	private RealTimeSince _sinceResult;

	/// <summary>Net tests: a developer's guest instance readies up and returns from the results by itself when the host asks for it.</summary>
	private void FollowTestDirective( LobbyRoom room )
	{
		if ( !room.AutoGuest || !OnlineDebug.Allowed )
		{
			return;
		}

		if ( room.InLobby && !room.GuestReady && room.SecondsLeft is null )
		{
			OnlineLobby.SetReady( true );
		}

		if ( _director is not { ResultReady: true } )
		{
			_sinceResult = 0;
		}
		else if ( _sinceResult > 4f )
		{
			_sinceResult = 0;
			MatchLaunch.ReturnToLobby();
		}
	}

	private static void Send( LobbyRoom room )
	{
		OnlineLobby.SinceSent = 0;
		OnlineLobby.RoomDirty = false;
		if ( !room.IsHost )
		{
			ToHost( room.Encode() );
		}
		else if ( OnlineLobby.Opponent is { } guest )
		{
			using ( Rpc.FilterInclude( guest ) )
			{
				ToGuest( room.Encode() );
			}
		}
	}

	/// <summary>Host: asks a removed player to leave.</summary>
	public static void SendRemoved( Connection guest )
	{
		using ( Rpc.FilterInclude( guest ) )
		{
			Removed();
		}
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.HostOnly )]
	private static void ToGuest( string state )
	{
		if ( !Networking.IsHost )
		{
			OnlineLobby.Room?.Receive( state );
		}
	}

	[Rpc.Host( NetFlags.Reliable )]
	private static void ToHost( string state )
	{
		if ( Networking.IsHost && Rpc.Caller is { } caller && caller == OnlineLobby.Opponent )
		{
			OnlineLobby.Room?.Receive( state );
		}
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.HostOnly )]
	private static void Removed()
	{
		if ( !Networking.IsHost )
		{
			OnlineLobby.WasRemoved = true; // left at the next update, not inside the RPC
		}
	}
}
