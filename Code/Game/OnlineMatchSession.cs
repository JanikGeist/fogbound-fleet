#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using CoreMatch = Schiffe.Core.Match.Match;

namespace Schiffe.Game;

/// <summary>
/// One online match as the local player sees it: wraps the Core <see cref="OnlineSession"/> (protocol, timers, verification) behind
/// <see cref="IMatchSession"/>, so the director, the presentation and the UI work exactly as vs the AI. It adds nothing to the
/// protocol: it feeds the session with the clock tick and the bytes of the transport, turns the session's events into match events,
/// and offers the player's input (placement, volleys) and the status the HUD shows (timers, names, connection, verification, rematch).
/// <para>
/// <b>Seats.</b> The session's seats are host 0 / guest 1; everything this class exposes is in the <i>local view</i> (you 0, the
/// opponent 1), so a guest sees the same picture as the host. <see cref="LocalSeat"/> is the real seat, needed only to read
/// <see cref="ToRecord"/>.
/// </para>
/// <para>
/// <b>End of match.</b> The board is decided when the last ship sinks, but the result only counts once the opponent's fleet was
/// verified. Until then the view stays in <see cref="MatchPhase.Battle"/> with <see cref="IsVerifying"/>, and the finishing events
/// are held back; the winner shown is the session's (a failed verification flips it to the verifier).
/// </para>
/// </summary>
public sealed class OnlineMatchSession : IMatchSession
{
	private const ulong StreamPlacement = 12;
	private const ulong StreamEmplacements = 14;
	private const ulong StreamShips = 16;
	private const ulong StreamChoice = 21;
	private const ulong StreamThink = 22;

	private readonly OnlineSession _core;
	private readonly IClock _clock;
	private readonly int _round;
	private readonly Action<byte[]> _send;
	private readonly List<ShipPlacement>[] _revealed = { new(), new() };
	private readonly List<ShotResolved> _lastVolley = new();
	private readonly List<MatchEvent> _deferred = new();
	private readonly int[] _shots = new int[2];
	private readonly DeterministicRng _placementRng;
	private readonly DeterministicRng _emplacementRng;
	private readonly ITurnSeat? _auto;
	private LocalHumanController? _human;
	private bool _began;
	private bool _turnBegun;
	private bool _firedThisTurn;
	private OrderKind? _lastOrder;
	private OrderKind[]? _orders;
	private bool _presentationIdle = true;
	private bool _localReady;
	private double _graceDeadline;
	private double _placementDeadline;
	private double _autoPlacedAt;
	private bool _lieArmed;
	private bool _rematchRequestedByMe;
	private bool _finishedReleased;

	/// <summary>Creates the match around a Core session (host or guest) that has not begun yet.</summary>
	/// <param name="core">The protocol session.</param>
	/// <param name="settings">What the scene is built from (ids, map, rules as the local content resolves them).</param>
	/// <param name="local">The local player.</param>
	/// <param name="opponent">The opponent as far as known (updated with <see cref="SetOpponent"/>).</param>
	/// <param name="clock">The same clock the session uses (the HUD timers read it).</param>
	/// <param name="round">Number of this match within the lobby (rematches count up); frames of another round are ignored.</param>
	/// <param name="send">The transport: takes one protocol payload (round byte + encoded message) and carries it reliably, in order.</param>
	/// <param name="placementSeed">Seed of the player's random first placement.</param>
	/// <param name="directives">Test-only instructions (autoplay, lying); pass null or empty in a real match.</param>
	public OnlineMatchSession( OnlineSession core, ResolvedMatchSetup settings, PlayerInfo local, PlayerInfo opponent, IClock clock, int round,
		Action<byte[]> send, ulong placementSeed, OnlineDirectives? directives = null )
	{
		_core = core;
		Settings = settings;
		LocalInfo = local.Sanitized();
		OpponentInfo = opponent.Sanitized();
		_clock = clock;
		_round = round;
		_send = send;
		_placementRng = new DeterministicRng( placementSeed, StreamPlacement );
		Directives = directives ?? new OnlineDirectives();
		var ships = Directives.AutoPlay is { } player ? AiPlacement.ChooseShips( settings.Rules, player, new DeterministicRng( placementSeed, StreamShips ) )
			: settings.Rules.FleetOf( (settings.Source.Ships ?? "").Split( ',' ) );
		Placement = new FleetPlacement( Grid, settings.Rules, ships );
		_core.ChosenShips = () => new List<ShipClassDef>( Placement.Classes );
		Placement.Randomize( _placementRng );
		_emplacementRng = new DeterministicRng( placementSeed, StreamEmplacements );
		Emplacements = new EmplacementPlacement( Grid, new TargetBoard( Grid, settings.Rules ).HasEmplacements, Placement.HasShip );
		Placement.Changed += Emplacements.ClearCovered;
		Emplacements.Randomize( _emplacementRng );
		if ( Directives.AutoPlay is { } auto )
		{
			_auto = new AiController( AiFactory.Create( auto ), new DeterministicRng( placementSeed, StreamChoice ), new DeterministicRng( placementSeed, StreamThink ) );
		}
		else
		{
			_human = new LocalHumanController();
		}

		_lieArmed = Directives.LiarSeat == core.LocalSeat;
	}

