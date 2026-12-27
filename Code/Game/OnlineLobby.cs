using System.Threading.Tasks;
using Sandbox.Network;
using Schiffe.Core.Online;

namespace Schiffe.Game;

/// <summary>One joinable lobby in the list, with what the host advertised in the lobby data.</summary>
public sealed record LobbyEntry( ulong Id, string Name, string Host, string RuleSetId, string MapId, int Members, int MaxMembers, int Protocol, bool FriendsHost, bool Full )
{
	/// <summary>True if the host speaks the same protocol revision as this build.</summary>
	public bool Compatible => Protocol == OnlineProtocol.Version;
}

/// <summary>
/// The lobby side of online play (architecture §6.3): hosts a lobby with the engine's lobby API, lists public lobbies and the
/// friends-only lobbies of Steam friends, joins one, and refuses a lobby whose <see cref="OnlineProtocol.Version"/> differs
/// (the protocol version is part of the lobby data). What the players see and agree on in the lobby is the <see cref="Room"/>,
/// carried by <see cref="LobbySync"/>; the match itself runs through <see cref="MatchNet"/> once the host starts it. Max two players.
/// </summary>
public static class OnlineLobby
{
	/// <summary>Lobby data key: <see cref="OnlineProtocol.Version"/> of the host.</summary>
	public const string KeyProtocol = "schiffe.proto";

	/// <summary>Lobby data key: rule set id.</summary>
	public const string KeyRules = "schiffe.rules";

	/// <summary>Lobby data key: map id.</summary>
	public const string KeyMap = "schiffe.map";

	/// <summary>Lobby data key: host's display name.</summary>
	public const string KeyHost = "schiffe.host";

	/// <summary>Seconds a removed player gets to leave by itself before it is kicked (a kick closes its whole game).</summary>
	private const float RemoveGrace = 4f;

	private static readonly HashSet<ulong> _removed = new(); // players the host removed; they can't come back to this lobby
	private static string _published; // the rules and map in the lobby data
	private static Guid _guestId;
	private static Guid _removingId;
	private static RealTimeSince _sinceRemoved;
	private static RealTimeSince _sinceAsked;

	/// <summary>The lobby this machine is in, as host or guest, or null.</summary>
	public static LobbyRoom Room { get; private set; }

	/// <summary>The setup of the last lobby opened, the starting point of the next one.</summary>
	public static MatchSetup LastSetup { get; private set; }

	/// <summary>The room changed on this side: <see cref="LobbySync"/> sends it at once.</summary>
	internal static bool RoomDirty { get; set; }

	/// <summary>Since <see cref="LobbySync"/> last sent the room.</summary>
	internal static RealTimeSince SinceSent { get; set; }

	/// <summary>The host removed this player from the lobby.</summary>
	internal static bool WasRemoved { get; set; }

	/// <summary>Test instructions to put into the setup (net tests only).</summary>
	public static OnlineDirectives Directives { get; set; } = new();

	/// <summary>The last problem to show on the online screen (a localization token), or null.</summary>
	public static string ErrorToken { get; private set; }

	/// <summary>Detail for <see cref="ErrorToken"/> (e.g. the other protocol version).</summary>
	public static string ErrorDetail { get; private set; }

	/// <summary>True while this machine hosts a lobby (or is about to).</summary>
	public static bool IsHosting => Networking.IsActive && Networking.IsHost && Room is { IsHost: true };

	/// <summary>True while this machine is a guest in someone's lobby.</summary>
	public static bool IsGuest => Networking.IsActive && Networking.IsClient;

	/// <summary>True while a lobby connection exists, as host or guest.</summary>
	public static bool InLobby => IsHosting || IsGuest;

	/// <summary>True while a join is in flight.</summary>
	public static bool IsJoining => Networking.IsConnecting;

	/// <summary>The other player's connection, once there (not a player the host just removed).</summary>
	public static Connection Opponent => Connection.All.FirstOrDefault( c => c != Connection.Local && c.IsActive && c.Id != _removingId );

