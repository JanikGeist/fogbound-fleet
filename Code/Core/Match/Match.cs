#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Match;

/// <summary>
/// The match state machine: pure and deterministic, no fleets, no clock, no randomness except the seeded offline toss and the seeded target of a coastal battery.
/// Setup → Placement → CoinToss → Battle (AwaitingShot ⇄ AwaitingResolution) → Finished.
/// Every command is validated first and rejected with a <see cref="RejectReason"/> without touching state.
/// Accepted commands are logged (<see cref="Commands"/>) and produce events (<see cref="DrainEvents"/>).
/// </summary>
/// <remarks>
/// Seat 0/1. <b>Resolve</b> is sent by the <i>defender</i> (the owner of the shot-at fleet), in firing order.
/// Win condition: the match never sees fleets, so it derives it from public information. With
/// <see cref="RevealOnSunk.ClassAndPosition"/> / <see cref="RevealOnSunk.ClassOnly"/> the defender is out of ships when
/// every ship is accounted for as sunk on the attacker's <see cref="TargetBoard"/>. With <see cref="RevealOnSunk.Nothing"/>
/// every resolution must carry the defender's ships afloat (<see cref="ResolveCommand.ShipsAfloat"/>); 0 ends the match.
/// The same count feeds <see cref="ShotPolicy"/> for salvo turns.
/// Turn timeout: a timed-out turn is skipped (the other seat starts, an extra shot is lost). A placement timeout is
/// not a match command: the Game layer auto-places and commits.
/// </remarks>
public sealed class Match
{
	private readonly bool[] _committed = new bool[2];
	private readonly TargetBoard[] _boards;
	private readonly int[] _afloat = new int[2];
	private readonly List<Coord> _pending = new();
	private readonly List<MatchCommand> _log = new();
	private readonly List<MatchEvent> _events = new();
	private readonly int[] _pause = new int[2];
	private bool _mineHit;
	private bool _jammed; // the order just given named no area
	private bool _counterOwed; // a coastal battery answered: the defender's next turn opens with its shot
	private const ulong CounterStream = 1000; // plus the turn number: a stream of the seed per answer of a coastal battery
	private Coord[]? _counterShots; // the cells it fires at, while that is due or the shells are on their way
	private readonly int[,] _cooldown = new int[2, FleetOrders.All.Length];
	private readonly bool[] _cooldownCut = new bool[2];
	private readonly List<Coord> _scan = new();
	private readonly List<Coord> _scanLand = new();
	private List<Coord> _orderCells = new();
	private int _pendingIndex;
	private bool _orderGiven;
	private OrderKind _lastOrder;
	private GiveOrderCommand? _order;
	private BracketRun? _bracket;
	private bool _torpedoRunning;
	private bool _ordersOpened; // by a test tool, without a hit

	/// <summary>Creates a match in <see cref="MatchPhase.Setup"/>.</summary>
	public Match( MatchSettings settings )
	{
		Settings = settings ?? throw new ArgumentNullException( nameof( settings ) );
		_boards = new[] { new TargetBoard( settings.Grid, settings.Rules ), new TargetBoard( settings.Grid, settings.Rules ) };
		_afloat[0] = _afloat[1] = settings.Rules.ShipCount;
	}

	/// <summary>Settings the match was created from.</summary>
	public MatchSettings Settings { get; }

	/// <summary>Current phase.</summary>
	public MatchPhase Phase { get; private set; } = MatchPhase.Setup;

	/// <summary>Sub-state of the battle.</summary>
	public BattleStep Step { get; private set; }

	/// <summary>The attacking seat of the current turn, or -1 outside battle.</summary>
	public int CurrentSeat { get; private set; } = -1;

	/// <summary>The seat that shoots first (set after the coin toss), or -1.</summary>
	public int StartingSeat { get; private set; } = -1;

	/// <summary>Number of the current turn (1-based; an extra shot starts a new turn).</summary>
	public int TurnNumber { get; private set; }

	/// <summary>Winner once finished, otherwise -1.</summary>
	public int Winner { get; private set; } = -1;

	/// <summary>How the match ended.</summary>
	public FinishReason? Reason { get; private set; }

	/// <summary>Shots the current seat has to fire this turn (0 unless awaiting a shot).</summary>
	public int ShotsRequired => Step == BattleStep.AwaitingShot ? _counterShots?.Length ?? RequiredShots( CurrentSeat ) : 0;

	/// <summary>Shots fired but not yet resolved.</summary>
	public int PendingShots => Step == BattleStep.AwaitingResolution ? _pending.Count - _pendingIndex : 0;

	/// <summary>The next shot to resolve (only while awaiting resolution).</summary>
	public Coord? NextPendingShot => Step == BattleStep.AwaitingResolution ? _pending[_pendingIndex] : null;

	/// <summary>The seat that has to resolve the pending shots (the defender), or -1.</summary>
	public int Resolver => Step is BattleStep.AwaitingResolution or BattleStep.AwaitingScan or BattleStep.AwaitingSonar or BattleStep.AwaitingDefence ? 1 - CurrentSeat : -1;

	/// <summary>The unshot cells a spotter plane is looking at (empty unless <see cref="BattleStep.AwaitingScan"/>).</summary>
	public IReadOnlyList<Coord> PendingScan => Step == BattleStep.AwaitingScan ? _scan : Array.Empty<Coord>();

	/// <summary>The unshelled land cells a spotter plane is looking at; an emplacement there is seen.</summary>
	public IReadOnlyList<Coord> PendingScanLand => Step == BattleStep.AwaitingScan ? _scanLand : Array.Empty<Coord>();

	/// <summary>The cells a sonar is listening at (empty unless <see cref="BattleStep.AwaitingSonar"/>).</summary>
	public IReadOnlyList<Coord> PendingPings => Step == BattleStep.AwaitingSonar ? _orderCells : Array.Empty<Coord>();

	/// <summary>True if this match is played with emplacements: the rules have them and the map has the islands.</summary>
	public bool HasEmplacements => _boards[0].HasEmplacements;

	/// <summary>True once either side has hit a ship, an emplacement or a mine: from then on both fleets may give orders.</summary>
	public bool OrdersUnlocked => Settings.Rules.FleetOrders && (_ordersOpened || HasHit( _boards[0] ) || HasHit( _boards[1] ));

