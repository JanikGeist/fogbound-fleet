#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fairness;
using Schiffe.Core.Online;

namespace Schiffe.Game;

/// <summary>
/// Drives the matches of one lobby connection, engine-free: reads the payloads of the <see cref="OnlineLink"/>, builds an
/// <see cref="OnlineMatchSession"/> per round and hands it to the game layer. All of the "who starts when" logic lives here,
/// so the engine part (<c>MatchNet</c>) only moves frames.
/// <list type="bullet">
/// <item><b>Guest:</b> announces itself with <see cref="LinkPayload.Ready"/> (its scene is up, its name and fleet paint), then builds a
/// session for every <see cref="LinkPayload.Setup"/> it gets.</item>
/// <item><b>Host:</b> <see cref="StartMatch"/> waits for the guest's <c>Ready</c>, then sends the <c>Setup</c>, builds its own
/// session and begins the protocol. A rematch is a new round with a fresh match id and seed.</item>
/// </list>
/// </summary>
public sealed class OnlineCoordinator
{
	private readonly OnlineLink _link;
	private readonly IClock _clock;
	private readonly IMatchContentSource _content;
	private readonly IRandomBytes _random;
	private readonly bool _isHost;
	private readonly Func<bool>? _allowDirectives;
	private readonly Func<bool>? _peerMayUseTools;
	private PlayerInfo _local;
	private PlayerInfo? _guest;
	private MatchSetup? _pendingSetup;
	private OnlineDirectives _pendingDirectives = new();
	private int _round;
	private OnlineMatchSession? _current;

	/// <summary>Creates the coordinator of one side.</summary>
	/// <param name="link">The reliable link to the other peer.</param>
	/// <param name="isHost">True for the lobby's host.</param>
	/// <param name="local">The local player's name and fleet paint.</param>
	/// <param name="content">Resolves rule set and map ids (the same content on both sides).</param>
	/// <param name="random">Entropy for match ids, seeds, salts and nonces. Must be unpredictable in a real game.</param>
	/// <param name="allowDirectives">Guest only: whether test directives from the host's setup are followed (never in a real match).</param>
	/// <param name="peerMayUseTools">Whether the other player is the game's author, whose test tools are followed (ADR-0057). Null: never.</param>
	public OnlineCoordinator( OnlineLink link, bool isHost, PlayerInfo local, IMatchContentSource content, IClock clock, IRandomBytes random, Func<bool>? allowDirectives = null, Func<bool>? peerMayUseTools = null )
	{
		_peerMayUseTools = peerMayUseTools;
		_allowDirectives = allowDirectives;
		_link = link;
		_isHost = isHost;
		_local = local.Sanitized();
		_content = content;
		_clock = clock;
		_random = random;
		_link.PayloadReceived += OnPayload;
		if ( !isHost )
		{
			_link.Send( LinkPayload.Ready, System.Text.Encoding.UTF8.GetBytes( _local.ToJson().ToJsonString() ) );
		}
	}

	/// <summary>A new round's session exists (the host: after the guest was ready; the guest: after the host's setup). Build the scene.</summary>
	public event Action<OnlineMatchSession, OnlineSetup>? MatchCreated;

	/// <summary>Test sessions only: the guest's report arrived (host side).</summary>
	public event Action<byte[]>? ReportReceived;

	/// <summary>Test sessions only: sends the guest's report to the host.</summary>
	public void SendReport( byte[] json ) => _link.Send( LinkPayload.Report, json );

	/// <summary>The other side sent something unusable (a setup we can't resolve); the player should leave the lobby.</summary>
	public event Action<string>? Failed;

	/// <summary>
	/// The ships the local player chose last with a rule set (<see cref="MatchSetup.Ships"/>). They only fill the local placement and are never sent.
	/// </summary>
	public Func<string, string>? SavedShips { get; set; }

	/// <summary>The session of the round in progress, or null.</summary>
	public OnlineMatchSession? Current => _current;

	/// <summary>The guest's name and fleet paint once it announced itself (host only).</summary>
	public PlayerInfo? Guest => _guest;

	/// <summary>True on the host while a match is queued and waiting for the guest.</summary>
	public bool WaitingForGuest => _isHost && _pendingSetup is not null;

	/// <summary>Updates the local player's fleet paint or name (before the next round).</summary>
	public void SetLocal( PlayerInfo info ) => _local = info.Sanitized();

	/// <summary>
	/// Host: starts a round with <paramref name="setup"/> as soon as the guest is ready (at once if it already is).
	/// <paramref name="directives"/> are test instructions; pass null in a real match.
	/// </summary>
	public void StartMatch( MatchSetup setup, OnlineDirectives? directives = null )
	{
		if ( !_isHost )
		{
			throw new InvalidOperationException( "only the host starts matches" );
		}

		_pendingSetup = setup;
		_pendingDirectives = directives ?? new OnlineDirectives();
		TryStartHostRound();
	}

