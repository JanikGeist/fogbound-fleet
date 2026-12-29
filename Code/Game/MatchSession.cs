#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using CoreMatch = Schiffe.Core.Match.Match;

namespace Schiffe.Game;

/// <summary>How the AI plays while the player tests something (ADR-0057).</summary>
public enum AiBehaviour
{
	/// <summary>As always.</summary>
	Normal = 0,

	/// <summary>It shoots, but never at anything of the player, and gives no orders.</summary>
	Misses = 1,

	/// <summary>It passes every turn.</summary>
	Passes = 2,
}

/// <summary>
/// One match vs AI, without the engine: the Core <see cref="CoreMatch"/>, one <see cref="LocalFleetKeeper"/> per
/// seat and one <see cref="ITurnSeat"/> per seat (architecture §4.2–4.3). It is ticked by the
/// <c>MatchDirector</c> component with the frame time and whether the presentation is idle: a new turn (and the AI's
/// think time) only starts once the previous shots were presented, but the rules never wait for visuals: a volley is
/// fired and answered in the same call and its events go out at once.
/// Seat 0 is the local player, seat 1 the AI.
/// </summary>
public sealed class MatchSession : IMatchSession
{
	/// <summary>The local player's seat.</summary>
	public const int HumanSeat = 0;

	/// <summary>The AI's seat.</summary>
	public const int AiSeat = 1;

	// Independent rng streams of the match seed, so changing one consumer never shifts another.
	private const ulong StreamAiPlacement = 11;
	private const ulong StreamHumanPlacement = 12;
	private const ulong StreamAiEmplacements = 13;
	private const ulong StreamHumanEmplacements = 14;
	private const ulong StreamAiShips = 15;
	private const ulong StreamHumanShips = 16;
	private const ulong StreamSeat0Choice = 21;
	private const ulong StreamSeat0Think = 22;
	private const ulong StreamSeat1Choice = 31;
	private const ulong StreamSeat1Think = 32;
	private const ulong StreamTutorial = 41;
	private const ulong StreamTestAi = 51;

	private readonly LocalFleetKeeper?[] _keepers = new LocalFleetKeeper?[2];
	private readonly ITurnSeat[] _seats = new ITurnSeat[2];
	private readonly List<ShipPlacement>[] _revealed = { new(), new() };
	private readonly List<ShotResolved> _lastVolley = new();
	private readonly int[] _shots = new int[2];
	private readonly DeterministicRng _humanPlacementRng;
	private readonly DeterministicRng _humanEmplacementRng;
	private OrderKind[]? _orders;
	private bool _turnBegun;
	private bool _presentationIdle = true;
	private DeterministicRng? _testRng;
	private bool _tested;
	private AiBehaviour _aiBehaviour;