	/// <summary>The opponent's display name, or null while alone in the lobby.</summary>
	public static string OpponentName => Opponent?.DisplayName;

	/// <summary>The host's display name, as seen from a guest.</summary>
	public static string HostName => Connection.Host?.DisplayName;

	/// <summary>The local player's Steam display name.</summary>
	public static string LocalName => Connection.Local?.DisplayName is { Length: > 0 } n ? n : "Player";

	/// <summary>The local player as the other side will see them.</summary>
	public static PlayerInfo LocalPlayer => new( LocalName, Shipyard.Paint, Loadout.Title, Loadout.Effect, Loadout.Flag.Encode() );

	/// <summary>Creates a lobby for <paramref name="setup"/> (public, or friends only). The host's setup is synced as plain data at the start.</summary>
	public static void Host( MatchSetup setup, bool friendsOnly )
	{
		Leave();
		ClearError();
		LastSetup = setup;
		Room = LobbyRoom.ForHost( setup, friendsOnly, EngineClock.Instance );
		Networking.CreateLobby( new LobbyConfig
		{
			MaxPlayers = 2,
			Privacy = friendsOnly ? LobbyPrivacy.FriendsOnly : LobbyPrivacy.Public,
			Name = $"{LocalName}",
			DestroyWhenHostLeaves = false, // true makes the engine close the game on the guest; HostWatch ends the session instead (ADR-0045)
			Hidden = false,
		} );
	}

	/// <summary>Host: changes what the lobby will play (both players see it, and the guest has to ready up again).</summary>
	public static bool ChangeSetup( MatchSetup setup )
	{
		if ( Room?.ChangeSetup( setup ) != true )
		{
			return false;
		}

		LastSetup = setup;
		RoomDirty = true;
		return true;
	}

	/// <summary>Guest: agrees to the setup, or takes that back.</summary>
	public static bool SetReady( bool ready ) => RoomDirty = Room?.SetReady( ready ) == true;

	/// <summary>Host: starts the countdown to the match (the guest must be ready).</summary>
	public static bool BeginCountdown() => RoomDirty = Room?.TryStart() == true;

	/// <summary>Host: stops the countdown.</summary>
	public static void CancelCountdown()
	{
		Room?.CancelStart();
		RoomDirty = true;
	}

	/// <summary>Host: takes the guest out of the lobby for good. The seat opens at once; the guest lands on its own online screen.</summary>
	public static void RemoveGuest()
	{
		if ( Room is { IsHost: true } && Opponent is { } guest )
		{
			_removed.Add( guest.SteamId );
			StartRemoving( guest );
		}
	}

	private static void StartRemoving( Connection guest )
	{
		_removingId = guest.Id;
		_sinceRemoved = 0;
		_sinceAsked = 0;
		LobbySync.SendRemoved( guest );
	}

	/// <summary>Every frame, in every scene (<see cref="LobbySync"/>): keeps the room and the lobby data in line with the connection.</summary>
	internal static void Tick()
	{
		if ( WasRemoved )
		{
			WasRemoved = false;
			SetError( "online.error.removed" );
			MatchLaunch.ReturnToMenu();
			return;
		}

		if ( !Networking.IsActive )
		{
			if ( Room is { IsHost: false } )
			{
				Room = null;
			}

			return;
		}

		if ( Networking.IsClient )
		{
			Room ??= LobbyRoom.ForGuest( EngineClock.Instance );
			return;
		}

		if ( Room is not { IsHost: true } room )
		{
			return;
		}

		WatchGuest( room );
		var advertised = $"{room.Setup.RuleSetId}/{room.Setup.MapId}";
		if ( _published != advertised )
		{
			Networking.SetData( KeyProtocol, OnlineProtocol.Version.ToString() );
			Networking.SetData( KeyRules, room.Setup.RuleSetId );
			Networking.SetData( KeyMap, room.Setup.MapId );
			Networking.SetData( KeyHost, LocalName );
			_published = advertised;
		}
	}