	/// <summary>Raised when both players agreed to a rematch: the game layer builds the next round.</summary>
	public event Action? RematchBothAgreed;

	/// <inheritdoc />
	public event Action<MatchEvent>? EventRaised;

	// ------------------------------------------------------------------ status for the HUD

	/// <summary>The Core session (for tests and diagnostics).</summary>
	public OnlineSession Core => _core;

	/// <summary>The local player's name and fleet paint.</summary>
	public PlayerInfo LocalInfo { get; }

	/// <summary>The opponent's name and fleet paint.</summary>
	public PlayerInfo OpponentInfo { get; private set; }

	/// <summary>Test-only instructions this match runs with.</summary>
	public OnlineDirectives Directives { get; }

	/// <summary>Speed-up of the automated player's think time (net tests); 1 in a real match.</summary>
	public float AutoSpeed { get; set; } = 1f;

	/// <summary>True for the host (seat 0 of the protocol).</summary>
	public bool IsHost => _core.Role == OnlineRole.Host;

	/// <summary>True once the local fleet is locked (by the player or by the placement timer).</summary>
	public bool LocalReady => _localReady || _core.LocalFleet is not null;

	/// <summary>True once the opponent's fleet is committed.</summary>
	public bool OpponentReady => _core.OpponentCommitted;

	/// <summary>True while the locked fleet can still be taken back.</summary>
	public bool CanUnready => _core.CanWithdrawFleet;

	/// <summary>The match config is settled; the placement phase is on.</summary>
	public bool HasConfig { get; private set; }

	/// <summary>The placement timer ran out and the session placed a fleet for the player.</summary>
	public bool AutoPlaced { get; private set; }

	/// <summary>True for a few seconds after <see cref="AutoPlaced"/>: the player is told once, not for the whole match.</summary>
	public bool TellAutoPlaced => AutoPlaced && _clock.Seconds - _autoPlacedAt < AutoPlacedNoteSeconds;

	/// <summary>How long the player is told that the fleet was placed for them.</summary>
	public const double AutoPlacedNoteSeconds = 6;

	/// <summary>Seconds left to place (until the fleet is locked), or null if there is no placement timer running.</summary>
	public double? PlacementSecondsLeft => _core.Phase == OnlineSessionPhase.Placement && !LocalReady ? Math.Max( 0, _placementDeadline - _clock.Seconds ) : null;

	/// <summary>Seconds left of the current turn, or null outside a timed turn.</summary>
	public double? TurnSecondsLeft
	{
		get
		{
			if ( _core.Phase != OnlineSessionPhase.Battle || _core.Match is not { Step: BattleStep.AwaitingShot } || _core.Config?.Rules.TurnTimerSeconds is not { } limit )
			{
				return null;
			}

			return Math.Max( 0, limit - (_clock.Seconds - _core.TurnStartedAt) );
		}
	}

	/// <summary>True while the opponent's connection is lost (the grace period runs).</summary>
	public bool PeerLost => _core.PeerLost && _core.Result is null;

	/// <summary>Seconds left of the grace period.</summary>
	public double GraceSecondsLeft => PeerLost ? Math.Max( 0, _graceDeadline - _clock.Seconds ) : 0;

	/// <summary>True once the board is decided but the opponent's fleet is not verified yet.</summary>
	public bool IsVerifying => _core.Phase == OnlineSessionPhase.Revealing;

	/// <summary>The session's result once over (real seats, see <see cref="WinnerView"/>).</summary>
	public OnlineResult? Result => _core.Result;