	/// <summary>Creates the match, places the AI fleet and a random fleet for the player (placement phase).</summary>
	public MatchSession( ResolvedMatchSetup settings )
	{
		Settings = settings;
		var seed = settings.Core.Seed;
		Match = new CoreMatch( settings.Core );
		Execute( Match.Start() );

		Tutorial = settings.Source.Tutorial ? new TutorialGuide( settings.Grid ) : null;
		var aiFleet = Tutorial is not null ? new Fleet( TutorialGuide.EnemyShips ) : null;
		if ( aiFleet is null && !AiPlacement.TryPlace( settings.Grid, settings.Rules, AiPlacement.ChooseShips( settings.Rules, settings.Source.Difficulty, new DeterministicRng( seed, StreamAiShips ) ),
			new DeterministicRng( seed, StreamAiPlacement ), out aiFleet ) )
		{
			throw new InvalidOperationException( $"no fleet fits rules '{settings.Rules.Id}' on map '{settings.Source.MapId}'" );
		}

		_keepers[AiSeat] = new LocalFleetKeeper( settings.Grid, settings.Rules, aiFleet,
			Tutorial is not null ? TutorialGuide.EnemyEmplacements : AiEmplacements.Place( settings.Grid, settings.Rules, c => aiFleet.ShipIndexAt( c ) >= 0, new DeterministicRng( seed, StreamAiEmplacements ) ) );
		_seats[AiSeat] = new AiController( AiFactory.Create( settings.Source.Difficulty ),
			new DeterministicRng( seed, StreamSeat1Choice ), new DeterministicRng( seed, StreamSeat1Think ) );
		if ( Tutorial is not null )
		{
			_seats[AiSeat] = new TutorialOpponent( _seats[AiSeat], Tutorial, IsTakenByPlayer, new DeterministicRng( seed, StreamTutorial ) );
		}

		Execute( Match.CommitFleet( AiSeat, aiFleet.Count ) );

		_seats[HumanSeat] = settings.Source.AutoPlayHuman is { } auto
			? new AiController( AiFactory.Create( auto ), new DeterministicRng( seed, StreamSeat0Choice ), new DeterministicRng( seed, StreamSeat0Think ) )
			: new LocalHumanController();

		_humanPlacementRng = new DeterministicRng( seed, StreamHumanPlacement );
		var ships = settings.Source.AutoPlayHuman is { } player ? AiPlacement.ChooseShips( settings.Rules, player, new DeterministicRng( seed, StreamHumanShips ) )
			: settings.Rules.FleetOf( (settings.Source.Ships ?? "").Split( ',' ) );
		Placement = new FleetPlacement( settings.Grid, settings.Rules, ships );
		Placement.Randomize( _humanPlacementRng );
		_humanEmplacementRng = new DeterministicRng( seed, StreamHumanEmplacements );
		Emplacements = new EmplacementPlacement( settings.Grid, Match.HasEmplacements, Placement.HasShip, Tutorial is null ? null : TutorialGuide.Choices );
		Placement.Changed += Emplacements.ClearCovered;
		Emplacements.Randomize( _humanEmplacementRng );

		if ( settings.Source.AutoPlayHuman is not null )
		{
			Ready();
		}
	}

	/// <summary>Raised for every match event, in order, right after the command that caused it.</summary>
	public event Action<MatchEvent>? EventRaised;

	/// <summary>Settings of this match.</summary>
	public ResolvedMatchSetup Settings { get; }

	/// <summary>The Core match (read-only use: phase, turn, boards).</summary>
	public CoreMatch Match { get; }

	/// <summary>The rules.</summary>
	public RuleSet Rules => Settings.Rules;

	/// <summary>The map.</summary>
	public GridShape Grid => Settings.Grid;

	/// <summary>The player's fleet during placement (the placement UI edits it).</summary>
	public FleetPlacement Placement { get; }

	/// <inheritdoc />
	public EmplacementPlacement Emplacements { get; }

	/// <inheritdoc />
	public IReadOnlyList<Emplacement> FinalEnemyEmplacements => Phase == MatchPhase.Finished ? _keepers[AiSeat]!.Emplacements : Array.Empty<Emplacement>();

	/// <summary>The local human seat controller, or null when seat 0 is played by an AI (smoke match).</summary>
	public LocalHumanController? Human => _seats[HumanSeat] as LocalHumanController;

	/// <summary>The lessons of the tutorial match, or null in every other one.</summary>
	public TutorialGuide? Tutorial { get; }

	/// <summary>Current phase.</summary>
	public MatchPhase Phase => Match.Phase;

	/// <summary>Whose turn it is, or -1.</summary>
	public int CurrentSeat => Match.CurrentSeat;

	/// <summary>Commands the match refused. A correct driver never causes one; the smoke test requires 0.</summary>
	public int RejectedCommands { get; private set; }

	/// <summary>The last refusal, for diagnostics.</summary>
	public RejectReason? LastRejection { get; private set; }

	/// <inheritdoc />
	public int LocalSeat => HumanSeat;

	/// <inheritdoc />
	public bool IsAwaitingShot => Match.Step == BattleStep.AwaitingShot;

	/// <inheritdoc />
	public FinishReason? Reason => Match.Reason;

	/// <inheritdoc />
	public MatchRecord ToRecord() => Match.ToRecord();

	/// <inheritdoc />
	public OnlineMatchSession? Online => null;

	/// <summary>Turns played (the match's turn number).</summary>
	public int Turns => Match.TurnNumber;

	/// <summary>Shots fired by a seat.</summary>
	public int ShotsBy( int seat ) => _shots[seat];

	/// <summary>The winner's seat, or -1.</summary>
	public int Winner => Match.Winner;

