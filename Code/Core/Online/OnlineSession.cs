#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using Schiffe.Core.Ai;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using MatchEngine = Schiffe.Core.Match.Match;

namespace Schiffe.Core.Online;

/// <summary>
/// One peer of an online 1v1 (architecture §6, ADR-0004), as a pure state machine: no sockets, no engine, no wall clock.
/// Input: <see cref="Receive(OnlineMessage)"/> / <see cref="ReceiveBytes"/>, <see cref="Tick"/>, and the local player's
/// actions (<see cref="SubmitFleet"/>, <see cref="TryFire"/>, <see cref="Concede"/>, …). Output: <see cref="DrainOutbox"/> (messages the transport
/// must deliver, in order) and <see cref="DrainEvents"/>. The transport has to deliver reliably and in order.
/// <para>
/// The session drives a local <see cref="MatchEngine"/> (both peers run one and feed it the same public commands), keeps the
/// local fleet in a <see cref="LocalFleetKeeper"/>, verifies everything the opponent claims, and ends with a
/// <see cref="OnlineResult"/>. Anything the opponent does wrong makes the opponent lose (forfeit for the culprit).
/// </para>
/// <para>
/// Timers: the host is authoritative for the turn timer (it skips the turn, or after
/// <see cref="OnlineProtocol.MaxConsecutiveTimeouts"/> in a row forfeits the seat, and tells the guest with a
/// <see cref="TimeoutNotice"/>). Every peer additionally guards itself against a stalling opponent, so a silent host can't
/// freeze a guest either. The guest delays applying its own volley until the first answer arrives, so a volley that races
/// a timeout notice is simply dropped.
/// </para>
/// </summary>
public sealed class OnlineSession
{
	private readonly IClock _clock;
	private readonly IRandomBytes _random;
	private readonly Func<string, GridShape?> _maps;
	private readonly List<OnlineMessage> _outbox = new();
	private readonly List<OnlineEvent> _events = new();
	private readonly CoinToss _coin = new();
	private readonly int[] _consecutiveTimeouts = new int[2];
	private readonly List<AnswerRecord> _answers = new();
	private readonly List<int> _claimedAfloat = new();
	private readonly Dictionary<Coord, string> _classClaims = new();
	private readonly List<ShipPlacement> _revealedPlacements = new();
	private readonly HashSet<int> _revealedIndices = new();

	private MatchConfigMessage? _config;
	private GridShape? _grid;
	private MatchEngine? _match;
	private byte[] _matchIdBytes = Array.Empty<byte>();
	private Fleet? _fleet;
	private LocalFleetKeeper? _keeper;
	private Salt[] _salts = Array.Empty<Salt>();
	private Salt _emplacementSalt;
	private FleetCommitments? _oppCommitments;
	private Commitment? _oppEmplacements;
	private byte[]? _nonce;
	private bool _began;
	private bool _helloReceived;
	private bool _ownCommitted;
	private bool _oppCommitted;
	private bool _revealSent;
	private bool _revealing;
	private bool _finalRevealSent;
	private Coord[]? _outstandingFire;
	private GiveOrderCommand? _outstandingOrder;
	private double _placementDeadline;
	private double _turnStart;
	private double _stallSince;
	private double _lastHeard;
	private double _lastSent;
	private int _pingSequence;
	private bool _peerLost;
	private double _graceDeadline;
	private OnlineEndReason? _pendingReason;
	private int _pendingCulprit = -1;
	private string _pendingDetail = string.Empty;
	private bool _rematchRequestedByMe;
	private bool _rematchRequestedByPeer;

	private OnlineSession( OnlineRole role, IClock clock, IRandomBytes random, Func<string, GridShape?>? maps )
	{
		Role = role;
		LocalSeat = role == OnlineRole.Host ? OnlineProtocol.HostSeat : OnlineProtocol.GuestSeat;
		_clock = clock;
		_random = random;
		_maps = maps ?? MapPresets.ById;
	}

	/// <summary>Host or guest.</summary>
	public OnlineRole Role { get; }

	/// <summary>The local player's seat (host 0, guest 1).</summary>
	public int LocalSeat { get; }

	/// <summary>The opponent's seat.</summary>
	public int OpponentSeat => 1 - LocalSeat;

	/// <summary>The settled config (host: from the start; guest: after the host's message was accepted).</summary>
	public MatchConfigMessage? Config => _config;

	/// <summary>The local match (null until the config is settled).</summary>
	public MatchEngine? Match => _match;

	/// <summary>The local fleet once it was committed (own side only, never sent anywhere before reveal).</summary>
	public Fleet? LocalFleet => _fleet;

	/// <summary>The local emplacements once the fleet was committed; empty before and in a match without them.</summary>
	public IReadOnlyList<Emplacement> LocalEmplacements => _keeper?.Emplacements ?? Array.Empty<Emplacement>();

	/// <summary>The result once the session is over.</summary>
	public OnlineResult? Result { get; private set; }

	/// <summary>
	/// The opponent's whole fleet in commitment order, set once its final reveal was verified (for the end-of-match display).
	/// Null before, and after a match that ended without a verified reveal.
	/// </summary>
	public IReadOnlyList<ShipPlacement>? OpponentFleet { get; private set; }

	/// <summary>The opponent's emplacements, set together with <see cref="OpponentFleet"/>; empty before and in a match without them.</summary>
	public IReadOnlyList<Emplacement> OpponentEmplacements { get; private set; } = Array.Empty<Emplacement>();

	/// <summary>The opponent's own verdict, if it sent one.</summary>
	public Verdict? PeerVerdict { get; private set; }

	/// <summary>Placement deadline on the session clock, once placement started.</summary>
	public double? PlacementDeadline => _match is null ? null : _placementDeadline;

	/// <summary>When the current turn started on the session clock; add the rules' turn timer to get the deadline.</summary>
	public double TurnStartedAt => _turnStart;

	/// <summary>True while the peer is considered disconnected (grace period running).</summary>
	public bool PeerLost => _peerLost;

	/// <summary>Current phase.</summary>
	public OnlineSessionPhase Phase
	{
		get
		{
			if ( Result is not null )
			{
				return OnlineSessionPhase.Finished;
			}

			if ( _revealing )
			{
				return OnlineSessionPhase.Revealing;
			}

			if ( _match is null )
			{
				return OnlineSessionPhase.Handshake;
			}

			return _match.Phase switch
			{
				MatchPhase.Battle => OnlineSessionPhase.Battle,
				MatchPhase.CoinToss => OnlineSessionPhase.CoinToss,
				_ => OnlineSessionPhase.Placement,
			};
		}
	}