	/// <summary>True if the opponent's whole fleet and every answer checked out.</summary>
	public bool Verified => _core.Result?.Verified ?? false;

	/// <summary>The seat (local view) that cheated or broke the protocol, or -1.</summary>
	public int CulpritView => _core.Result is { Culprit: >= 0 } r ? View( r.Culprit ) : -1;

	/// <summary>True if the session ended without a match (protocol version mismatch, handshake failure).</summary>
	public bool Aborted => _core.Result is not null && _core.Match is null;

	/// <summary>True if the opponent asked for a rematch.</summary>
	public bool PeerWantsRematch { get; private set; }

	/// <summary>True after the local player asked for a rematch.</summary>
	public bool RematchRequestedByMe => _rematchRequestedByMe;

	/// <summary>True if the opponent's own verdict arrived and differs from the local result.</summary>
	public bool VerdictDisagrees => _core.PeerVerdict is { } v && _core.Result is { } r && (v.Winner != r.Winner || v.Reason != r.Reason);

	/// <summary>Debug: makes the next hit answer a lie (net test of the cheat detection).</summary>
	public void ArmLie() => _lieArmed = true;

	/// <summary>Sets the opponent's name and fleet paint once known.</summary>
	public void SetOpponent( PlayerInfo info ) => OpponentInfo = info.Sanitized();

	/// <summary>Starts the session (the host sends its hello). Call once the transport is up.</summary>
	public void Begin()
	{
		if ( _began )
		{
			return;
		}

		_began = true;
		_core.Begin();
		Pump();
	}

	/// <summary>Takes a protocol payload from the transport. Frames of another round, or before <see cref="Begin"/>, are ignored.</summary>
	public void ReceiveProtocol( byte[] payload )
	{
		if ( !_began || payload.Length < 1 || payload[0] != (byte)_round )
		{
			return;
		}

		_core.ReceiveBytes( new ReadOnlySpan<byte>( payload, 1, payload.Length - 1 ) );
		Pump();
	}

	/// <summary>Tells the session the transport lost or regained the peer.</summary>
	public void SetTransportConnected( bool connected )
	{
		if ( !_began )
		{
			return;
		}

		if ( connected )
		{
			_core.PeerReconnected();
		}
		else
		{
			_core.PeerDisconnected();
		}

		Pump();
	}

	/// <summary>The other player left for good (the lobby is gone): they forfeit at once.</summary>
	public void PeerLeft()
	{
		if ( _began )
		{
			_core.PeerLeft();
			Pump();
		}
	}

	/// <summary>Asks for a rematch (or accepts the opponent's). Only once the match is over.</summary>
	public bool RequestRematch()
	{
		var ok = _core.RequestRematch();
		_rematchRequestedByMe |= ok;
		Pump();
		return ok;
	}

	// ------------------------------------------------------------------ IMatchSession

	/// <inheritdoc />
	public ResolvedMatchSetup Settings { get; }

	/// <inheritdoc />
	public RuleSet Rules => _core.Config?.Rules ?? Settings.Rules;

	/// <inheritdoc />
	public GridShape Grid => Settings.Grid;

	/// <inheritdoc />
	public FleetPlacement Placement { get; }

	/// <inheritdoc />
	public EmplacementPlacement Emplacements { get; }

	/// <inheritdoc />
	public IReadOnlyList<Emplacement> FinalEnemyEmplacements => Phase == MatchPhase.Finished ? _core.OpponentEmplacements : Array.Empty<Emplacement>();

	/// <inheritdoc />
	public LocalHumanController? Human => _human;

	/// <inheritdoc />
	public OnlineMatchSession? Online => this;

	/// <inheritdoc />
	public MatchPhase Phase
	{
		get
		{
			if ( _core.Match is not { } m )
			{
				return MatchPhase.Setup;
			}

			return m.Phase == MatchPhase.Finished && _core.Result is null ? MatchPhase.Battle : m.Phase;
		}
	}

	/// <inheritdoc />
	public int CurrentSeat => _core.Match is { Phase: MatchPhase.Battle } m && m.CurrentSeat >= 0 ? View( m.CurrentSeat ) : -1;

	/// <inheritdoc />
	public bool IsAwaitingShot => _core.Phase == OnlineSessionPhase.Battle && _core.Match is { Step: BattleStep.AwaitingShot };