	/// <summary>
	/// Where the coastal battery of the current seat fires now, else null. The rules choose the cells and take no others, so whoever drives the match sends
	/// them at once, without asking the player. The seat's turn proper follows it, with its orders and countdowns.
	/// </summary>
	public IReadOnlyList<Coord>? CounterTargets => Step == BattleStep.AwaitingShot ? _counterShots : null;

	/// <summary>True if the current seat already gave an order this turn (after a scan the shot is still to come).</summary>
	public bool OrderGivenThisTurn => _orderGiven;

	/// <summary>
	/// Turns <paramref name="seat"/> still has to play without this order, the running one included; 0 when it may give it. The longer of two waits:
	/// the ship's own cooldown, which every turn of the seat and an enemy turn with hits (<see cref="OrderCooldownCut"/>) count down and a lost ship
	/// ends, and the fleet's pause after any order, which only the seat's turns without an order count down. A mine makes every wait longer.
	/// </summary>
	public int OrderCooldown( int seat, OrderKind kind ) => Math.Max( _pause[CheckSeat( seat )], _cooldown[seat, (int)kind] );

	/// <summary>
	/// True if hits in the enemy's last turn shortened the wait for this order. They take one off, however many there were:
	/// otherwise one air strike could give the other side its next order at once.
	/// </summary>
	public bool OrderCooldownCut( int seat, OrderKind kind )
		=> _cooldownCut[CheckSeat( seat )] && _cooldown[seat, (int)kind] > 0 && _cooldown[seat, (int)kind] >= _pause[seat];

	/// <summary>
	/// True while a seat's ship can give its order, now or after the cooldown: the fleet has one and it is not sunk. When players choose their ships,
	/// true if it may have one, as far as the enemy knows.
	/// </summary>
	public bool HasOrder( int seat, OrderKind kind ) => _boards[1 - CheckSeat( seat )].MayHaveAfloat( FleetOrders.ClassOf( kind ) );

	/// <summary>
	/// The orders <paramref name="seat"/> may give right now. The strengths come from the seat's own keeper, so this belongs to that seat only.
	/// </summary>
	public IReadOnlyList<AvailableOrder> AvailableOrders( int seat, IFleetKeeper keeper )
	{
		var list = new List<AvailableOrder>();
		if ( Step != BattleStep.AwaitingShot || CurrentSeat != seat || _orderGiven || _counterShots is not null || !OrdersUnlocked )
		{
			return list;
		}

		foreach ( var kind in FleetOrders.All )
		{
			if ( HasOrder( seat, kind ) && OrderCooldown( seat, kind ) == 0 && keeper.StrengthOf( kind ) is > 0 and var strength )
			{
				list.Add( new AvailableOrder( kind, strength ) );
			}
		}

		return list;
	}

	/// <summary>True once a test tool changed this match (<see cref="AdminCommand"/>): it doesn't count.</summary>
	public bool ToolsUsed { get; private set; }

	/// <summary>Accepted commands so far, in order.</summary>
	public IReadOnlyList<MatchCommand> Commands => _log;

	/// <summary>Ships a seat still has afloat (as known from public information).</summary>
	public int ShipsAfloat( int seat ) => _afloat[CheckSeat( seat )];

	/// <summary>True once the seat committed its fleet.</summary>
	public bool IsCommitted( int seat ) => _committed[CheckSeat( seat )];

	/// <summary>A copy of what <paramref name="seat"/> knows about the opponent's waters (safe to hand to an AI).</summary>
	public TargetBoard TargetBoardOf( int seat ) => _boards[CheckSeat( seat )].Clone();

	/// <summary>Takes all events emitted since the last call.</summary>
	public IReadOnlyList<MatchEvent> DrainEvents()
	{
		var copy = _events.ToArray();
		_events.Clear();
		return copy;
	}

	/// <summary>Setup → Placement.</summary>
	public CommandResult Start() => Execute( new StartCommand() );

	/// <summary>A seat locked its fleet of <paramref name="shipCount"/> ships.</summary>
	public CommandResult CommitFleet( int seat, int shipCount ) => Execute( new CommitFleetCommand( seat, shipCount ) );

	/// <summary>Offline coin toss from <c>DeterministicRng(Settings.Seed)</c>; logged as the resulting <see cref="SetStartingSeatCommand"/>.</summary>
	public CommandResult TossCoin()
	{
		if ( Phase != MatchPhase.CoinToss )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		return SetStartingSeat( new DeterministicRng( Settings.Seed ).NextInt( 2 ) );
	}

	/// <summary>Sets the starting seat (online: result of the fairness coin toss) and starts the battle.</summary>
	public CommandResult SetStartingSeat( int seat ) => Execute( new SetStartingSeatCommand( seat ) );

	/// <summary>One shot (<c>ShotPolicy.One</c>, or a salvo with one ship left).</summary>
	public CommandResult Fire( int seat, Coord target ) => Execute( new FireCommand( seat, new[] { target } ) );

	/// <summary>All targets of a multi-shot turn, in firing order.</summary>
	public CommandResult FireSalvo( int seat, IReadOnlyList<Coord> targets )
	{
		var copy = new Coord[targets.Count];
		for ( var i = 0; i < copy.Length; i++ )
		{
			copy[i] = targets[i];
		}

		return Execute( new FireCommand( seat, copy ) );
	}

	/// <summary>The defender <paramref name="seat"/> answers the next pending shot.</summary>
	public CommandResult Resolve( int seat, Coord target, ShotResult result, int? shipsAfloat = null ) => Execute( new ResolveCommand( seat, target, result, shipsAfloat ) );

	/// <summary>The current seat gives an order; strength and area come from its own <paramref name="keeper"/>.</summary>
	public CommandResult GiveOrder( int seat, FleetOrder order, IFleetKeeper keeper ) => Execute( OrderCommand( seat, order, keeper ) );

	/// <summary>The command for an order: strength and area are what the seat's own <paramref name="keeper"/> says. Every order of a ship names a smaller area, unless the seat's jamming station silences it.</summary>
	public GiveOrderCommand OrderCommand( int seat, FleetOrder order, IFleetKeeper keeper )
	{
		var strength = keeper.StrengthOf( order.Kind );
		foreach ( var e in keeper.Emplacements )
		{
			if ( strength > 0 && e.Kind == EmplacementKind.JammingStation && CanJam( seat, order.Kind, e.Cell ) )
			{
				return new GiveOrderCommand( seat, order, strength, null, e.Cell );
			}
		}

		return new GiveOrderCommand( seat, order, strength, strength > 0 && FleetOrders.RevealsQuarter( order.Kind ) ? keeper.QuarterOf( order.Kind, Quarters.NextLevel( KnownArea( seat, order.Kind ) ) ) : null );
	}

