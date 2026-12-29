#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Ai;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Game;

/// <summary>
/// A seat controller that decides over time (frames), not synchronously: the session calls <see cref="BeginTurn"/>
/// once per turn, then <see cref="Advance"/> every tick until it returns true, then
/// <see cref="IOrderController.ChooseOrder"/> (if its fleet can give one) and, without an order, <see cref="ISeatController.ChooseTargets"/>.
/// After a spotter plane the seat begins its turn again for the shot.
/// </summary>
public interface ITurnSeat : IOrderController
{
	/// <summary>A new turn for this seat starts (resets the think timer / pending input).</summary>
	void BeginTurn( TargetBoard board, RuleSet rules, int shotCount );

	/// <summary>Advances time by <paramref name="dt"/> seconds; true once the targets are decided.</summary>
	bool Advance( float dt );
}

/// <summary>
/// The local player's seat: input or UI calls <see cref="Request"/> per target. With one shot per turn a single
/// request decides the turn; in a salvo the turn is decided once the volley is full (<see cref="Unrequest"/> takes a
/// pick back). Targets are checked against the public board, so the match never sees an invalid fire command.
/// </summary>
public sealed class LocalHumanController : ITurnSeat
{
	private readonly List<Coord> _picks = new();
	private TargetBoard? _board;
	private int _shotCount;
	private FleetOrder? _order;

	/// <inheritdoc />
	public SeatKind Kind => SeatKind.LocalHuman;

	/// <summary>True while it is this seat's turn and it may pick targets.</summary>
	public bool IsPicking { get; private set; }

	/// <summary>Targets picked so far this turn, in firing order.</summary>
	public IReadOnlyList<Coord> Picks => _picks;

	/// <summary>Shots this turn.</summary>
	public int ShotCount => _shotCount;

	/// <inheritdoc />
	public void BeginTurn( TargetBoard board, RuleSet rules, int shotCount )
	{
		_board = board;
		_shotCount = Math.Min( shotCount, board.Count( CellState.Unknown ) );
		_picks.Clear();
		_order = null;
		IsPicking = true;
	}

	/// <summary>The turn is no longer this seat's to decide (a test tool changed the match).</summary>
	public void Stop()
	{
		IsPicking = false;
		_picks.Clear();
		_order = null;
	}

	/// <summary>Gives a fleet order instead of picking a target. The session has checked it. False if it's not the time.</summary>
	public bool Request( FleetOrder order )
	{
		if ( !IsPicking )
		{
			return false;
		}

		_order = order;
		return true;
	}

	/// <inheritdoc />
	public FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available )
	{
		var order = _order;
		_order = null;
		if ( order is not null )
		{
			IsPicking = false;
			_picks.Clear();
		}

		return order;
	}

	/// <summary>Picks a target. False if not picking, the cell can't be targeted or is already picked.</summary>
	public bool Request( Coord cell )
	{
		if ( !IsPicking || _board is null || !_board.CanShell( cell ) || _picks.Contains( cell ) || _picks.Count >= _shotCount )
		{
			return false;
		}

		_picks.Add( cell );
		return true;
	}

	/// <summary>Takes a salvo pick back. False if it wasn't picked.</summary>
	public bool Unrequest( Coord cell ) => IsPicking && _picks.Remove( cell );

	/// <inheritdoc />
	public bool Advance( float dt ) => IsPicking && (_order is not null || _picks.Count >= _shotCount);

	/// <inheritdoc />
	public IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount )
	{
		IsPicking = false;
		var volley = _picks.ToArray();
		_picks.Clear();
		return volley;
	}
}

/// <summary>
/// The AI seat: a Core <see cref="IAiStrategy"/> plus a think time of 0.6–1.4 s (GDD §7) drawn from a seeded rng,
/// so a seeded match plays out the same, think times included.
/// </summary>
public sealed class AiController : ITurnSeat
{
	/// <summary>Shortest think time in seconds.</summary>
	public const float MinThink = 0.6f;

	/// <summary>Longest think time in seconds.</summary>
	public const float MaxThink = 1.4f;

	private readonly IAiStrategy _strategy;
	private readonly DeterministicRng _choiceRng;
	private readonly DeterministicRng _thinkRng;
	private float _remaining;

	/// <summary>Creates an AI seat. Both rngs should be independent streams of the match seed.</summary>
	public AiController( IAiStrategy strategy, DeterministicRng choiceRng, DeterministicRng thinkRng )
	{
		_strategy = strategy;
		_choiceRng = choiceRng;
		_thinkRng = thinkRng;
	}

	/// <inheritdoc />
	public SeatKind Kind => SeatKind.Ai;

	/// <summary>Think time of the current turn in seconds.</summary>
	public float ThinkTime { get; private set; }

	/// <inheritdoc />
	public void BeginTurn( TargetBoard board, RuleSet rules, int shotCount )
	{
		ThinkTime = MinThink + ((float)_thinkRng.NextDouble() * (MaxThink - MinThink));
		_remaining = ThinkTime;
	}

	/// <inheritdoc />
	public bool Advance( float dt )
	{
		_remaining -= dt;
		return _remaining <= 0f;
	}

	/// <inheritdoc />
	public FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available ) => _strategy.ChooseOrder( board, rules, available, _choiceRng );

	/// <inheritdoc />
	public IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount )
	{
		if ( shotCount <= 1 )
		{
			return new[] { _strategy.ChooseTarget( board, rules, _choiceRng ) };
		}

		return _strategy.ChooseSalvo( board, rules, _choiceRng, shotCount );
	}
}