	/// <inheritdoc />
	public int Turns => _core.Match?.TurnNumber ?? 0;

	/// <summary>The winner's seat in the local view, or -1 (also before the end and after an aborted session).</summary>
	public int WinnerView => _core.Result is { Winner: >= 0 } r ? View( r.Winner ) : -1;

	/// <inheritdoc />
	public int Winner => Phase == MatchPhase.Finished ? WinnerView : -1;

	/// <inheritdoc />
	public FinishReason? Reason => _core.Match?.Reason;

	/// <inheritdoc />
	public int LocalSeat => _core.LocalSeat;

	/// <inheritdoc />
	public MatchRecord ToRecord() => _core.Match!.ToRecord();

	/// <inheritdoc />
	public int RejectedCommands { get; private set; }

	/// <inheritdoc />
	public int ShotsBy( int seat ) => _shots[seat];

	/// <inheritdoc />
	public IReadOnlyList<ShotResolved> LastVolley => _lastVolley;

	/// <inheritdoc />
	public bool IsInputUnlocked => _human is { IsPicking: true } && _presentationIdle && !_firedThisTurn && !_core.IsWaitingForHost && IsAwaitingShot && _core.Match!.CurrentSeat == _core.LocalSeat && _core.Match.CounterTargets is null;

	/// <inheritdoc />
	public TargetBoard BoardOf( int attacker ) => _core.Match is { } m ? m.TargetBoardOf( Real( attacker ) ) : new TargetBoard( Grid, Rules );

	/// <inheritdoc />
	public IReadOnlyList<ShipPlacement> RevealedTo( int attacker ) => _revealed[attacker];

	/// <inheritdoc />
	public IReadOnlyList<ShipPlacement> OwnShips => _core.LocalFleet?.Ships ?? Placement.Placed;

	/// <inheritdoc />
	public bool IsOwnShipSunk( int index ) => _core.LocalFleet is { } f && _core.Match is { } m && AllHit( m.TargetBoardOf( _core.OpponentSeat ), f[index] );

	/// <inheritdoc />
	public IReadOnlyList<ShipPlacement>? FinalEnemyFleet => Phase == MatchPhase.Finished ? _core.OpponentFleet : null;

	/// <inheritdoc />
	public bool IsEnemyShipSunk( int index ) => _core.OpponentFleet is { } f && _core.Match is { } m && AllHit( m.TargetBoardOf( _core.LocalSeat ), f[index] );

	/// <inheritdoc />
	public bool RandomizePlacement()
	{
		if ( _core.Phase != OnlineSessionPhase.Placement || LocalReady || !Placement.Randomize( _placementRng ) )
		{
			return false;
		}

		Emplacements.Randomize( _emplacementRng );
		return true;
	}

	/// <inheritdoc />
	public bool Ready()
	{
		if ( _core.Phase != OnlineSessionPhase.Placement || LocalReady || Placement.ToFleet() is not { } fleet || !Emplacements.IsComplete )
		{
			return false;
		}

		var ok = _core.SubmitFleet( fleet, Emplacements.Placed );
		_localReady = ok;
		Pump();
		return ok;
	}

	/// <summary>Takes Ready back, to place again. The fleet unlocks once the opponent's side agreed (a round trip).</summary>
	public bool Unready()
	{
		var ok = _core.WithdrawFleet();
		Pump();
		return ok;
	}

	/// <inheritdoc />
	public bool RequestFire( Coord cell )
	{
		if ( !IsInputUnlocked || !_human!.Request( cell ) )
		{
			return false;
		}

		TryPlayTurn( 0f );
		return true;
	}

	/// <inheritdoc />
	public IReadOnlyList<OrderSlot> Orders => _core.Match is { } m && _core.LocalFleet is { } fleet ? OrderSlot.For( m, _core.LocalSeat, _core.StrengthOf, _orders ??= FleetOrders.Of( fleet ) ) : Array.Empty<OrderSlot>();

	/// <inheritdoc />
	public bool RequestOrder( FleetOrder order )
	{
		if ( !IsInputUnlocked || !_human!.Request( order ) )
		{
			return false;
		}

		TryPlayTurn( 0f );
		return _firedThisTurn;
	}

	/// <inheritdoc />
	public bool ToolsUsed => _core.ToolsUsed;