	/// <summary>The defender <paramref name="seat"/> answers a spotter plane.</summary>
	public CommandResult ResolveScan( int seat, int count, params Coord[] sites ) => Execute( new ResolveScanCommand( seat, count, sites ) );

	/// <summary>
	/// The next answer an order needs before its shots land (defence, area, scan or sonar), from the keeper of the seat that owes it; null when none
	/// is due. Index = seat. Online every peer only has its own keeper and calls the parts for its own seat.
	/// </summary>
	public MatchCommand? AnswerOrder( IFleetKeeper[] keepers ) => Step switch
	{
		BattleStep.AwaitingDefence => DefenceOf( keepers[1 - CurrentSeat] ),
		BattleStep.AwaitingArea => AreaOf( keepers[CurrentSeat] ),
		BattleStep.AwaitingScan => ScanOf( keepers[1 - CurrentSeat] ),
		BattleStep.AwaitingSonar => SonarOf( keepers[1 - CurrentSeat] ),
		_ => null,
	};

	/// <summary>Which emplacements of the defender act against the order just given. Acting is never a choice, so a false answer can be proven.</summary>
	public DefendCommand DefenceOf( IFleetKeeper defender )
	{
		var acting = new List<Emplacement>();
		foreach ( var e in defender.Emplacements )
		{
			if ( !CanAct( e ) )
			{
				continue;
			}

			// A torpedo that meets a ship first never reaches the net.
			if ( e.Kind == EmplacementKind.TorpedoNet )
			{
				var before = _orderCells.GetRange( 0, CellsLeft( e ) );
				before.RemoveAll( c => !_boards[CurrentSeat].CanTarget( c ) );
				if ( defender.CountShips( before ) > 0 )
				{
					continue;
				}
			}

			acting.Add( e );
		}

		return new DefendCommand( 1 - CurrentSeat, acting.ToArray() );
	}

	/// <summary>The smaller area the attacker has to give away to a listening post.</summary>
	public GiveAwayCommand AreaOf( IFleetKeeper attacker )
		=> new( CurrentSeat, attacker.QuarterOf( _lastOrder, Quarters.NextLevel( KnownArea( CurrentSeat, _lastOrder ) ) ) );

	/// <summary>What a spotter plane sees of the defender's fleet and emplacements.</summary>
	public ResolveScanCommand ScanOf( IFleetKeeper defender )
	{
		var sites = new List<Coord>();
		var hulk = 0;
		foreach ( var e in defender.Emplacements )
		{
			hulk += e.Kind == EmplacementKind.DecoyHulk && _scan.Contains( e.Cell ) ? 1 : 0; // from the air it is a ship
			if ( _scanLand.Contains( e.Cell ) )
			{
				sites.Add( e.Cell );
			}
		}

		return new ResolveScanCommand( 1 - CurrentSeat, defender.CountShips( _scan ) + hulk, sites.ToArray() );
	}

	/// <summary>What a sonar hears of the defender's fleet. A decoy hulk echoes like a ship.</summary>
	public ResolveSonarCommand SonarOf( IFleetKeeper defender )
	{
		var board = _boards[CurrentSeat];
		var hulks = new List<Coord>();
		foreach ( var e in defender.Emplacements )
		{
			if ( e.Kind == EmplacementKind.DecoyHulk )
			{
				hulks.Add( e.Cell );
			}
		}

		var distances = new int[_orderCells.Count];
		for ( var i = 0; i < distances.Length; i++ )
		{
			distances[i] = -1;
			for ( var d = 0; d <= SonarRange && distances[i] < 0; d++ )
			{
				var ring = Sonar.Ring( board, _orderCells[i], d );
				if ( defender.CountShips( ring ) > 0 || ring.Exists( hulks.Contains ) )
				{
					distances[i] = d;
				}
			}
		}

		return new ResolveSonarCommand( 1 - CurrentSeat, distances );
	}

	private int SonarRange => Sonar.RangeOf( _order!.Strength, Settings.Grid );

	/// <summary>The seat forfeits.</summary>
	public CommandResult Forfeit( int seat ) => Execute( new ForfeitCommand( seat ) );

	/// <summary>The seat's turn timer elapsed.</summary>
	public CommandResult TimeOut( int seat ) => Execute( new TimeOutCommand( seat ) );

	/// <summary>Validates and applies a command. This is the single entry point; the helpers above build commands.</summary>
	public CommandResult Execute( MatchCommand command )
	{
		var result = command switch
		{
			StartCommand => DoStart(),
			CommitFleetCommand c => DoCommit( c ),
			SetStartingSeatCommand c => DoSetStart( c ),
			FireCommand c => DoFire( c ),
			ResolveCommand c => DoResolve( c ),
			GiveOrderCommand c => DoGiveOrder( c ),
			ResolveScanCommand c => DoResolveScan( c ),
			ResolveSonarCommand c => DoResolveSonar( c ),
			DefendCommand c => DoDefend( c ),
			GiveAwayCommand c => DoGiveAway( c ),
			ForfeitCommand c => DoForfeit( c ),
			TimeOutCommand c => DoTimeOut( c ),
			AdminCommand c => DoAdmin( c ),
			_ => throw new ArgumentException( "unknown command", nameof( command ) ),
		};

		if ( result.IsAccepted )
		{
			_log.Add( command );
		}

		return result;
	}

	/// <summary>The record of this match so far (settings + accepted commands + outcome).</summary>
	public MatchRecord ToRecord() => new( Settings, _log.ToArray(), Phase == MatchPhase.Finished ? Winner : null, Reason );

	private CommandResult DoStart()
	{
		if ( Phase != MatchPhase.Setup )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		SetPhase( MatchPhase.Placement );
		return CommandResult.Accepted;
	}

