using Schiffe.Core.Online;

namespace Schiffe.Game;

/// <summary>
/// The transport of an online match (architecture §6.3). It lives on the match director's object in the battle scene, which
/// both machines load, and does nothing but carry the byte frames of the <see cref="OnlineCoordinator"/>: guest → host over a
/// host RPC, host → guest over an RPC filtered to that one connection. No public state, no fleet, no protocol decision passes
/// through here. RPCs are sent reliable, and the <see cref="OnlineLink"/> on top adds sequence numbers, repeats and ordering, so
/// frames that arrive while the other machine is still loading its scene or that go missing don't matter.
/// The component also tells the session when the other player's connection appears or disappears (30 s grace, or at once
/// if the host left, see <see cref="HostWatch"/>) and feeds it the real-time clock via the coordinator.
/// </summary>
public sealed class MatchNet : Component
{
	private OnlineLink _link;
	private bool _peerSeen;
	private bool _reported;
	private int _traced;

	/// <summary>The coordinator of this lobby connection (null before <see cref="Begin"/> or offline).</summary>
	public OnlineCoordinator Coordinator { get; private set; }

	/// <summary>True on the host.</summary>
	public bool IsHost => Networking.IsHost;

	/// <summary>The other player's connection.</summary>
	private Connection Peer => Connection.All.FirstOrDefault( c => c != Connection.Local && c.IsActive );

	/// <summary>Frames received since the start (diagnostics).</summary>
	public int FramesReceived { get; private set; }

	/// <summary>Frames sent since the start (diagnostics).</summary>
	public int FramesSent { get; private set; }

	/// <summary>The latest report of the guest (net tests; host only), as JSON.</summary>
	public string GuestReport { get; private set; }

	/// <summary>
	/// True once the other machine has everything this one sent (its result depends on our final reveal), or is gone. Before that the
	/// scene, and with it the link, must stay.
	/// </summary>
	public bool Settled => _link is null || _link.Unacked == 0 || _link.Broken || Peer is null;

	/// <summary>Sets up the coordinator for this lobby connection; call once the scene is up.</summary>
	public OnlineCoordinator Begin( IMatchContentSource content )
	{
		_link = new OnlineLink( EngineClock.Instance );
		Coordinator = new OnlineCoordinator( _link, Networking.IsHost, OnlineLobby.LocalPlayer, content, EngineClock.Instance, new EngineRandomBytes(), () => OnlineDebug.Allowed,
			() => Peer is { } peer && AdminAccess.Is( (long)peer.SteamId ) );
		Coordinator.SavedShips = ruleSet => SavedFleets.For( Loadout.Ships, ruleSet );
		Coordinator.ReportReceived += bytes => GuestReport = System.Text.Encoding.UTF8.GetString( bytes );
		_peerSeen = Peer is not null;
		return Coordinator;
	}

	/// <summary>Ends the coordinator (leaving the scene or the lobby).</summary>
	public void End()
	{
		Coordinator = null;
		_link = null;
	}

	/// <summary>Advances the match (timers, turns) and sends what the link wants to send. Called by the director every frame.</summary>
	public void Pump( float dt, bool presentationIdle )
	{
		if ( Coordinator is null )
		{
			return;
		}

		WatchConnection();
		foreach ( var frame in Coordinator.Update( dt, presentationIdle ) )
		{
			Send( frame );
		}
	}

	/// <summary>Test sessions: sends the guest's own report to the host once its match is over.</summary>
	public void SendReportOnce( string json )
	{
		if ( _reported || Coordinator is null )
		{
			return;
		}

		_reported = true;
		Coordinator.SendReport( System.Text.Encoding.UTF8.GetBytes( json ) );
	}

	/// <summary>Debug: the answer of the last <see cref="Probe"/> (host only).</summary>
	public string ProbeReply { get; private set; }

	/// <summary>Debug (net tests): asks the guest's copy of this component what state it is in; the answer lands in <see cref="ProbeReply"/>.</summary>
	public void Probe()
	{
		if ( Networking.IsHost && Peer is { } peer )
		{
			using ( Rpc.FilterInclude( peer ) )
			{
				ProbeGuest();
			}
		}
	}

	[Rpc.Broadcast( NetFlags.Reliable )]
	private void ProbeGuest()
	{
		if ( Networking.IsHost )
		{
			return;
		}

		var d = Components.Get<MatchDirector>();
		ProbeBack( $"scene={Scene.Name} director={d is not null} session={d?.Session is not null} online={d?.IsOnline} active={Networking.IsActive} client={Networking.IsClient} coordinator={Coordinator is not null} link={_link is not null} cheats={OnlineDebug.Allowed} sid={Connection.Local.SteamId.AccountType} sent={FramesSent} received={FramesReceived} unacked={_link?.Unacked}" );
	}

	[Rpc.Host( NetFlags.Reliable )]
	private void ProbeBack( string state ) => ProbeReply = state;

	private void WatchConnection()
	{
		if ( _traced < 3 && Time.Now > _traced * 2 + 1 )
		{
			_traced++;
			OnlineDebug.Trace( $"net: active {Networking.IsActive} host {IsHost} peer {Peer is not null} sent {FramesSent} received {FramesReceived} unacked {_link?.Unacked}" );
		}

		var active = Networking.IsActive;
		var present = active && Peer is not null;
		if ( present != _peerSeen )
		{
			_peerSeen = present;
			Coordinator.SetTransportConnected( present );
		}

	}

	/// <summary>
	/// Guest: the host is gone for good (<see cref="HostWatch"/>), so an unfinished match ends with the host's forfeit.
	/// Returns false if there is no match to show a result for.
	/// </summary>
	public bool HostLeft()
	{
		if ( Coordinator?.Current is not { } match )
		{
			return false;
		}

		match.PeerLeft();
		return match.Aborted || match.Result is not null;
	}

	private void Send( byte[] frame )
	{
		if ( !Networking.IsActive )
		{
			return;
		}

		FramesSent++;
		if ( Networking.IsHost )
		{
			if ( Peer is { } peer )
			{
				using ( Rpc.FilterInclude( peer ) )
				{
					ToGuest( frame );
				}
			}
		}
		else
		{
			ToHost( frame );
		}
	}

	[Rpc.Broadcast( NetFlags.Reliable )]
	private void ToGuest( byte[] frame )
	{
		if ( Networking.IsHost || _link is null || Rpc.Caller is not { IsHost: true } )
		{
			return;
		}

		FramesReceived++;
		_link.Receive( frame );
	}

	[Rpc.Host( NetFlags.Reliable )]
	private void ToHost( byte[] frame )
	{
		if ( !Networking.IsHost || _link is null || Rpc.Caller is null || Rpc.Caller == Connection.Local )
		{
			return;
		}

		FramesReceived++;
		_link.Receive( frame );
	}
}