	/// <summary>
	/// Creates the host's session. Missing timers in <paramref name="config"/>'s rules get the online defaults
	/// (<see cref="OnlineProtocol.DefaultTurnSeconds"/>, <see cref="OnlineProtocol.DefaultPlacementSeconds"/>; decision D6).
	/// </summary>
	/// <exception cref="ArgumentException">The config is not playable (unknown map, invalid rules, rules don't fit the map).</exception>
	public static OnlineSession CreateHost( MatchConfigMessage config, IClock clock, IRandomBytes random, Func<string, GridShape?>? maps = null )
	{
		config.Rules.TurnTimerSeconds ??= OnlineProtocol.DefaultTurnSeconds;
		config.Rules.PlacementTimerSeconds ??= OnlineProtocol.DefaultPlacementSeconds;
		var session = new OnlineSession( OnlineRole.Host, clock, random, maps );
		var problem = session.CheckConfig( config );
		if ( problem is not null )
		{
			throw new ArgumentException( problem, nameof( config ) );
		}

		session._config = config;
		return session;
	}

	/// <summary>Creates the guest's session; the config arrives from the host.</summary>
	public static OnlineSession CreateGuest( IClock clock, IRandomBytes random, Func<string, GridShape?>? maps = null )
		=> new( OnlineRole.Guest, clock, random, maps );

	/// <summary>Starts the session: the host sends its hello. Call once, when the connection is up.</summary>
	public void Begin()
	{
		if ( _began )
		{
			throw new InvalidOperationException( "already begun" );
		}

		_began = true;
		var now = _clock.Seconds;
		_lastHeard = _lastSent = _stallSince = now;
		if ( Role == OnlineRole.Host )
		{
			Send( new Hello( OnlineProtocol.Version ) );
		}
	}

	/// <summary>Takes the messages to send, in order.</summary>
	public IReadOnlyList<OnlineMessage> DrainOutbox()
	{
		var list = _outbox.ToArray();
		_outbox.Clear();
		return list;
	}

	/// <summary>Takes the events for the game layer, in order.</summary>
	public IReadOnlyList<OnlineEvent> DrainEvents()
	{
		var list = _events.ToArray();
		_events.Clear();
		return list;
	}

	// ----------------------------------------------------------------------------------------------------------------
	// Local actions
	// ----------------------------------------------------------------------------------------------------------------

	/// <summary>
	/// Locks the local fleet and emplacements: commits to them, sends the commitments and the coin toss commit. False if either is invalid
	/// for the rules and map, or it's not the placement phase.
	/// </summary>
	public bool SubmitFleet( Fleet fleet, IReadOnlyList<Emplacement>? emplacements = null )
	{
		emplacements ??= Array.Empty<Emplacement>();
		if ( Phase != OnlineSessionPhase.Placement || _ownCommitted || !PlacementValidator.ValidateFleet( _grid!, _config!.Rules, fleet ).IsValid
			|| !AreLegal( emplacements, fleet ) )
		{
			return false;
		}

		CommitLocal( fleet, emplacements );
		return true;
	}

	/// <summary>
	/// Fires the local volley (one coordinate, or the whole salvo in firing order). The same checks as the match apply;
	/// a rejection changes nothing.
	/// </summary>
	public CommandResult TryFire( IReadOnlyList<Coord> targets )
	{
		if ( Phase != OnlineSessionPhase.Battle || _match!.Step != BattleStep.AwaitingShot || _outstandingFire is not null || _outstandingOrder is not null )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( _match.CurrentSeat != LocalSeat )
		{
			return CommandResult.Rejected( RejectReason.NotYourTurn );
		}

		var list = new List<Coord>( targets ).ToArray();
		if ( _match.CheckFire( new FireCommand( LocalSeat, list ) ) is { } reason )
		{
			return CommandResult.Rejected( reason );
		}

		Send( new Fire( _match.TurnNumber, list ) );
		_stallSince = _clock.Seconds;
		if ( Role == OnlineRole.Host )
		{
			ApplyOwnFire( list );
		}
		else
		{
			_outstandingFire = list;
		}

		return CommandResult.Accepted;
	}

	/// <summary>The orders the local fleet could give right now (empty outside of the local player's turn).</summary>
	public IReadOnlyList<AvailableOrder> AvailableOrders => Phase == OnlineSessionPhase.Battle && _outstandingFire is null && _outstandingOrder is null
		? _match!.AvailableOrders( LocalSeat, _keeper! )
		: Array.Empty<AvailableOrder>();

	/// <summary>Intact cells of the local ship that gives an order (0 before the fleet is locked).</summary>
	public int StrengthOf( OrderKind order ) => _keeper?.StrengthOf( order ) ?? 0;

	/// <summary>Gives a fleet order with the local fleet. The same checks as the match apply; a rejection changes nothing.</summary>
	public CommandResult TryOrder( FleetOrder order )
	{
		if ( Phase != OnlineSessionPhase.Battle || _outstandingFire is not null || _outstandingOrder is not null )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		var command = _match!.OrderCommand( LocalSeat, order, _keeper! );
		if ( _match.CheckOrder( command ) is { } reason )
		{
			return CommandResult.Rejected( reason );
		}

		Send( new OrderMessage( _match.TurnNumber, order, command.Strength, command.Quarter ) );
		_stallSince = _clock.Seconds;
		if ( Role == OnlineRole.Host )
		{
			ApplyOwnOrder( command );
		}
		else
		{
			_outstandingOrder = command;
		}

		return CommandResult.Accepted;
	}

	/// <summary>The local player gives up. The opponent is told and wins.</summary>
	public void Concede()
	{
		if ( Result is not null )
		{
			return;
		}

		Send( new Forfeit() );
		ForfeitSeat( LocalSeat, OnlineEndReason.Forfeit, false, "local forfeit" );
	}

	/// <summary>Asks for a rematch (or accepts, if the peer asked first). Only after the session is over.</summary>
	public bool RequestRematch()
	{
		if ( Result is null || Result.Reason == OnlineEndReason.VersionMismatch )
		{
			return false;
		}

		if ( _rematchRequestedByPeer )
		{
			return AcceptRematch();
		}

		if ( !_rematchRequestedByMe )
		{
			_rematchRequestedByMe = true;
			Send( new RematchRequest() );
		}

		return true;
	}