	private CommandResult DoCommit( CommitFleetCommand c )
	{
		if ( Phase != MatchPhase.Placement )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		if ( _committed[c.Seat] )
		{
			return CommandResult.Rejected( RejectReason.AlreadyCommitted );
		}

		if ( c.ShipCount != Settings.Rules.ShipCount )
		{
			return CommandResult.Rejected( RejectReason.WrongShipCount );
		}

		_committed[c.Seat] = true;
		if ( _committed[0] && _committed[1] )
		{
			SetPhase( MatchPhase.CoinToss );
		}

		return CommandResult.Accepted;
	}

	private CommandResult DoSetStart( SetStartingSeatCommand c )
	{
		if ( Phase != MatchPhase.CoinToss )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		StartingSeat = c.Seat;
		SetPhase( MatchPhase.Battle );
		BeginTurn( c.Seat, TurnCause.Start );
		return CommandResult.Accepted;
	}

	/// <summary>Why the match would refuse this volley right now, or null if it would take it. Changes nothing.</summary>
	public RejectReason? CheckFire( FireCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingShot )
		{
			return RejectReason.WrongPhase;
		}

		if ( !IsSeat( c.Seat ) )
		{
			return RejectReason.InvalidSeat;
		}

		if ( c.Seat != CurrentSeat )
		{
			return RejectReason.NotYourTurn;
		}

		if ( _counterShots is not null )
		{
			return c.Targets.AsSpan().SequenceEqual( _counterShots ) ? null : RejectReason.NotTheBatterysTarget;
		}