	/// <inheritdoc />
	public bool CanUseTools => _presentationIdle && !_firedThisTurn && _core.CanUseTools;

	/// <inheritdoc />
	public bool UseTool( AdminAction action, int seat, Coord? cell = null )
	{
		if ( !CanUseTools || !_core.TryTool( action, Real( seat ), cell ) )
		{
			return false;
		}

		Pump();
		return true;
	}

	/// <inheritdoc />
	public (IReadOnlyList<ShipPlacement> Ships, IReadOnlyList<Emplacement> Emplacements)? LookAtEnemy()
	{
		if ( _core.ShownFleet is { } fleet )
		{
			return (fleet, _core.ShownEmplacements);
		}

		if ( !_core.AwaitsFleet )
		{
			UseTool( AdminAction.ShowFleet, MatchSession.AiSeat );
		}

		return null;
	}

	/// <inheritdoc />
	public bool CanMoveEnemyShip( int index, Coord origin, Orientation orientation ) => CanUseTools && _core.CanMove( _core.OpponentSeat, index, origin, orientation );

	/// <inheritdoc />
	public bool MoveEnemyShip( int index, Coord origin, Orientation orientation )
	{
		if ( !CanUseTools || !_core.TryMove( _core.OpponentSeat, index, origin, orientation ) )
		{
			return false;
		}

		Pump();
		return true;
	}

	/// <inheritdoc />
	public bool EndNow( int winner ) => UseTool( AdminAction.Defeat, 1 - winner );

	/// <inheritdoc />
	public bool CancelPick( Coord cell ) => IsInputUnlocked && _human!.Unrequest( cell );

	/// <inheritdoc />
	public void Forfeit()
	{
		_core.Concede();
		Pump();
	}

	/// <inheritdoc />
	public void Tick( float dt, bool presentationIdle )
	{
		_presentationIdle = presentationIdle;
		if ( !_began )
		{
			return;
		}

		_core.Tick();
		Pump();
		if ( _auto is not null && _core.Phase == OnlineSessionPhase.Placement && !LocalReady )
		{
			Ready();
		}

		TryPlayTurn( dt );
	}

	// ------------------------------------------------------------------ internals

	private int Real( int view ) => view == 0 ? _core.LocalSeat : _core.OpponentSeat;

	private int View( int real ) => real == _core.LocalSeat ? 0 : 1;

	private static bool AllHit( TargetBoard board, ShipPlacement ship )
	{
		foreach ( var c in ship.Cells )
		{
			if ( board.StateAt( c ) is not (CellState.Hit or CellState.Sunk) )
			{
				return false;
			}
		}

		return true;
	}

	private void TryPlayTurn( float dt )
	{
		if ( !IsAwaitingShot || _core.Match!.CurrentSeat != _core.LocalSeat || !_presentationIdle || _firedThisTurn || _core.IsWaitingForHost )
		{
			return;
		}

		if ( _core.Match.CounterTargets is { } battery )
		{
			if ( _core.TryFire( battery ).IsAccepted )
			{
				_firedThisTurn = true; // a coastal battery fires by itself; the turn begins once that has been shown
				Pump();
			}
			else
			{
				RejectedCommands++;
			}

			return;
		}

		ITurnSeat controller = (ITurnSeat?)_auto ?? _human!;
		var shots = _core.Match.ShotsRequired;
		if ( !_turnBegun )
		{
			controller.BeginTurn( BoardOf( MatchSession.HumanSeat ), Rules, shots );
			_turnBegun = true;
			dt = 0f;
		}

		if ( !controller.Advance( dt * (_auto is null ? 1f : AutoSpeed) ) )
		{
			return;
		}

		var result = _core.AvailableOrders is { Count: > 0 } available && controller.ChooseOrder( BoardOf( MatchSession.HumanSeat ), Rules, available ) is { } order
			? _core.TryOrder( order )
			: _core.TryFire( controller.ChooseTargets( BoardOf( MatchSession.HumanSeat ), Rules, shots ) );
		if ( !result.IsAccepted )
		{
			RejectedCommands++;
			_turnBegun = false;
			return;
		}

		_firedThisTurn = true;
		Pump();
	}