	/// <summary>Accepts the peer's rematch request.</summary>
	public bool AcceptRematch()
	{
		if ( Result is null || !_rematchRequestedByPeer )
		{
			return false;
		}

		Send( new RematchAccept() );
		Emit( new RematchAgreed() );
		return true;
	}

	/// <summary>The transport lost the peer. It forfeits if it doesn't come back within <see cref="OnlineProtocol.DisconnectGraceSeconds"/>.</summary>
	public void PeerDisconnected()
	{
		if ( Result is not null || _peerLost )
		{
			return;
		}

		_peerLost = true;
		_graceDeadline = _clock.Seconds + OnlineProtocol.DisconnectGraceSeconds;
		Emit( new PeerConnectionLost( OnlineProtocol.DisconnectGraceSeconds ) );
	}

	/// <summary>
	/// The peer left for good (a guest closed the game, or the host's lobby is gone, so there is nothing to come back to):
	/// it forfeits at once instead of after the grace period.
	/// </summary>
	public void PeerLeft() => ForfeitSeat( OpponentSeat, OnlineEndReason.Disconnect, false, "peer left the lobby" );

	/// <summary>The transport has the peer back (any received message also does this).</summary>
	public void PeerReconnected()
	{
		if ( !_peerLost )
		{
			return;
		}

		_peerLost = false;
		_lastHeard = _clock.Seconds;
		Emit( new PeerRestored() );
	}

	// ----------------------------------------------------------------------------------------------------------------
	// Input
	// ----------------------------------------------------------------------------------------------------------------

	/// <summary>Feeds raw bytes from the transport. Undecodable bytes make the sender lose (protocol violation).</summary>
	public void ReceiveBytes( ReadOnlySpan<byte> data )
	{
		if ( MessageCodec.TryDecode( data, out var message ) && message is not null )
		{
			Receive( message );
			return;
		}

		MarkHeard();
		if ( Result is null )
		{
			Violation( "undecodable message" );
		}
	}

	/// <summary>Feeds a message from the opponent. Messages are never trusted: every check failing ends the match for the sender.</summary>
	public void Receive( OnlineMessage message )
	{
		if ( !_began )
		{
			throw new InvalidOperationException( "call Begin first" );
		}

		MarkHeard();
		if ( message is Ping )
		{
			return;
		}

		if ( Result is not null )
		{
			ReceiveAfterEnd( message );
			return;
		}

		_stallSince = _clock.Seconds;
		switch ( message )
		{
			case Hello m: OnHello( m ); break;
			case MatchConfigMessage m: OnConfig( m ); break;
			case FleetCommitmentMessage m: OnFleetCommitment( m ); break;
			case CoinTossCommit m: OnCoinCommit( m ); break;
			case CoinTossReveal m: OnCoinReveal( m ); break;
			case Fire m: OnFire( m ); break;
			case Answer m: OnAnswer( m ); break;
			case OrderMessage m: OnOrder( m ); break;
			case DefenceAnswer m: OnDefenceAnswer( m ); break;
			case AreaAnswer m: OnAreaAnswer( m ); break;
			case ScanAnswer m: OnScanAnswer( m ); break;
			case FinalReveal m: OnFinalReveal( m ); break;
			case TimeoutNotice m: OnTimeoutNotice( m ); break;
			case Verdict m: OnVerdict( m ); break;
			case Forfeit: ForfeitSeat( OpponentSeat, OnlineEndReason.Forfeit, false, "opponent forfeited" ); break;
			default: Violation( $"unexpected {message.GetType().Name}" ); break;
		}
	}

	/// <summary>Advances the timers to the clock's current time. Call regularly (a few times per second is plenty).</summary>
	public void Tick()
	{
		if ( !_began || Result is not null )
		{
			return;
		}

		var now = _clock.Seconds;
		if ( now - _lastSent >= OnlineProtocol.PingIntervalSeconds )
		{
			Send( new Ping( _pingSequence++ ) );
		}

		if ( !_peerLost && now - _lastHeard >= OnlineProtocol.SilenceSeconds )
		{
			PeerDisconnected();
		}

		if ( _peerLost && now >= _graceDeadline )
		{
			ForfeitSeat( OpponentSeat, OnlineEndReason.Disconnect, false, "peer did not return within the grace period" );
			return;
		}

		switch ( Phase )
		{
			case OnlineSessionPhase.Placement:
				TickPlacement( now );
				break;
			case OnlineSessionPhase.Battle when Role == OnlineRole.Host && _match!.Step == BattleStep.AwaitingShot
				&& now - _turnStart >= _config!.Rules.TurnTimerSeconds!.Value:
				HostTimeOut();
				return;
		}

		if ( Result is null && StallLimit() is { } limit && now - _stallSince >= limit )
		{
			if ( Phase == OnlineSessionPhase.Revealing )
			{
				ForfeitSeat( OpponentSeat, OnlineEndReason.Cheating, true, "refused the final reveal" );
			}
			else
			{
				ForfeitSeat( OpponentSeat, OnlineEndReason.Timeout, false, $"no answer within {limit:0} s ({Phase})" );
			}
		}
	}

	// ----------------------------------------------------------------------------------------------------------------
	// Handshake and placement
	// ----------------------------------------------------------------------------------------------------------------

	private void OnHello( Hello m )
	{
		if ( Phase != OnlineSessionPhase.Handshake || _helloReceived )
		{
			Violation( "unexpected hello" );
			return;
		}

		_helloReceived = true;
		if ( m.ProtocolVersion != OnlineProtocol.Version )
		{
			Conclude( -1, OnlineEndReason.VersionMismatch, -1, false, $"peer speaks protocol {m.ProtocolVersion}, we speak {OnlineProtocol.Version}" );
			return;
		}

		if ( Role == OnlineRole.Guest )
		{
			Send( new Hello( OnlineProtocol.Version ) );
			return;
		}

		Send( _config! );
		StartMatch();
	}

	private void OnConfig( MatchConfigMessage m )
	{
		if ( Role != OnlineRole.Guest || !_helloReceived || _config is not null )
		{
			Violation( "unexpected match config" );
			return;
		}

		if ( CheckConfig( m ) is { } problem )
		{
			Violation( "bad match config: " + problem );
			return;
		}

		_config = m;
		StartMatch();
	}