	/// <summary>Results of the most recent volley, in firing order.</summary>
	public IReadOnlyList<ShotResolved> LastVolley => _lastVolley;

	/// <summary>
	/// True while the local player may pick targets: their turn, and the previous shots have been presented.
	/// </summary>
	public bool IsInputUnlocked => Human is { IsPicking: true } && _presentationIdle;

	/// <summary>
	/// What <paramref name="attacker"/> publicly knows about the other side. A copy; cheap enough per change, don't
	/// call it every frame.
	/// </summary>
	public TargetBoard BoardOf( int attacker ) => Match.TargetBoardOf( attacker );

	/// <summary>Ships of the other side that <paramref name="attacker"/> has seen sink (revealed placements).</summary>
	public IReadOnlyList<ShipPlacement> RevealedTo( int attacker ) => _revealed[attacker];

	/// <summary>The player's own ships: the placement while placing, the locked fleet afterwards.</summary>
	public IReadOnlyList<ShipPlacement> OwnShips => _keepers[HumanSeat]?.Fleet.Ships ?? Placement.Placed;

	/// <summary>True if own ship <paramref name="index"/> (in <see cref="OwnShips"/> order) is sunk.</summary>
	public bool IsOwnShipSunk( int index ) => _keepers[HumanSeat]?.IsSunk( index ) ?? false;

	/// <summary>
	/// The AI's whole fleet, only once the match is finished (the end-of-match reveal, GDD §6.3). Null before.
	/// </summary>
	public IReadOnlyList<ShipPlacement>? FinalEnemyFleet => Phase == MatchPhase.Finished ? _keepers[AiSeat]!.Fleet.Ships : null;

	/// <summary>True if enemy ship <paramref name="index"/> of <see cref="FinalEnemyFleet"/> is sunk.</summary>
	public bool IsEnemyShipSunk( int index ) => _keepers[AiSeat]!.IsSunk( index );

	/// <summary>Replaces the player's placement with a new random fleet and new emplacements (placement phase only).</summary>
	public bool RandomizePlacement()
	{
		if ( Phase != MatchPhase.Placement || _keepers[HumanSeat] is not null || !Placement.Randomize( _humanPlacementRng ) )
		{
			return false;
		}

		Emplacements.Randomize( _humanEmplacementRng );
		return true;
	}

	/// <summary>
	/// Locks the player's fleet: commits it, tosses the coin (from the seed) and starts the battle. False if the
	/// placement is incomplete or illegal, or it's not the placement phase.
	/// </summary>
	public bool Ready()
	{
		if ( Phase != MatchPhase.Placement || _keepers[HumanSeat] is not null )
		{
			return false;
		}

		var fleet = Placement.ToFleet();
		if ( fleet is null || !Emplacements.IsComplete )
		{
			return false;
		}

		_keepers[HumanSeat] = new LocalFleetKeeper( Grid, Rules, fleet, new List<Emplacement>( Emplacements.Placed ) );
		Execute( Match.CommitFleet( HumanSeat, fleet.Count ) );
		if ( Tutorial is not null )
		{
			Execute( Match.SetStartingSeat( HumanSeat ) ); // the first lesson is the player's shot
			Tutorial.BattleStarted();
		}
		else
		{
			Execute( Match.TossCoin() );
		}

		return true;
	}

	/// <summary>
	/// The player picks a target on the enemy board. With one shot per turn this fires at once; in a salvo it fires
	/// when the volley is full. False if input is locked or the cell can't be targeted.
	/// </summary>
	public bool RequestFire( Coord cell )
	{
		if ( !IsInputUnlocked || Tutorial?.Allows( cell ) == false || !Human!.Request( cell ) )
		{
			return false;
		}

		Tutorial?.Moved();

		TryPlayTurn( 0f );
		return true;
	}

	/// <inheritdoc />
	public IReadOnlyList<OrderSlot> Orders => _keepers[HumanSeat] is { } keeper ? OrderSlot.For( Match, HumanSeat, keeper.StrengthOf, _orders ??= FleetOrders.Of( keeper.Fleet ) ) : Array.Empty<OrderSlot>();