	/// <summary>The transport lost or regained the other peer.</summary>
	public void SetTransportConnected( bool connected ) => _current?.SetTransportConnected( connected );

	/// <summary>Advances the match's timers and returns the frames the transport has to carry now. Call every frame.</summary>
	public IReadOnlyList<byte[]> Update( float dt, bool presentationIdle )
	{
		_current?.Tick( dt, presentationIdle );
		return _link.Poll();
	}

	private void OnPayload( LinkPayload kind, byte[] data )
	{
		switch ( kind )
		{
			case LinkPayload.Protocol:
				_current?.ReceiveProtocol( data );
				break;
			case LinkPayload.Ready when _isHost:
				if ( TryReadPlayer( data ) is { } guest )
				{
					_guest = guest;
					TryStartHostRound();
				}

				break;
			case LinkPayload.Report when _isHost:
				ReportReceived?.Invoke( data );
				break;
			case LinkPayload.Setup when !_isHost:
				OnSetup( data );
				break;
		}
	}

	private static PlayerInfo? TryReadPlayer( byte[] data )
	{
		try
		{
			return data.Length <= 1024 ? PlayerInfo.FromJson( System.Text.Json.Nodes.JsonNode.Parse( System.Text.Encoding.UTF8.GetString( data ) ) ) : null;
		}
		catch ( Exception e ) when ( e is System.Text.Json.JsonException or ArgumentException or FormatException )
		{
			return null;
		}
	}

	private void TryStartHostRound()
	{
		if ( _pendingSetup is not { } setup || _guest is not { } guest )
		{
			return;
		}

		_pendingSetup = null;
		_round++;
		var id = HexId( _round );
		var resolved = setup.Resolve( _content );
		var directives = _pendingDirectives;
		var onlineSetup = new OnlineSetup( id, setup, _local, directives, _round );
		var config = new MatchConfigMessage( id, setup.MapId, resolved.Rules, setup.Seed );
		OnlineSession core;
		try
		{
			core = OnlineSession.CreateHost( config, _clock, _random, mapId => _content.FindMap( mapId ) );
		}
		catch ( ArgumentException e )
		{
			Failed?.Invoke( e.Message );
			return;
		}

		var session = Create( core, resolved, guest, directives, _round );
		_link.Send( LinkPayload.Setup, onlineSetup.Encode() );
		session.RematchBothAgreed += () => StartMatch( setup with { Seed = NextSeed() }, directives );
		session.Begin();
		MatchCreated?.Invoke( session, onlineSetup );
	}

	private void OnSetup( byte[] data )
	{
		if ( !OnlineSetup.TryDecode( data, out var setup ) )
		{
			Failed?.Invoke( "malformed setup" );
			return;
		}

		ResolvedMatchSetup resolved;
		try
		{
			resolved = setup.Match.Resolve( _content );
		}
		catch ( ArgumentException e )
		{
			Failed?.Invoke( e.Message );
			return;
		}

		_round = setup.Round;
		var core = OnlineSession.CreateGuest( _clock, _random, mapId => _content.FindMap( mapId ) );
		var directives = _allowDirectives?.Invoke() == true ? setup.Directives : new OnlineDirectives();
		var session = Create( core, resolved, setup.Host, directives, setup.Round );
		session.Begin();
		MatchCreated?.Invoke( session, setup );
	}

	private OnlineMatchSession Create( OnlineSession core, ResolvedMatchSetup resolved, PlayerInfo opponent, OnlineDirectives directives, int round )
	{
		var seed = new byte[8];
		_random.Fill( seed );
		ulong placementSeed = 0;
		foreach ( var b in seed )
		{
			placementSeed = (placementSeed << 8) | b;
		}

		core.PeerMayUseTools = _peerMayUseTools;
		resolved = resolved with { Source = resolved.Source with { Ships = SavedShips?.Invoke( resolved.Source.RuleSetId ) } };
		_current = new OnlineMatchSession( core, resolved, _local, opponent, _clock, round & 0xFF, p => _link.Send( LinkPayload.Protocol, p ), placementSeed, directives );
		return _current;
	}

	private string HexId( int round )
	{
		var bytes = new byte[8];
		_random.Fill( bytes );
		return $"online-{round}-{Convert.ToHexString( bytes )}";
	}

	private ulong NextSeed()
	{
		var bytes = new byte[8];
		_random.Fill( bytes );
		ulong seed = 0;
		foreach ( var b in bytes )
		{
			seed = (seed << 8) | b;
		}

		return seed == 0 ? 1 : seed;
	}
}