	private string? CheckConfig( MatchConfigMessage c )
	{
		if ( _maps( c.MapId ) is not { } grid )
		{
			return $"unknown map '{c.MapId}'";
		}

		if ( !c.Rules.IsValid || c.Rules.ShipCount > OnlineProtocol.MaxShips )
		{
			return "invalid rules";
		}

		if ( c.Rules.TurnTimerSeconds is null || c.Rules.PlacementTimerSeconds is null )
		{
			return "online rules need both timers";
		}

		if ( !Compatibility.IsPlayable( grid, c.Rules ) )
		{
			return "rules don't fit the map";
		}

		_grid = grid;
		return null;
	}

	private void StartMatch()
	{
		var config = _config!;
		_matchIdBytes = Encoding.UTF8.GetBytes( config.MatchId );
		_match = new MatchEngine( new MatchSettings( config.Rules, _grid!, config.CosmeticSeed, config.MatchId ) );
		_match.Start();
		_placementDeadline = _clock.Seconds + config.Rules.PlacementTimerSeconds!.Value;
		Emit( new ConfigAccepted( config ) );
		Emit( new PlacementStarted( _placementDeadline ) );
		Pump();
	}

	private void TickPlacement( double now )
	{
		if ( !_ownCommitted && now >= _placementDeadline )
		{
			var buffer = new byte[8];
			_random.Fill( buffer );
			ulong seed = 0;
			foreach ( var b in buffer )
			{
				seed = (seed << 8) | b;
			}

			var rng = new DeterministicRng( seed );
			if ( !RandomPlacer.TryPlace( _grid!, _config!.Rules, rng, out var fleet ) )
			{
				throw new InvalidOperationException( "no random fleet fits an accepted config" );
			}

			Emit( new FleetAutoPlaced( fleet ) );
			CommitLocal( fleet, AiEmplacements.Place( _grid!, _config.Rules, c => fleet.ShipIndexAt( c ) >= 0, rng ) );
		}
		else if ( _ownCommitted && !_oppCommitted && now >= _placementDeadline + OnlineProtocol.PlacementGraceSeconds )
		{
			ForfeitSeat( OpponentSeat, OnlineEndReason.Timeout, false, "opponent did not place in time" );
		}
	}

	private bool AreLegal( IReadOnlyList<Emplacement> emplacements, Fleet fleet )
	{
		if ( !_match!.HasEmplacements )
		{
			return emplacements.Count == 0;
		}

		foreach ( var e in emplacements )
		{
			if ( fleet.ShipIndexAt( e.Cell ) >= 0 )
			{
				return false; // a mine under a ship
			}
		}

		return Emplacements.IsValid( _grid!, emplacements );
	}

	private void CommitLocal( Fleet fleet, IReadOnlyList<Emplacement> emplacements )
	{
		// By cell: answers name emplacements in this order, and the order they were built in would tell the dummy from a real one.
		var built = new List<Emplacement>( emplacements );
		built.Sort( ( a, b ) => _grid!.IndexOf( a.Cell ).CompareTo( _grid.IndexOf( b.Cell ) ) );

		_fleet = fleet;
		_keeper = new LocalFleetKeeper( _grid!, _config!.Rules, fleet, built );
		var commitments = FleetCommitment.Create( _matchIdBytes, LocalSeat, fleet, _random, out _salts );
		Commitment? hidden = null;
		if ( _match!.HasEmplacements )
		{
			_emplacementSalt = Salt.Generate( _random );
			hidden = EmplacementCommitment.Compute( _matchIdBytes, LocalSeat, built, _emplacementSalt );
		}

		Send( new FleetCommitmentMessage( commitments.All, hidden ) );

		_nonce = CoinToss.CreateNonce( _random );
		var coinCommit = CoinToss.CreateCommitment( _nonce );
		_coin.SubmitCommit( LocalSeat, coinCommit );
		Send( new CoinTossCommit( coinCommit ) );

		_ownCommitted = true;
		Run( _match!.CommitFleet( LocalSeat, fleet.Count ) );
		TryCoinReveal();
	}

	private void OnFleetCommitment( FleetCommitmentMessage m )
	{
		if ( Phase != OnlineSessionPhase.Placement || _oppCommitted )
		{
			Violation( "unexpected fleet commitment" );
			return;
		}

		if ( m.Commitments.Count != _config!.Rules.ShipCount )
		{
			Violation( "wrong number of ship commitments" );
			return;
		}

		if ( m.Emplacements.HasValue != _match!.HasEmplacements )
		{
			Violation( "commitment to emplacements missing or unexpected" );
			return;
		}

		_oppCommitments = FleetCommitments.FromPublished( m.Commitments );
		_oppEmplacements = m.Emplacements;
		_oppCommitted = true;
		Run( _match!.CommitFleet( OpponentSeat, m.Commitments.Count ) );
		TryCoinReveal();
	}

	private void OnCoinCommit( CoinTossCommit m )
	{
		if ( !_oppCommitted || Phase is not (OnlineSessionPhase.Placement or OnlineSessionPhase.CoinToss) )
		{
			Violation( "coin toss commit out of order" );
			return;
		}

		var status = _coin.SubmitCommit( OpponentSeat, m.Commitment );
		if ( status != CoinTossStatus.Ok )
		{
			Violation( $"coin toss commit: {status}" );
			return;
		}

		TryCoinReveal();
	}

	private void TryCoinReveal()
	{
		if ( _revealSent || !_ownCommitted || !_oppCommitted || !_coin.BothCommitted )
		{
			return;
		}

		_revealSent = true;
		Send( new CoinTossReveal( _nonce! ) );
		_coin.SubmitReveal( LocalSeat, _nonce! );
		TryFinishToss();
	}

	private void OnCoinReveal( CoinTossReveal m )
	{
		if ( Phase is not (OnlineSessionPhase.Placement or OnlineSessionPhase.CoinToss) )
		{
			Violation( "coin toss reveal out of order" );
			return;
		}

		var status = _coin.SubmitReveal( OpponentSeat, m.Nonce );
		if ( status == CoinTossStatus.RevealMismatch )
		{
			Cheating( "coin toss nonce does not match its commitment" );
		}
		else if ( status != CoinTossStatus.Ok )
		{
			Violation( $"coin toss reveal: {status}" );
		}
		else
		{
			TryFinishToss();
		}
	}

	private void TryFinishToss()
	{
		if ( _coin.IsComplete && _match!.Phase == MatchPhase.CoinToss )
		{
			Run( _match.SetStartingSeat( _coin.StartingSeat ) );
		}
	}