	/// <inheritdoc />
	public bool RequestOrder( FleetOrder order )
	{
		if ( !IsInputUnlocked || Tutorial?.Allows( order ) == false || Match.CheckOrder( Match.OrderCommand( HumanSeat, order, _keepers[HumanSeat]! ) ) is not null || !Human!.Request( order ) )
		{
			return false;
		}

		Tutorial?.Moved();

		TryPlayTurn( 0f );
		return true;
	}

	/// <summary>Takes back a salvo pick that hasn't been fired yet.</summary>
	public bool CancelPick( Coord cell ) => IsInputUnlocked && Human!.Unrequest( cell );

	/// <summary>The player gives up.</summary>
	public void Forfeit() => Execute( Match.Forfeit( HumanSeat ) );

	/// <summary>
	/// Advances the match by <paramref name="dt"/> seconds. <paramref name="presentationIdle"/> is false while shots
	/// are still being shown; the next turn (and the AI's think time) waits for it.
	/// </summary>
	public void Tick( float dt, bool presentationIdle )
	{
		_presentationIdle = presentationIdle;
		TryPlayTurn( dt );
		if ( IsInputUnlocked )
		{
			Tutorial?.InputReady();
		}
	}

	// ------------------------------------------------------------------ test tools (ADR-0057)

	/// <inheritdoc />
	public bool ToolsUsed => _tested || Match.ToolsUsed;

	/// <inheritdoc />
	public bool CanUseTools => Tutorial is null && Phase == MatchPhase.Battle && IsAwaitingShot && Match.CounterTargets is null && _presentationIdle;

	/// <summary>Test tool: how the AI plays from now on.</summary>
	public AiBehaviour AiBehaviour
	{
		get => _aiBehaviour;
		set
		{
			_tested |= value != _aiBehaviour;
			_aiBehaviour = value;
		}
	}

	/// <summary>Test tool: the AI's fleet and emplacements while the match runs.</summary>
	public (IReadOnlyList<ShipPlacement> Ships, IReadOnlyList<Emplacement> Emplacements) LookAtEnemy()
	{
		_tested = true;
		return (_keepers[AiSeat]!.Fleet.Ships, _keepers[AiSeat]!.Emplacements);
	}

	(IReadOnlyList<ShipPlacement> Ships, IReadOnlyList<Emplacement> Emplacements)? IMatchSession.LookAtEnemy() => LookAtEnemy();

	/// <inheritdoc />
	public bool UseTool( AdminAction action, int seat, Coord? cell = null )
		=> CanUseTools && AdminTools.Plan( Match, action, seat, _keepers[seat], cell ) is { } command && Apply( command );

	/// <summary>Test tool: whether <see cref="MoveEnemyShip"/> would work.</summary>
	public bool CanMoveEnemyShip( int index, Coord origin, Orientation orientation ) => CanUseTools && _keepers[AiSeat]!.Copy().TryMove( index, origin, orientation );

	/// <summary>Test tool: moves a ship of the AI that was not hit yet. False if it can't lie there.</summary>
	public bool MoveEnemyShip( int index, Coord origin, Orientation orientation )
	{
		if ( !CanUseTools || !_keepers[AiSeat]!.TryMove( index, origin, orientation ) )
		{
			return false;
		}

		return Apply( new AdminCommand( AiSeat, AdminAction.ForgetArea, Ship: _keepers[AiSeat]!.Fleet[index].ClassId ) );
	}

	/// <summary>Test tool: ends the match with <paramref name="winner"/>.</summary>
	public bool EndNow( int winner ) => UseTool( AdminAction.Defeat, 1 - winner );

	private bool Apply( AdminCommand command )
	{
		if ( Match.CheckAdmin( command ) is not null )
		{
			return false;
		}

		_keepers[command.Seat]!.Follow( command );
		_turnBegun = false; // whoever's turn it is decides again, from the changed boards
		Human?.Stop();
		return Execute( Match.Execute( command ) );
	}