	private static void WatchGuest( LobbyRoom room )
	{
		if ( _removingId != Guid.Empty )
		{
			var leaving = Connection.All.FirstOrDefault( c => c.Id == _removingId );
			if ( leaving is null )
			{
				_removingId = Guid.Empty;
			}
			else if ( _sinceRemoved > RemoveGrace )
			{
				_sinceRemoved = 0;
				leaving.Kick( "Removed from the lobby" );
			}
			else if ( _sinceAsked > 1f )
			{
				_sinceAsked = 0;
				LobbySync.SendRemoved( leaving );
			}
		}

		if ( Opponent is { } joined && _removed.Contains( joined.SteamId ) )
		{
			StartRemoving( joined );
		}

		var id = Opponent?.Id ?? Guid.Empty;
		if ( id != _guestId )
		{
			_guestId = id;
			if ( room.PeerPresent )
			{
				room.SetGuest( false );
			}

			if ( id != Guid.Empty )
			{
				room.SetGuest( true );
			}

			RoomDirty = true;
		}
	}

	/// <summary>Lists the joinable lobbies of this game: public ones and the friends-only ones of Steam friends.</summary>
	public static async Task<IReadOnlyList<LobbyEntry>> QueryAsync()
	{
		var list = new List<LobbyEntry>();
		var found = await Networking.QueryLobbies();
		foreach ( var l in found ?? new List<LobbyInformation>() )
		{
			if ( l.Data is null || !l.Data.ContainsKey( KeyProtocol ) )
			{
				continue; // not one of ours (or not published yet)
			}

			int.TryParse( l.Get( KeyProtocol, "0" ), out var proto );
			list.Add( new LobbyEntry( l.LobbyId, l.Name, l.Get( KeyHost, l.Name ), l.Get( KeyRules, "" ), l.Get( KeyMap, "" ), l.Members, l.MaxMembers, proto, Sandbox.Utility.Steam.IsFriend( new SteamId( l.OwnerId ) ), l.IsFull ) );
		}

		return list;
	}

	/// <summary>Joins a lobby of the list. Refused (with <see cref="ErrorToken"/>) if the host speaks another protocol version or the lobby is full.</summary>
	public static bool Join( LobbyEntry entry )
	{
		ClearError();
		if ( !entry.Compatible )
		{
			ErrorToken = "online.error.version";
			ErrorDetail = $"{entry.Protocol} / {OnlineProtocol.Version}";
			return false;
		}

		if ( entry.Full )
		{
			ErrorToken = "online.error.full";
			return false;
		}

		Leave();
		Networking.Connect( entry.Id );
		return true;
	}

	/// <summary>Leaves the lobby (a host closes it).</summary>
	public static void Leave()
	{
		Room = null;
		RoomDirty = false;
		WasRemoved = false;
		_published = null;
		_guestId = Guid.Empty;
		_removingId = Guid.Empty;
		_removed.Clear();
		if ( Networking.IsActive || Networking.IsConnecting )
		{
			Networking.Disconnect();
		}
	}

	/// <summary>The host starts the match: loads the battle scene (the guest follows) and plays the room's setup with a new seed.</summary>
	public static bool StartMatch()
	{
		if ( !IsHosting || Opponent is null )
		{
			return false;
		}

		MatchLaunch.NextOnline = Room.Setup with { Seed = (ulong)Random.Shared.Next( 1, int.MaxValue ) };
		MatchLaunch.NextDirectives = Directives;
		MatchLaunch.Load( MatchLaunch.BattleScene );
		return true;
	}

	/// <summary>Shows a problem on the online screen.</summary>
	public static void SetError( string token, string detail = null )
	{
		ErrorToken = token;
		ErrorDetail = detail;
	}

	/// <summary>Clears the shown problem.</summary>
	public static void ClearError()
	{
		ErrorToken = null;
		ErrorDetail = null;
	}
}