	// ----------------------------------------------------------------------------------------------------------------
	// Battle
	// ----------------------------------------------------------------------------------------------------------------

	private void ApplyOwnFire( Coord[] targets )
	{
		Run( _match!.FireSalvo( LocalSeat, targets ) );
		_consecutiveTimeouts[LocalSeat] = 0;
	}

	private void OnFire( Fire m )
	{
		if ( Phase != OnlineSessionPhase.Battle )
		{
			Violation( "fire outside of the battle" );
			return;
		}

		if ( m.TurnNumber < _match!.TurnNumber )
		{
			// Sent before our timeout notice reached the sender: stale, not cheating.
			return;
		}

		if ( m.TurnNumber > _match.TurnNumber || _match.Step != BattleStep.AwaitingShot || _match.CurrentSeat != OpponentSeat )
		{
			Violation( "fired out of turn" );
			return;
		}

		var result = _match.FireSalvo( OpponentSeat, m.Targets );
		if ( !result.IsAccepted )
		{
			Violation( $"illegal volley: {result.Reason}" );
			return;
		}

		_consecutiveTimeouts[OpponentSeat] = 0;
		Pump();
		AnswerWhatIsDue();
	}

	private void ApplyOwnOrder( GiveOrderCommand command )
	{
		Run( _match!.Execute( command ) );
		_consecutiveTimeouts[LocalSeat] = 0;
	}

	// The guest only applies its own volley or order once the first answer shows that the host accepted it.
	private void ApplyOutstanding()
	{
		if ( _outstandingFire is { } volley )
		{
			_outstandingFire = null;
			ApplyOwnFire( volley );
		}
		else if ( _outstandingOrder is { } order )
		{
			_outstandingOrder = null;
			ApplyOwnOrder( order );
		}
	}

	private void OnOrder( OrderMessage m )
	{
		if ( Phase != OnlineSessionPhase.Battle )
		{
			Violation( "order outside of the battle" );
			return;
		}

		if ( m.TurnNumber < _match!.TurnNumber )
		{
			return; // stale, see OnFire
		}

		if ( m.TurnNumber > _match.TurnNumber || _match.Step != BattleStep.AwaitingShot || _match.CurrentSeat != OpponentSeat )
		{
			Violation( "order out of turn" );
			return;
		}

		var command = new GiveOrderCommand( OpponentSeat, m.Order, m.Strength, m.Quarter );
		var result = _match.Execute( command );
		if ( !result.IsAccepted )
		{
			Violation( $"illegal order: {result.Reason}" );
			return;
		}

		_consecutiveTimeouts[OpponentSeat] = 0;
		Pump();
		AnswerWhatIsDue();
	}

	// Everything the opponent's shots or order need from the local side, until it is the opponent's move (or a listening post waits for its area).
	private void AnswerWhatIsDue()
	{
		while ( _match!.Resolver == LocalSeat )
		{
			switch ( _match.Step )
			{
				case BattleStep.AwaitingDefence:
					var defence = _match.DefenceOf( _keeper! );
					Send( new DefenceAnswer( defence.Acting ) );
					Run( _match.Execute( defence ) );
					break;
				case BattleStep.AwaitingScan:
					var scan = _match.ScanOf( _keeper! );
					Send( new ScanAnswer( scan.Count, scan.Sites ) );
					Run( _match.Execute( scan ) );
					break;
				default:
					AnswerShot( _match.NextPendingShot!.Value );
					break;
			}
		}
	}

	private void OnDefenceAnswer( DefenceAnswer m )
	{
		if ( Phase != OnlineSessionPhase.Battle || _match!.CurrentSeat != LocalSeat )
		{
			Violation( "unsolicited defence" );
			return;
		}

		ApplyOutstanding();
		if ( _match.Step != BattleStep.AwaitingDefence )
		{
			Violation( "defence without an order" );
			return;
		}

		var defended = _match.Execute( new DefendCommand( OpponentSeat, new List<Emplacement>( m.Acting ).ToArray() ) );
		if ( !defended.IsAccepted )
		{
			Cheating( $"defence contradicts the public state: {defended.Reason}" );
			return;
		}

		Pump();
		if ( _match.Step == BattleStep.AwaitingArea )
		{
			var area = _match.AreaOf( _keeper! );
			Send( new AreaAnswer( area.Area ) );
			Run( _match.Execute( area ) );
		}
	}

	private void OnAreaAnswer( AreaAnswer m )
	{
		if ( Phase != OnlineSessionPhase.Battle || _match!.CurrentSeat != OpponentSeat || _match.Step != BattleStep.AwaitingArea )
		{
			Violation( "unsolicited area" );
			return;
		}

		var given = _match.Execute( new GiveAwayCommand( OpponentSeat, m.Area ) );
		if ( !given.IsAccepted )
		{
			Cheating( $"area contradicts the public state: {given.Reason}" );
			return;
		}

		Pump();
		AnswerWhatIsDue();
	}

	private void OnScanAnswer( ScanAnswer m )
	{
		if ( Phase != OnlineSessionPhase.Battle || _match!.CurrentSeat != LocalSeat )
		{
			Violation( "unsolicited scan answer" );
			return;
		}

		if ( _outstandingOrder is not null )
		{
			ApplyOutstanding();
		}

		if ( _match.Step != BattleStep.AwaitingScan )
		{
			Violation( "scan answer without a scan" );
			return;
		}

		var resolved = _match.ResolveScan( OpponentSeat, m.Count, new List<Coord>( m.Sites ?? Array.Empty<Coord>() ).ToArray() );
		if ( !resolved.IsAccepted )
		{
			Cheating( $"scan answer contradicts the public state: {resolved.Reason}" );
			return;
		}

		Pump();
	}

	private void AnswerShot( Coord target )
	{
		var index = _fleet!.ShipIndexAt( target );
		var result = _keeper!.Answer( target );
		var afloat = _keeper.ShipsAfloat;
		Answer answer;
		if ( result.Outcome == ShotOutcome.Sunk && result.SunkPlacement is not null )
		{
			answer = new Answer( target, ShotOutcome.Sunk, afloat, null, new SunkReveal( index, _fleet[index].ToCanonicalBytes(), _salts[index] ) );
		}
		else if ( result.Outcome == ShotOutcome.Sunk && result.SunkClass is { } cls )
		{
			answer = new Answer( target, ShotOutcome.Sunk, afloat, cls.Value );
		}
		else
		{
			answer = new Answer( target, result.Outcome, afloat, Emplacement: result.Emplacement );
		}

		Send( answer );
		var resolved = _match!.Resolve( LocalSeat, target, result, afloat );
		if ( !resolved.IsAccepted )
		{
			throw new InvalidOperationException( $"local match rejected our own answer: {resolved.Reason}" );
		}

		Pump();
	}