	// As many random cells of open water without anything of the player as the turn has shots; null if there are too few.
	private Coord[]? HarmlessTargets()
	{
		var board = Match.TargetBoardOf( AiSeat );
		var open = new List<Coord>();
		foreach ( var c in Grid.WaterCells )
		{
			if ( board.CanTarget( c ) && !IsTakenByPlayer( c ) )
			{
				open.Add( c );
			}
		}

		var targets = new Coord[Math.Min( Match.ShotsRequired, board.Count( CellState.Unknown ) )];
		if ( open.Count < targets.Length )
		{
			return null;
		}

		for ( var i = 0; i < targets.Length; i++ )
		{
			var at = (_testRng ??= new DeterministicRng( Settings.Core.Seed, StreamTestAi )).NextInt( open.Count );
			targets[i] = open[at];
			open.RemoveAt( at );
		}

		return targets;
	}

	private bool IsTakenByPlayer( Coord c )
	{
		var keeper = _keepers[HumanSeat]!;
		foreach ( var e in keeper.Emplacements )
		{
			if ( e.Cell == c )
			{
				return true;
			}
		}

		return keeper.Fleet.ShipIndexAt( c ) >= 0;
	}

	private void TryPlayTurn( float dt )
	{
		if ( Phase != MatchPhase.Battle || Match.Step != BattleStep.AwaitingShot || !_presentationIdle )
		{
			return;
		}

		var seat = CurrentSeat;
		if ( Match.CounterTargets is { } battery )
		{
			_lastVolley.Clear();
			if ( Execute( Match.FireSalvo( seat, battery ) ) )
			{
				AnswerShots(); // a coastal battery fires by itself; the turn begins once that has been shown
			}

			return;
		}

		var controller = _seats[seat];
		if ( !_turnBegun )
		{
			controller.BeginTurn( BoardOf( seat ), Rules, Match.ShotsRequired );
			_turnBegun = true;
			dt = 0f;
		}

		if ( !controller.Advance( dt ) )
		{
			return;
		}

		_turnBegun = false;
		if ( seat == AiSeat && _aiBehaviour != AiBehaviour.Normal )
		{
			_lastVolley.Clear();
			if ( _aiBehaviour == AiBehaviour.Misses && HarmlessTargets() is { } harmless )
			{
				if ( Execute( Match.FireSalvo( seat, harmless ) ) )
				{
					AnswerShots();
				}
			}
			else
			{
				Execute( Match.Execute( new AdminCommand( seat, AdminAction.PassTurn ) ) );
			}

			return;
		}

		if ( Match.AvailableOrders( seat, _keepers[seat]! ) is { Count: > 0 } available && controller.ChooseOrder( BoardOf( seat ), Rules, available ) is { } order )
		{
			_lastVolley.Clear();
			if ( !Execute( Match.GiveOrder( seat, order, _keepers[seat]! ) ) )
			{
				return;
			}

			while ( Match.AnswerOrder( _keepers! ) is { } answer )
			{
				if ( !Execute( Match.Execute( answer ) ) )
				{
					return;
				}
			}

			if ( Match.Step == BattleStep.AwaitingShot )
			{
				return; // after a scan, or a scout that was shot down, the shot follows once that has been shown
			}
		}
		else
		{
			var targets = controller.ChooseTargets( BoardOf( seat ), Rules, Match.ShotsRequired );
			_lastVolley.Clear();
			if ( !Execute( Match.FireSalvo( seat, targets ) ) )
			{
				return;
			}
		}

		AnswerShots();
	}

	private void AnswerShots()
	{
		var defender = Match.Resolver;
		var keeper = _keepers[defender]!;
		while ( Match.Step == BattleStep.AwaitingResolution )
		{
			var cell = Match.NextPendingShot!.Value;
			if ( !Execute( Match.Resolve( defender, cell, keeper.Answer( cell ), keeper.ShipsAfloat ) ) )
			{
				return;
			}
		}
	}

	private bool Execute( CommandResult result )
	{
		if ( !result.IsAccepted )
		{
			RejectedCommands++;
			LastRejection = result.Reason;
		}

		foreach ( var e in Match.DrainEvents() )
		{
			switch ( e )
			{
				case ShotResolved r:
					_lastVolley.Add( r );
					_shots[r.Attacker]++;
					break;
				case ShipSunk { Placement: { } p } s:
					_revealed[s.Attacker].Add( p );
					break;
				case AdminActed a:
					a.Command.CorrectRevealed( _revealed[1 - a.Command.Seat] );
					break;
			}

			EventRaised?.Invoke( e );
		}

		return result.IsAccepted;
	}
}