	private void Pump()
	{
		foreach ( var e in _core.DrainEvents() )
		{
			switch ( e )
			{
				case MatchEventRaised m:
					Handle( m.Event );
					break;
				case Schiffe.Core.Online.ConfigAccepted:
					HasConfig = true;
					break;
				case PlacementStarted p:
					_placementDeadline = p.DeadlineSeconds;
					break;
				case FleetAutoPlaced:
					AutoPlaced = true;
					_autoPlacedAt = _clock.Seconds;
					Emplacements.Set( _core.LocalEmplacements );
					break;
				case Schiffe.Core.Online.FleetWithdrawn:
					_localReady = false;
					_orders = null; // the next fleet may have other ships
					break;
				case PeerConnectionLost l:
					_graceDeadline = _clock.Seconds + l.GraceSeconds;
					break;
				case RematchRequested:
					PeerWantsRematch = true;
					break;
				case Schiffe.Core.Online.RematchAgreed:
					RematchBothAgreed?.Invoke();
					break;
				case SessionFinished:
					ReleaseFinish();
					break;
			}
		}

		foreach ( var message in _core.DrainOutbox() )
		{
			var outgoing = Tamper( message );
			var bytes = MessageCodec.Encode( outgoing );
			var payload = new byte[bytes.Length + 1];
			payload[0] = (byte)_round;
			Array.Copy( bytes, 0, payload, 1, bytes.Length );
			_send( payload );
		}
	}

	/// <summary>Debug only: the one lie a net test asks for (a hit answered as a miss).</summary>
	private OnlineMessage Tamper( OnlineMessage message )
	{
		if ( _lieArmed && message is Answer { Outcome: ShotOutcome.Hit } a )
		{
			_lieArmed = false;
			return a with { Outcome = ShotOutcome.Miss };
		}

		return message;
	}

	private void Handle( MatchEvent e )
	{
		switch ( e )
		{
			case PhaseChanged { To: MatchPhase.Finished }:
			case MatchFinished:
				_deferred.Add( e );
				return;
			case TurnStarted t:
				_lastVolley.Clear();
				_turnBegun = false;
				_firedThisTurn = false;
				Raise( t with { Seat = View( t.Seat ) } );
				return;
			case OrderGiven o:
				_lastVolley.Clear();
				_lastOrder = o.Order.Kind;
				Raise( o with { Attacker = View( o.Attacker ) } );
				return;
			case EmplacementsActed a:
				if ( _lastOrder == OrderKind.SpotterPlane && a.CellsLeft.Length == 0 )
				{
					_turnBegun = false; // shot down: the shot is still to come
					_firedThisTurn = false;
				}

				Raise( a with { Defender = View( a.Defender ) } );
				return;
			case AdminActed a:
				_turnBegun = false;
				_firedThisTurn = false;
				_human?.Stop();
				var tool = a.Command with { Seat = View( a.Command.Seat ) };
				tool.CorrectRevealed( _revealed[1 - tool.Seat] );
				Raise( new AdminActed( tool ) );
				return;
			case AreaGivenAway g:
				Raise( g with { Attacker = View( g.Attacker ) } );
				return;
			case ScanResolved s:
				_turnBegun = false; // the shot is still to come
				_firedThisTurn = false;
				Raise( s with { Attacker = View( s.Attacker ), Defender = View( s.Defender ) } );
				return;
			case SonarResolved s:
				Raise( s with { Attacker = View( s.Attacker ), Defender = View( s.Defender ) } );
				return;
			case ShotFired f:
				Raise( f with { Attacker = View( f.Attacker ) } );
				return;
			case ShotResolved r:
				var view = r with { Attacker = View( r.Attacker ), Defender = View( r.Defender ) };
				_lastVolley.Add( view );
				_shots[view.Attacker]++;
				Raise( view );
				return;
			case ShipSunk k:
				var sunk = k with { Attacker = View( k.Attacker ), Defender = View( k.Defender ) };
				if ( sunk.Placement is { } p )
				{
					_revealed[sunk.Attacker].Add( p );
				}

				Raise( sunk );
				return;
			default:
				Raise( e );
				return;
		}
	}

	private void ReleaseFinish()
	{
		if ( _finishedReleased )
		{
			return;
		}

		_finishedReleased = true;
		foreach ( var e in _deferred )
		{
			Raise( e is MatchFinished f ? f with { Winner = WinnerView >= 0 ? WinnerView : View( f.Winner ) } : e );
		}

		_deferred.Clear();
	}

	private void Raise( MatchEvent e ) => EventRaised?.Invoke( e );
}