	private void OnAnswer( Answer m )
	{
		if ( Phase != OnlineSessionPhase.Battle || _match!.CurrentSeat != LocalSeat )
		{
			Violation( "unsolicited answer" );
			return;
		}

		ApplyOutstanding();
		if ( _match.Step != BattleStep.AwaitingResolution || _match.NextPendingShot != m.Target )
		{
			Violation( "answer does not match the pending shot" );
			return;
		}

		var rules = _config!.Rules;
		ShotResult result;
		SunkReveal? reveal = m.Reveal;
		if ( m.Emplacement.HasValue != (m.Outcome == ShotOutcome.Destroyed) )
		{
			Violation( "a destroyed emplacement, and only that, tells its kind" );
			return;
		}

		switch ( m.Outcome )
		{
			case ShotOutcome.Miss:
			case ShotOutcome.Hit:
			case ShotOutcome.Mine:
			case ShotOutcome.Destroyed:
				if ( m.SunkClass is not null || reveal is not null )
				{
					Violation( "only a sunk answer carries a ship" );
					return;
				}

				result = new ShotResult( m.Outcome, emplacement: m.Emplacement );
				break;
			case ShotOutcome.Sunk when rules.RevealOnSunk == RevealOnSunk.Nothing:
				Violation( "sunk answer although sinking is not announced in these rules" );
				return;
			case ShotOutcome.Sunk when rules.RevealOnSunk == RevealOnSunk.ClassOnly:
				if ( m.SunkClass is null || reveal is not null )
				{
					Violation( "sunk answer needs exactly the class" );
					return;
				}

				result = ShotResult.Sunk( new ShipClassId( m.SunkClass ) );
				_classClaims[m.Target] = m.SunkClass;
				break;
			default:
				if ( reveal is null || m.SunkClass is not null )
				{
					Violation( "sunk answer needs exactly the reveal" );
					return;
				}

				if ( VerifySunk( m, reveal ) is not { } placement )
				{
					return;
				}

				result = ShotResult.Sunk( placement.ClassId, placement );
				break;
		}

		var resolved = _match.Resolve( OpponentSeat, m.Target, result, m.ShipsAfloat );
		if ( !resolved.IsAccepted )
		{
			Cheating( $"answer contradicts the public state: {resolved.Reason}" );
			return;
		}

		_answers.Add( new AnswerRecord( m.Target.X, m.Target.Y, ToKind( m.Outcome ), reveal?.ShipIndex ?? -1 ) );
		_claimedAfloat.Add( m.ShipsAfloat );
		Pump();
	}

	private ShipPlacement? VerifySunk( Answer m, SunkReveal reveal )
	{
		if ( !_revealedIndices.Add( reveal.ShipIndex ) )
		{
			Cheating( "ship revealed twice" );
			return null;
		}

		// The verifier expects the final hit to be on the board already.
		var board = _match!.TargetBoardOf( LocalSeat );
		board.Apply( m.Target, ShotResult.Hit );
		var status = FleetCommitment.VerifySunkReveal( _matchIdBytes, OpponentSeat, _oppCommitments!, reveal.ShipIndex,
			reveal.PlacementBytes, reveal.Salt, board, out var placement, _revealedPlacements );
		if ( status != SunkRevealStatus.Ok || placement is null )
		{
			Cheating( $"sunk reveal rejected: {status}" );
			return null;
		}

		_revealedPlacements.Add( placement );
		return placement;
	}

	private static ShotOutcomeKind ToKind( ShotOutcome o ) => o switch
	{
		ShotOutcome.Hit => ShotOutcomeKind.Hit,
		ShotOutcome.Sunk => ShotOutcomeKind.Sunk,
		_ => ShotOutcomeKind.Miss, // no ship there; whether an emplacement was is for FindLie
	};

	// ----------------------------------------------------------------------------------------------------------------
	// Timers
	// ----------------------------------------------------------------------------------------------------------------

	private double? StallLimit()
	{
		switch ( Phase )
		{
			case OnlineSessionPhase.Handshake:
				return OnlineProtocol.ResponseSeconds * 2;
			case OnlineSessionPhase.CoinToss:
				return OnlineProtocol.ResponseSeconds;
			case OnlineSessionPhase.Revealing:
				return OnlineProtocol.RevealSeconds;
			case OnlineSessionPhase.Battle:
				var owed = _match!.Resolver == OpponentSeat || _outstandingFire is not null || _outstandingOrder is not null;
				if ( owed || (_match.Step == BattleStep.AwaitingArea && _match.CurrentSeat == OpponentSeat) )
				{
					return OnlineProtocol.ResponseSeconds;
				}

				// The host decides timeouts; a guest that hears nothing for long after the limit assumes the host stalls.
				return Role == OnlineRole.Guest && _match.Step == BattleStep.AwaitingShot
					? _config!.Rules.TurnTimerSeconds!.Value + OnlineProtocol.TurnGraceSeconds
					: null;
			default:
				return null;
		}
	}

	private void HostTimeOut()
	{
		var seat = _match!.CurrentSeat;
		var count = ++_consecutiveTimeouts[seat];
		Send( new TimeoutNotice( seat, _match.TurnNumber, count ) );
		if ( count >= OnlineProtocol.MaxConsecutiveTimeouts )
		{
			ForfeitSeat( seat, OnlineEndReason.Timeout, false, $"{count} turn timeouts in a row" );
		}
		else
		{
			Run( _match.TimeOut( seat ) );
		}
	}