		var required = Math.Min( RequiredShots( c.Seat ), _boards[c.Seat].Count( CellState.Unknown ) );
		return CheckTargets( _boards[c.Seat], c.Targets, required );
	}

	private CommandResult DoFire( FireCommand c )
	{
		if ( CheckFire( c ) is { } reason )
		{
			return CommandResult.Rejected( reason );
		}

		Launch( c.Seat, c.Targets );
		return CommandResult.Accepted;
	}

	/// <summary>Why the match would refuse this order right now, or null if it would take it. Changes nothing.</summary>
	public RejectReason? CheckOrder( GiveOrderCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingShot )
		{
			return RejectReason.WrongPhase;
		}

		if ( !IsSeat( c.Seat ) )
		{
			return RejectReason.InvalidSeat;
		}

		if ( c.Seat != CurrentSeat )
		{
			return RejectReason.NotYourTurn;
		}

		if ( !Settings.Rules.FleetOrders )
		{
			return RejectReason.OrdersDisabled;
		}

		var order = c.Order;
		if ( !FleetOrders.IsKnown( order.Kind ) || !Settings.Grid.Contains( order.Aim ) || order.Rotation is < 0 or > 3
			|| (order.Kind is not (OrderKind.RapidFire or OrderKind.Sonar) && order.Targets.Length > 0) )
		{
			return RejectReason.InvalidOrder;
		}

		if ( !OrdersUnlocked )
		{
			return RejectReason.OrdersLocked;
		}

		if ( _counterShots is not null )
		{
			return RejectReason.WrongPhase; // the battery comes first
		}

		if ( _orderGiven )
		{
			return RejectReason.OrderAlreadyGiven;
		}

		if ( !HasOrder( c.Seat, order.Kind ) )
		{
			return RejectReason.OrderNotAvailable;
		}

		if ( OrderCooldown( c.Seat, order.Kind ) > 0 )
		{
			return RejectReason.OrdersOnCooldown;
		}

		var ship = FleetOrders.ClassOf( order.Kind );
		var quarterFits = c.Jammer is { } jammer ? c.Quarter is null && CanJam( c.Seat, order.Kind, jammer ) : FleetOrders.RevealsQuarter( order.Kind ) ? AreaFollows( KnownArea( c.Seat, order.Kind ), c.Quarter ) : c.Quarter is null;
		if ( !quarterFits || c.Strength < 1 || c.Strength > Settings.Rules.FindClass( ship )!.Length )
		{
			return RejectReason.InvalidOrder;
		}

		var board = _boards[c.Seat];
		if ( order.Kind == OrderKind.RapidFire && CheckTargets( board, order.Targets, OrderPattern.RapidShots( c.Strength, board ) ) is { } reason )
		{
			return reason;
		}

		if ( order.Kind == OrderKind.Sonar )
		{
			return Sonar.IsValid( Settings.Grid, c.Strength, order.Targets ) ? null : RejectReason.InvalidOrder;
		}

		return OrderPattern.OpenCells( order, c.Strength, board ).Count == 0 ? RejectReason.OrderWithoutTarget : null;
	}

	private CommandResult DoGiveOrder( GiveOrderCommand c )
	{
		if ( CheckOrder( c ) is { } reason )
		{
			return CommandResult.Rejected( reason );
		}

		var order = c.Order;
		_orderGiven = true;
		_lastOrder = order.Kind;
		_order = c;
		_pause[c.Seat] = FleetOrders.PauseTurns;
		_cooldown[c.Seat, (int)order.Kind] = FleetOrders.CooldownOf( order.Kind );
		_cooldownCut[c.Seat] = false;
		_jammed = c.Jammer is not null;
		if ( c.Jammer is { } jammer )
		{
			_boards[1 - c.Seat].AddSite( jammer, EmplacementKind.JammingStation, Emplacements.ReloadOf( EmplacementKind.JammingStation ) );
		}

		_boards[1 - c.Seat].RevealShip( FleetOrders.ClassOf( order.Kind ) );
		if ( c.Quarter is { } quarter )
		{
			_boards[1 - c.Seat].RevealQuarter( FleetOrders.ClassOf( order.Kind ), quarter );
		}

		_orderCells = OrderPattern.CellsOn( order, c.Strength, _boards[c.Seat] );
		_events.Add( new OrderGiven( c.Seat, order, c.Strength, c.Quarter, _orderCells.ToArray(), c.Jammer ) );
		if ( HasEmplacements )
		{
			Step = BattleStep.AwaitingDefence;
		}
		else
		{
			CarryOut();
		}

		return CommandResult.Accepted;
	}

	private CommandResult DoDefend( DefendCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingDefence )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		if ( c.Seat != 1 - CurrentSeat )
		{
			return CommandResult.Rejected( RejectReason.WrongResolver );
		}

		// Recorded on a copy one by one, so two that contradict each other are refused too.
		var scratch = _boards[CurrentSeat].Clone();
		var left = _orderCells.Count;
		var listening = false;
		var answering = false;
		foreach ( var e in c.Acting )
		{
			if ( !scratch.SiteFits( e.Cell, e.Kind ) || !CanAct( e ) )
			{
				return CommandResult.Rejected( RejectReason.InconsistentResult );
			}

			scratch.AddSite( e.Cell, e.Kind );
			left = Math.Min( left, CellsLeft( e ) );
			listening |= e.Kind == EmplacementKind.ListeningPost;
			answering |= e.Kind == EmplacementKind.CoastalBattery;
		}

		if ( c.Acting.Length > 0 )
		{
			foreach ( var e in c.Acting )
			{
				_boards[CurrentSeat].AddSite( e.Cell, e.Kind, Emplacements.ReloadOf( e.Kind ) + 1 ); // the running turn counts down too
			}

			_orderCells.RemoveRange( left, _orderCells.Count - left );
			_events.Add( new EmplacementsActed( c.Seat, c.Acting, _orderCells.ToArray() ) );
		}

		_counterOwed = answering;
		if ( listening )
		{
			Step = BattleStep.AwaitingArea;
		}
		else
		{
			CarryOut();
		}

		return CommandResult.Accepted;
	}

	private CommandResult DoGiveAway( GiveAwayCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingArea )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		if ( c.Seat != CurrentSeat )
		{
			return CommandResult.Rejected( RejectReason.WrongResolver );
		}

		if ( !AreaFollows( KnownArea( c.Seat, _lastOrder ), c.Area ) )
		{
			return CommandResult.Rejected( RejectReason.InconsistentResult );
		}

		_boards[1 - c.Seat].RevealQuarter( FleetOrders.ClassOf( _lastOrder ), c.Area );
		_events.Add( new AreaGivenAway( c.Seat, _lastOrder, c.Area ) );
		CarryOut();
		return CommandResult.Accepted;
	}

	// What is left of the order happens: the scan looks, or the shots are on their way.
	private void CarryOut()
	{
		var board = _boards[CurrentSeat];
		var open = _orderCells.FindAll( board.CanShell );
		if ( _lastOrder == OrderKind.SpotterPlane )
		{
			if ( _orderCells.Count == 0 )
			{
				Step = BattleStep.AwaitingShot; // shot down: no count, the turn's shot is still to come
				return;
			}

			_scan.Clear();
			_scan.AddRange( open.FindAll( board.CanTarget ) );
			_scanLand.Clear();
			_scanLand.AddRange( open.FindAll( Settings.Grid.IsLand ) );
			Step = BattleStep.AwaitingScan;
			return;
		}

		if ( _lastOrder == OrderKind.Sonar )
		{
			Step = BattleStep.AwaitingSonar;
			return;
		}

		if ( _lastOrder == OrderKind.Bracket )
		{
			_bracket = new BracketRun( _order!.Order, _order.Strength );
			_pending.Clear();
			_pendingIndex = 0;
			Step = BattleStep.AwaitingResolution;
			FireBracketShell( board );
			return;
		}

		if ( open.Count == 0 )
		{
			BeginTurn( 1 - CurrentSeat, TurnCause.Alternate ); // stopped before it reached anything new
			return;
		}

		Launch( CurrentSeat, open );
		_torpedoRunning = _lastOrder == OrderKind.Torpedo;
	}

	// Every shell of a bracket is only on its way once the one before was answered.
	private void FireBracketShell( TargetBoard board )
	{
		if ( _bracket!.Next( board ) is { } c )
		{
			_pending.Add( c );
			_events.Add( new ShotFired( CurrentSeat, c, _pending.Count - 1, _pending.Count - 1 + _bracket.ShellsLeft ) );
		}
	}

	private int CellsLeft( Emplacement e ) => Emplacements.CellsLeft( e.Kind, e.Cell, _lastOrder, _orderCells, Settings.Grid );

	// Public facts only: intact, loaded, and the order gives it something to do.
	private bool CanAct( Emplacement e )
	{
		var board = _boards[CurrentSeat];
		if ( !board.CanShell( e.Cell ) || board.SiteAt( e.Cell ) is { IsReady: false } )
		{
			return false;
		}

		return e.Kind switch
		{
			EmplacementKind.ListeningPost => KnownArea( CurrentSeat, _lastOrder ) is not { } area || Quarters.LevelOf( area ) < Quarters.MaxLevel,
			EmplacementKind.CoastalBattery => _lastOrder is OrderKind.Broadside or OrderKind.Bracket && !_jammed && _orderCells.Exists( c => Emplacements.InCoastalRange( e.Cell, c ) )
				&& PickCounterTargets( 1 - CurrentSeat, TurnNumber ) is not null,
			_ => CellsLeft( e ) < _orderCells.Count,
		};
	}

	// Public facts only, like CanAct: the station stands, is loaded and fits what the enemy knows, and the order would name an area it hasn't named yet.
	private bool CanJam( int seat, OrderKind kind, Coord cell )
	{
		var board = _boards[1 - seat];
		return FleetOrders.RevealsQuarter( kind ) && board.SiteFits( cell, EmplacementKind.JammingStation ) && board.SiteAt( cell ) is not { IsReady: false }
			&& (KnownArea( seat, kind ) is not { } area || Quarters.LevelOf( area ) < Quarters.MaxLevel);
	}

	// Random cells of open water in the area the ship of the other seat's last order gave away, those not known to be empty first. Null if none is left.
	// They come from the seed and public facts alone, so online both sides find the same ones.
	private Coord[]? PickCounterTargets( int seat, int turn )
	{
		if ( KnownArea( 1 - seat, _lastOrder ) is not { } area )
		{
			return null;
		}

		var open = new List<Coord>();
		foreach ( var c in Settings.Grid.WaterCells )
		{
			if ( Quarters.Contains( area, c, Settings.Grid ) && _boards[seat].CanTarget( c ) )
			{
				open.Add( c );
			}
		}

		var rng = new DeterministicRng( Settings.Seed, CounterStream + (ulong)turn );
		var picks = new List<Coord>();
		while ( picks.Count < Emplacements.CoastalShots && open.Count > 0 )
		{
			var worth = open.FindAll( c => _boards[seat].SpottedAt( c ) != SpottedState.Empty );
			var from = worth.Count > 0 ? worth : open;
			var pick = from[rng.NextInt( from.Count )];
			picks.Add( pick );
			open.Remove( pick );
		}

		return picks.Count == 0 ? null : picks.ToArray();
	}

	private CommandResult DoResolveScan( ResolveScanCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingScan )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		if ( c.Seat != 1 - CurrentSeat )
		{
			return CommandResult.Rejected( RejectReason.WrongResolver );
		}

		var board = _boards[CurrentSeat];
		var afloatCells = Settings.Rules.TotalShipCells - board.Count( CellState.Hit ) - board.Count( CellState.Sunk );
		if ( c.Count < 0 || c.Count > Math.Min( _scan.Count, afloatCells + (board.HulkPossible ? 1 : 0) ) )
		{
			return CommandResult.Rejected( RejectReason.InconsistentResult );
		}

		var sites = c.Sites ?? Array.Empty<Coord>();
		if ( !SitesFit( board, sites ) )
		{
			return CommandResult.Rejected( RejectReason.InconsistentResult );
		}

		foreach ( var s in sites )
		{
			board.AddSite( s, null );
		}

		var area = new SpottedArea( _scan.ToArray(), c.Count );
		if ( _scan.Count > 0 )
		{
			board.AddSpotted( area );
		}

		_scan.Clear();
		_scanLand.Clear();
		Step = BattleStep.AwaitingShot;
		_events.Add( new ScanResolved( CurrentSeat, c.Seat, area, sites ) );
		return CommandResult.Accepted;
	}

	private CommandResult DoResolveSonar( ResolveSonarCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingSonar )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		if ( c.Seat != 1 - CurrentSeat )
		{
			return CommandResult.Rejected( RejectReason.WrongResolver );
		}

		var board = _boards[CurrentSeat];
		if ( c.Distances.Length != _orderCells.Count )
		{
			return CommandResult.Rejected( RejectReason.InconsistentResult );
		}

		for ( var i = 0; i < c.Distances.Length; i++ )
		{
			var d = c.Distances[i];
			if ( d < -1 || d > SonarRange || (d >= 0 && Sonar.Ring( board, _orderCells[i], d ).Count == 0) )
			{
				return CommandResult.Rejected( RejectReason.InconsistentResult );
			}
		}

		var echoes = new SonarEcho[c.Distances.Length];
		for ( var i = 0; i < echoes.Length; i++ )
		{
			echoes[i] = board.AddEcho( _orderCells[i], c.Distances[i] < 0 ? null : c.Distances[i], SonarRange );
		}

		_events.Add( new SonarResolved( CurrentSeat, c.Seat, echoes ) );
		BeginTurn( 1 - CurrentSeat, TurnCause.Alternate );
		return CommandResult.Accepted;
	}

	// Only scanned land, nothing that contradicts what is known, and no known emplacement left out.
	private bool SitesFit( TargetBoard board, Coord[] sites )
	{
		var scratch = board.Clone();
		foreach ( var s in sites )
		{
			if ( !_scanLand.Contains( s ) || !scratch.SiteFits( s, null ) )
			{
				return false;
			}

			scratch.AddSite( s, null );
		}

		foreach ( var known in board.Sites )
		{
			if ( _scanLand.Contains( known.Cell ) && Array.IndexOf( sites, known.Cell ) < 0 )
			{
				return false;
			}
		}

		return true;
	}

	private RejectReason? CheckTargets( TargetBoard board, Coord[] targets, int required )
	{
		if ( targets.Length != required )
		{
			return RejectReason.WrongShotCount;
		}

		for ( var i = 0; i < targets.Length; i++ )
		{
			var t = targets[i];
			if ( !Settings.Grid.Contains( t ) )
			{
				return RejectReason.OutOfGrid;
			}

			switch ( board.StateAt( t ) )
			{
				case CellState.Land when !board.HasEmplacements:
					return RejectReason.OnLand;
				case CellState.Land when board.CanShell( t ):
					break;
				case CellState.Unknown:
					break;
				default:
					return RejectReason.AlreadyShot;
			}

			for ( var j = 0; j < i; j++ )
			{
				if ( targets[j] == t )
				{
					return RejectReason.DuplicateTarget;
				}
			}
		}

		return null;
	}

	private void Launch( int seat, IReadOnlyList<Coord> targets )
	{
		_pending.Clear();
		_pending.AddRange( targets );
		_pendingIndex = 0;
		Step = BattleStep.AwaitingResolution;
		for ( var i = 0; i < targets.Count; i++ )
		{
			_events.Add( new ShotFired( seat, targets[i], i, targets.Count ) );
		}
	}

	private CommandResult DoResolve( ResolveCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingResolution )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		var attacker = CurrentSeat;
		var defender = 1 - attacker;
		if ( c.Seat != defender )
		{
			return CommandResult.Rejected( RejectReason.WrongResolver );
		}

		if ( c.Target != _pending[_pendingIndex] )
		{
			return CommandResult.Rejected( RejectReason.WrongTarget );
		}

		var board = _boards[attacker];
		var check = CheckResult( board, c, _afloat[defender], out var newAfloat );
		if ( check is { } reason )
		{
			return CommandResult.Rejected( reason );
		}

		board.Apply( c.Target, c.Result );
		_afloat[defender] = newAfloat;
		_events.Add( new ShotResolved( attacker, defender, c.Target, c.Result, newAfloat ) );
		if ( c.Result.Outcome == ShotOutcome.Sunk && c.Result.SunkClass is { } sunk )
		{
			_events.Add( new ShipSunk( attacker, defender, sunk, c.Result.SunkPlacement ) );
		}

		_mineHit |= c.Result.Outcome == ShotOutcome.Mine && _counterShots is null; // nobody aimed the battery
		if ( c.Result.Outcome is ShotOutcome.Hit or ShotOutcome.Sunk && !_cooldownCut[defender] )
		{
			CountDown( defender );
			_cooldownCut[defender] = true;
		}

		if ( c.Result.Outcome == ShotOutcome.Sunk )
		{
			foreach ( var kind in FleetOrders.All )
			{
				_cooldown[defender, (int)kind] = 0;
			}
		}

		_pendingIndex++;
		if ( _torpedoRunning && c.Result.Outcome != ShotOutcome.Miss )
		{
			_pendingIndex = _pending.Count; // the torpedo went off; the rest of its run never happens
		}

		if ( _bracket is not null && newAfloat > 0 )
		{
			_bracket.Landed( c.Result );
			FireBracketShell( board );
		}

		if ( newAfloat == 0 )
		{
			Finish( attacker, FinishReason.FleetDestroyed );
		}
		else if ( _pendingIndex < _pending.Count )
		{
			return CommandResult.Accepted; // the next shell of the volley
		}
		else if ( _counterShots is not null )
		{
			BeginTurn( attacker, TurnCause.ExtraShot ); // now the turn proper
		}
		else
		{
			var extra = Settings.Rules.ExtraShotOnHit && Settings.Rules.ShotPolicy.Kind == ShotPolicyKind.One && c.Result.Outcome is not (ShotOutcome.Miss or ShotOutcome.Mine);
			BeginTurn( extra ? attacker : defender, extra ? TurnCause.ExtraShot : TurnCause.Alternate );
		}

		return CommandResult.Accepted;
	}

	private CommandResult DoForfeit( ForfeitCommand c )
	{
		if ( Phase is MatchPhase.Setup or MatchPhase.Finished )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		Finish( 1 - c.Seat, FinishReason.Forfeit );
		return CommandResult.Accepted;
	}

	private CommandResult DoTimeOut( TimeOutCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingShot )
		{
			return CommandResult.Rejected( RejectReason.WrongPhase );
		}

		if ( !IsSeat( c.Seat ) )
		{
			return CommandResult.Rejected( RejectReason.InvalidSeat );
		}

		if ( c.Seat != CurrentSeat )
		{
			return CommandResult.Rejected( RejectReason.NotYourTurn );
		}

		if ( Settings.Rules.TurnTimerSeconds is null )
		{
			return CommandResult.Rejected( RejectReason.TimerDisabled );
		}

		BeginTurn( 1 - c.Seat, TurnCause.Timeout );
		return CommandResult.Accepted;
	}

	/// <summary>Why the match would refuse this test tool right now, or null if it would take it. Changes nothing.</summary>
	public RejectReason? CheckAdmin( AdminCommand c )
	{
		if ( Phase != MatchPhase.Battle || Step != BattleStep.AwaitingShot || _counterShots is not null )
		{
			return RejectReason.WrongPhase;
		}

		if ( !IsSeat( c.Seat ) )
		{
			return RejectReason.InvalidSeat;
		}

		var board = _boards[1 - c.Seat];
		var cells = c.Cells ?? Array.Empty<Coord>();
		switch ( c.Action )
		{
			case AdminAction.ReadyOrders:
			case AdminAction.ResetSide:
			case AdminAction.ShowFleet:
			case AdminAction.Defeat:
				return null;
			case AdminAction.PassTurn:
				return c.Seat == CurrentSeat ? null : RejectReason.NotYourTurn;
			case AdminAction.ForgetArea:
				return c.Ship is null ? RejectReason.InconsistentResult : null;
			case AdminAction.Repair:
				var known = c.Ship is null || Settings.Rules.RevealOnSunk == RevealOnSunk.Nothing || Contains( board.SunkClasses, c.Ship.Value );
				return cells.Length > 0 && known && c.ShipsAfloat == _afloat[c.Seat] + (c.Ship is null ? 0 : 1) && c.ShipsAfloat <= Settings.Rules.ShipCount
					&& Array.TrueForAll( cells, x => Settings.Grid.Contains( x ) && board.StateAt( x ) is CellState.Hit or CellState.Sunk )
					? null
					: RejectReason.InconsistentResult;
			case AdminAction.Shell when c.Result is not null && cells.Length == 1 && board.CanShell( cells[0] ):
				return CheckResult( board, new ResolveCommand( c.Seat, cells[0], c.Result, c.ShipsAfloat ), _afloat[c.Seat], out _ );
			default:
				return RejectReason.InconsistentResult;
		}
	}

	private CommandResult DoAdmin( AdminCommand c )
	{
		if ( CheckAdmin( c ) is { } reason )
		{
			return CommandResult.Rejected( reason );
		}

		ToolsUsed = true;
		_events.Add( new AdminActed( c ) );
		var board = _boards[1 - c.Seat];
		switch ( c.Action )
		{
			case AdminAction.ReadyOrders:
				_ordersOpened = true;
				ReadyOrders( c.Seat );
				break;
			case AdminAction.PassTurn:
				BeginTurn( 1 - c.Seat, TurnCause.Alternate );
				break;
			case AdminAction.ResetSide:
				_boards[1 - c.Seat] = new TargetBoard( Settings.Grid, Settings.Rules );
				_afloat[c.Seat] = Settings.Rules.ShipCount;
				ReadyOrders( c.Seat );
				break;
			case AdminAction.Repair:
				board.Repair( c.Cells!, c.Ship );
				_afloat[c.Seat] = c.ShipsAfloat;
				break;
			case AdminAction.Shell:
				board.Apply( c.Cells![0], c.Result! );
				_afloat[c.Seat] = c.ShipsAfloat;
				if ( c.ShipsAfloat == 0 )
				{
					Finish( 1 - c.Seat, FinishReason.FleetDestroyed );
				}

				break;
			case AdminAction.ForgetArea:
				board.ForgetQuarter( c.Ship!.Value );
				break;
			case AdminAction.Defeat:
				Finish( 1 - c.Seat, FinishReason.Forfeit );
				break;
		}

		return CommandResult.Accepted;
	}

	private void ReadyOrders( int seat )
	{
		foreach ( var kind in FleetOrders.All )
		{
			_cooldown[seat, (int)kind] = 0;
		}

		_pause[seat] = 0;
		_cooldownCut[seat] = false;
		_boards[1 - seat].ReadySites();
		_orderGiven &= seat != CurrentSeat;
	}

	private static bool Contains( IReadOnlyList<ShipClassId> ids, ShipClassId id )
	{
		foreach ( var x in ids )
		{
			if ( x == id )
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Checks a result against the public board and the reveal mode; computes the defender's ships afloat afterwards.</summary>
	private RejectReason? CheckResult( TargetBoard board, ResolveCommand c, int afloatBefore, out int afloatAfter )
	{
		var rules = Settings.Rules;
		var r = c.Result;
		var sinks = r.Outcome == ShotOutcome.Sunk;
		afloatAfter = afloatBefore;

		// On land there is an emplacement or nothing; one that is known to be there can't be missed.
		var fits = Settings.Grid.IsLand( c.Target )
			? r.Outcome switch
			{
				ShotOutcome.Miss => board.SiteAt( c.Target ) is null,
				ShotOutcome.Destroyed => board.SiteFits( c.Target, r.Emplacement ),
				_ => false,
			}
			: r.Outcome switch
			{
				ShotOutcome.Mine => board.SiteFits( c.Target, EmplacementKind.Mine ),
				ShotOutcome.Destroyed => board.SiteFits( c.Target, r.Emplacement ) && r.Emplacement == EmplacementKind.DecoyHulk,
				_ => true,
			};
		if ( !fits )
		{
			return RejectReason.InconsistentResult;
		}

		if ( rules.RevealOnSunk == RevealOnSunk.Nothing )
		{
			if ( sinks )
			{
				return RejectReason.InconsistentResult;
			}

			if ( c.ShipsAfloat is not { } claimed )
			{
				return RejectReason.MissingShipsAfloat;
			}

			var minAfter = r.Outcome == ShotOutcome.Hit ? afloatBefore - 1 : afloatBefore;
			if ( claimed < Math.Max( 0, minAfter ) || claimed > afloatBefore )
			{
				return RejectReason.InconsistentResult;
			}

			afloatAfter = claimed;
			return null;
		}

		if ( sinks )
		{
			if ( r.SunkClass is not { } id || rules.FindClass( id ) is not { } def )
			{
				return RejectReason.InconsistentResult;
			}

			if ( !board.MayHaveAfloat( id ) )
			{
				return RejectReason.InconsistentResult;
			}

			if ( rules.RevealOnSunk == RevealOnSunk.ClassOnly )
			{
				if ( r.SunkPlacement is not null )
				{
					return RejectReason.InconsistentResult;
				}
			}
			else if ( !PlacementFitsBoard( board, c.Target, r.SunkPlacement, def ) )
			{
				return RejectReason.InconsistentResult;
			}

			afloatAfter = afloatBefore - 1;
		}

		if ( c.ShipsAfloat is { } given && given != afloatAfter )
		{
			return RejectReason.InconsistentResult;
		}

		return null;
	}

	/// <summary>A revealed placement must be the class, cover the shot and otherwise only recorded (unresolved) hits.</summary>
	private bool PlacementFitsBoard( TargetBoard board, Coord shot, ShipPlacement? p, ShipClassDef def )
	{
		if ( p is null || p.ClassId != def.Id || p.Length != def.Length || !p.Covers( shot ) )
		{
			return false;
		}

		foreach ( var cell in p.Cells )
		{
			if ( !Settings.Grid.IsWater( cell ) )
			{
				return false;
			}

			if ( cell != shot && board.StateAt( cell ) != CellState.Hit )
			{
				return false;
			}
		}

		return true;
	}

	private static bool HasHit( TargetBoard board )
	{
		foreach ( var s in board.Sites )
		{
			if ( s.Destroyed && s.Kind != EmplacementKind.DecoyHulk ) // scrap counts as a miss
			{
				return true;
			}
		}

		return board.Count( CellState.Hit ) + board.Count( CellState.Sunk ) > 0;
	}

	// What a ship's earlier orders gave away about it, as the opponent's board has it.
	private int? KnownArea( int seat, OrderKind kind ) => _boards[1 - seat].QuarterOf( FleetOrders.ClassOf( kind ) );

	// The next area is one level finer and lies in the known one; at the finest level it stays the same.
	private static bool AreaFollows( int? known, int? next )
	{
		if ( next is not { } area || area < 0 || area >= Quarters.Count || Quarters.LevelOf( area ) != Quarters.NextLevel( known ) )
		{
			return false;
		}

		return known is not { } before || (Quarters.LevelOf( before ) == Quarters.MaxLevel ? area == before : Quarters.Parent( area ) == before);
	}

	private int RequiredShots( int seat ) => Settings.Rules.ShotPolicy.ShotsFor( _afloat[seat] );

	private void CountDown( int seat, OrderKind? except = null )
	{
		foreach ( var kind in FleetOrders.All )
		{
			if ( kind != except && _cooldown[seat, (int)kind] > 0 )
			{
				_cooldown[seat, (int)kind]--;
			}
		}
	}

	private void BeginTurn( int seat, TurnCause cause )
	{
		// A coastal battery only opens a turn: nothing counts down for it.
		var opened = _counterShots is not null && seat == CurrentSeat;
		if ( CurrentSeat >= 0 && !opened )
		{
			_cooldownCut[CurrentSeat] = false;
			_boards[CurrentSeat].CountDownReload();
			CountDown( CurrentSeat, _orderGiven ? _lastOrder : null );
			if ( !_orderGiven && _pause[CurrentSeat] > 0 )
			{
				_pause[CurrentSeat]--;
			}

			// After the countdown, so the turn that hit the mine doesn't use up part of the delay.
			if ( _mineHit )
			{
				foreach ( var kind in FleetOrders.All )
				{
					_cooldown[CurrentSeat, (int)kind] = OrderCooldown( CurrentSeat, kind ) + Emplacements.MineDelay;
				}
			}
		}

		_counterShots = _counterOwed && seat != CurrentSeat ? PickCounterTargets( seat, TurnNumber + 1 ) : null;
		_counterOwed = false;
		CurrentSeat = seat;
		Step = BattleStep.AwaitingShot;
		TurnNumber++;
		_orderGiven = false;
		_torpedoRunning = false;
		_bracket = null;
		_mineHit = false;
		_pending.Clear();
		_pendingIndex = 0;
		_events.Add( new TurnStarted( seat, ShotsRequired, TurnNumber, _counterShots is not null ? TurnCause.CounterShot : cause ) );
	}

	private void Finish( int winner, FinishReason reason )
	{
		Winner = winner;
		Reason = reason;
		Step = BattleStep.None;
		CurrentSeat = -1;
		_pending.Clear();
		_pendingIndex = 0;
		SetPhase( MatchPhase.Finished );
		_events.Add( new MatchFinished( winner, reason ) );
	}

	private void SetPhase( MatchPhase to )
	{
		var from = Phase;
		Phase = to;
		_events.Add( new PhaseChanged( from, to ) );
	}

	private static bool IsSeat( int seat ) => seat is 0 or 1;

	private static int CheckSeat( int seat )
	{
		if ( !IsSeat( seat ) )
		{
			throw new ArgumentOutOfRangeException( nameof( seat ), "seat must be 0 or 1" );
		}

		return seat;
	}
}