	private void OnTimeoutNotice( TimeoutNotice m )
	{
		// Only the host decides; so only a guest listens.
		if ( Role != OnlineRole.Guest || Phase != OnlineSessionPhase.Battle )
		{
			Violation( "unexpected timeout notice" );
			return;
		}

		var elapsed = _clock.Seconds - _turnStart;
		var limit = _config!.Rules.TurnTimerSeconds!.Value;
		if ( _match!.Step != BattleStep.AwaitingShot || m.Seat != _match.CurrentSeat || m.TurnNumber != _match.TurnNumber
			|| m.Consecutive != _consecutiveTimeouts[m.Seat] + 1 || elapsed < limit - OnlineProtocol.TimeoutToleranceSeconds )
		{
			Violation( "timeout notice does not fit the turn" );
			return;
		}

		_consecutiveTimeouts[m.Seat] = m.Consecutive;
		if ( m.Seat == LocalSeat )
		{
			_outstandingFire = null;
			_outstandingOrder = null;
		}

		if ( m.Consecutive >= OnlineProtocol.MaxConsecutiveTimeouts )
		{
			ForfeitSeat( m.Seat, OnlineEndReason.Timeout, false, $"{m.Consecutive} turn timeouts in a row" );
		}
		else
		{
			Run( _match.TimeOut( m.Seat ) );
		}
	}

	// ----------------------------------------------------------------------------------------------------------------
	// End of match
	// ----------------------------------------------------------------------------------------------------------------

	private void OnMatchFinished( MatchFinished f )
	{
		if ( Result is not null )
		{
			return;
		}

		if ( f.Reason == FinishReason.Forfeit )
		{
			Conclude( f.Winner, _pendingReason ?? OnlineEndReason.Forfeit, _pendingCulprit, false, _pendingDetail );
			return;
		}

		_revealing = true;
		if ( !_finalRevealSent )
		{
			_finalRevealSent = true;
			Send( new FinalReveal( FleetCommitment.Reveal( _fleet!, _salts ), _match!.HasEmplacements ? new EmplacementReveal( LocalEmplacements, _emplacementSalt ) : null ) );
		}
	}

	private void OnFinalReveal( FinalReveal m )
	{
		if ( Phase == OnlineSessionPhase.Revealing )
		{
			VerifyFinal( m );
		}
		else
		{
			// Delivery is ordered, so the opponent's last answer always arrives (and ends our match) before its reveal.
			Violation( "final reveal before the match ended" );
		}
	}

	private void VerifyFinal( FinalReveal m )
	{
		var rules = _config!.Rules;
		var answers = NormalizeAnswers( m.Ships, out var inconsistency );
		var check = FleetCommitment.VerifyFleet( _matchIdBytes, OpponentSeat, _oppCommitments!, m.Ships, answers, _grid!, rules );
		if ( !check.IsOk )
		{
			Conclude( LocalSeat, OnlineEndReason.Cheating, OpponentSeat, false, $"final verification failed: {check.Kind}" );
		}
		else if ( inconsistency is not null )
		{
			Conclude( LocalSeat, OnlineEndReason.Cheating, OpponentSeat, false, inconsistency );
		}
		else
		{
			// VerifyFleet made sure that every index is there once and decodes.
			var ships = new ShipPlacement[m.Ships.Count];
			foreach ( var ship in m.Ships )
			{
				ShipPlacement.TryFromCanonicalBytes( ship.CanonicalBytes, out ships[ship.Index] );
			}

			var fleet = new Fleet( ships );
			var built = m.Emplacements?.Emplacements ?? Array.Empty<Emplacement>();
			if ( (EmplacementProblem( m.Emplacements, fleet ) ?? FindLie( fleet, built )) is { } lie )
			{
				Conclude( LocalSeat, OnlineEndReason.Cheating, OpponentSeat, false, lie );
				return;
			}

			OpponentFleet = ships;
			OpponentEmplacements = built;
			Conclude( _match!.Winner, OnlineEndReason.FleetDestroyed, -1, true, "verified" );
		}
	}

	private string? EmplacementProblem( EmplacementReveal? reveal, Fleet fleet )
	{
		if ( !_match!.HasEmplacements )
		{
			return reveal is null ? null : "revealed emplacements in a match without them";
		}

		if ( reveal is null || !EmplacementCommitment.Verify( _matchIdBytes, OpponentSeat, _oppEmplacements!.Value, reveal.Emplacements, reveal.Salt ) )
		{
			return "emplacements do not match their commitment";
		}

		return AreLegal( reveal.Emplacements, fleet ) ? null : "illegal emplacements";
	}

	/// <summary>
	/// Plays the match again with the opponent's verified fleet and emplacements and compares everything it said with what it had to say at that
	/// moment: strength and area of its orders, emplacements acting, areas given away, scans, and mines or emplacements hit. Null if all of it is true.
	/// </summary>
	private string? FindLie( Fleet fleet, IReadOnlyList<Emplacement> emplacements )
	{
		var keeper = new LocalFleetKeeper( _grid!, _config!.Rules, fleet, emplacements );
		var replay = new MatchEngine( _match!.Settings );
		foreach ( var command in _match.Commands )
		{
			switch ( command )
			{
				case GiveOrderCommand c when c.Seat == OpponentSeat:
					var order = replay.OrderCommand( c.Seat, c.Order, keeper );
					if ( c.Strength != order.Strength )
					{
						return $"claimed {c.Order.Kind} strength {c.Strength}, actually {order.Strength}";
					}

					if ( c.Quarter != order.Quarter )
					{
						return $"named the wrong quarter for {c.Order.Kind}";
					}

					break;
				case DefendCommand c when c.Seat == OpponentSeat && !Same( c.Acting, replay.DefenceOf( keeper ).Acting ):
					return "answered an order with the wrong emplacements";
				case GiveAwayCommand c when c.Seat == OpponentSeat && c.Area != replay.AreaOf( keeper ).Area:
					return "gave a listening post the wrong area";
				case ResolveScanCommand c when c.Seat == OpponentSeat:
					var scan = replay.ScanOf( keeper );
					if ( c.Count != scan.Count || !Same( c.Sites, scan.Sites ) )
					{
						return $"answered a scan with {c.Count} ship cells and {c.Sites?.Length ?? 0} emplacements, actually {scan.Count} and {scan.Sites?.Length ?? 0}";
					}

					break;
				case ResolveCommand c when c.Seat == OpponentSeat:
					var truth = keeper.Answer( c.Target );
					if ( c.Result.Outcome != truth.Outcome || c.Result.Emplacement != truth.Emplacement )
					{
						return $"answered {c.Target} with {c.Result.Outcome} {c.Result.Emplacement}, actually {truth.Outcome} {truth.Emplacement}";
					}

					break;
			}

			if ( !replay.Execute( command ).IsAccepted )
			{
				throw new InvalidOperationException( "the replay refused a command the match took" );
			}
		}

		return null;
	}

	private static bool Same<T>( T[]? a, T[]? b ) where T : IEquatable<T>
	{
		var n = a?.Length ?? 0;
		if ( n != (b?.Length ?? 0) )
		{
			return false;
		}

		for ( var i = 0; i < n; i++ )
		{
			if ( !a![i].Equals( b![i] ) )
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// With <c>ClassAndPosition</c> the answer log is complete as received. With the other reveal modes the defender never
	/// said which ship a sunk shot belonged to (or that it sank at all), so the log is completed from the revealed fleet:
	/// a hit that completes a ship becomes a sunk (hidden mode), a claimed sunk gets its ship, class claims and
	/// ships-afloat claims are compared with the truth. Anything that doesn't fit is left for <see cref="AnswerLog"/> or
	/// reported in <paramref name="inconsistency"/>.
	/// </summary>
	private List<AnswerRecord> NormalizeAnswers( IReadOnlyList<RevealedShip> ships, out string? inconsistency )
	{
		inconsistency = null;
		var mode = _config!.Rules.RevealOnSunk;
		if ( mode == RevealOnSunk.ClassAndPosition )
		{
			return _answers;
		}

		var owner = new Dictionary<Coord, int>();
		var remaining = new Dictionary<int, int>();
		var classOf = new Dictionary<int, ShipClassId>();
		var maxLength = Math.Max( _grid!.Width, _grid.Height );
		foreach ( var s in ships )
		{
			if ( !ShipPlacement.TryFromCanonicalBytes( s.CanonicalBytes, out var p ) || p.Length > maxLength || remaining.ContainsKey( s.Index ) )
			{
				continue;
			}

			remaining[s.Index] = p.Length;
			classOf[s.Index] = p.ClassId;
			foreach ( var c in p.Cells )
			{
				owner.TryAdd( c, s.Index );
			}
		}

		var total = _config.Rules.ShipCount;
		var sunk = 0;
		var result = new List<AnswerRecord>( _answers.Count );
		for ( var i = 0; i < _answers.Count; i++ )
		{
			var a = _answers[i];
			var coord = new Coord( a.X, a.Y );
			if ( owner.TryGetValue( coord, out var ship ) )
			{
				var sinks = --remaining[ship] == 0;
				sunk += sinks ? 1 : 0;
				if ( a.Outcome == ShotOutcomeKind.Hit && sinks && mode == RevealOnSunk.Nothing )
				{
					a = a with { Outcome = ShotOutcomeKind.Sunk, ShipIndex = ship };
				}
				else if ( a.Outcome == ShotOutcomeKind.Sunk && sinks && mode == RevealOnSunk.ClassOnly )
				{
					a = a with { ShipIndex = ship };
					if ( _classClaims.TryGetValue( coord, out var claimed ) && claimed != classOf[ship].Value )
					{
						inconsistency ??= $"claimed class {claimed} for a {classOf[ship]}";
					}
				}
			}

			if ( mode == RevealOnSunk.Nothing && _claimedAfloat[i] != total - sunk )
			{
				inconsistency ??= $"claimed {_claimedAfloat[i]} ships afloat, actually {total - sunk}";
			}

			result.Add( a );
		}

		return result;
	}

	private void OnVerdict( Verdict m )
	{
		PeerVerdict = m;
		if ( m.Reason == OnlineEndReason.VersionMismatch && Phase == OnlineSessionPhase.Handshake )
		{
			Conclude( -1, OnlineEndReason.VersionMismatch, -1, false, "peer reported a protocol version mismatch" );
			return;
		}

		Emit( new PeerVerdictReceived( m, false ) );
	}

	private void ReceiveAfterEnd( OnlineMessage message )
	{
		switch ( message )
		{
			case Verdict m:
				PeerVerdict = m;
				Emit( new PeerVerdictReceived( m, m.Winner == Result!.Winner && m.Reason == Result.Reason ) );
				break;
			case RematchRequest:
				_rematchRequestedByPeer = true;
				Emit( new RematchRequested() );
				if ( _rematchRequestedByMe )
				{
					Emit( new RematchAgreed() );
				}

				break;
			case RematchAccept when _rematchRequestedByMe:
				Emit( new RematchAgreed() );
				break;
		}
	}

	private void ForfeitSeat( int seat, OnlineEndReason reason, bool culprit, string detail )
	{
		if ( Result is not null )
		{
			return;
		}

		_pendingReason = reason;
		_pendingCulprit = culprit ? seat : -1;
		_pendingDetail = detail;
		if ( _match is not null && _match.Phase is MatchPhase.Placement or MatchPhase.CoinToss or MatchPhase.Battle )
		{
			_match.Forfeit( seat );
			Pump();
		}

		// No match yet, or the match already ended on the board (final reveal pending): conclude directly.
		if ( Result is null )
		{
			Conclude( 1 - seat, reason, _pendingCulprit, false, detail );
		}
	}

	private void Violation( string detail ) => ForfeitSeat( OpponentSeat, OnlineEndReason.ProtocolViolation, true, detail );

	private void Cheating( string detail ) => ForfeitSeat( OpponentSeat, OnlineEndReason.Cheating, true, detail );

	private void Conclude( int winner, OnlineEndReason reason, int culprit, bool verified, string detail )
	{
		if ( Result is not null )
		{
			return;
		}

		Result = new OnlineResult( winner, reason, culprit, verified, detail );
		Send( new Verdict( winner, reason, culprit ) );
		Emit( new SessionFinished( Result ) );
	}

	// ----------------------------------------------------------------------------------------------------------------
	// Plumbing
	// ----------------------------------------------------------------------------------------------------------------

	private void MarkHeard()
	{
		_lastHeard = _clock.Seconds;
		if ( _peerLost )
		{
			PeerReconnected();
		}
	}

	private void Run( CommandResult result )
	{
		if ( !result.IsAccepted )
		{
			throw new InvalidOperationException( $"local match rejected a command: {result.Reason}" );
		}

		Pump();
	}

	private void Pump()
	{
		foreach ( var e in _match!.DrainEvents() )
		{
			Emit( new MatchEventRaised( e ) );
			_stallSince = _clock.Seconds; // any step of the match is progress
			switch ( e )
			{
				case TurnStarted:
					_turnStart = _clock.Seconds;
					break;
				case MatchFinished f:
					OnMatchFinished( f );
					break;
			}
		}
	}

	private void Send( OnlineMessage message )
	{
		_outbox.Add( message );
		_lastSent = _clock.Seconds;
	}

	private void Emit( OnlineEvent e ) => _events.Add( e );
}
