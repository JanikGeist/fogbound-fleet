#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Match;

/// <summary>Who decides a seat's shots.</summary>
public enum SeatKind
{
	/// <summary>A person on this machine (input becomes a fire command).</summary>
	LocalHuman = 0,

	/// <summary>An AI strategy.</summary>
	Ai = 1,

	/// <summary>A player on another machine.</summary>
	Remote = 2,
}

/// <summary>
/// Chooses a seat's targets. It only sees the public <see cref="TargetBoard"/> and the rules.
/// Implementations: UI input (Game layer), AI (<c>Code/Core/Ai</c>), network. Locally the
/// <see cref="MatchRunner"/> asks synchronously.
/// </summary>
public interface ISeatController
{
	/// <summary>Kind of controller.</summary>
	SeatKind Kind { get; }

	/// <summary>
	/// Picks <paramref name="shotCount"/> distinct, targetable cells in firing order
	/// (fewer only if the board has fewer targetable cells).
	/// </summary>
	IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount );
}

/// <summary>A controller that can also give fleet orders. It is only asked when at least one order is available.</summary>
public interface IOrderController : ISeatController
{
	/// <summary>The order for this turn, or null for a normal shot.</summary>
	FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available );
}

/// <summary>A controller made from a delegate; handy for tests and for plugging in an AI strategy.</summary>
public sealed class DelegateSeatController : ISeatController
{
	private readonly Func<TargetBoard, RuleSet, int, IReadOnlyList<Coord>> _choose;

	/// <summary>Controller that picks the whole volley at once.</summary>
	public DelegateSeatController( Func<TargetBoard, RuleSet, int, IReadOnlyList<Coord>> choose, SeatKind kind = SeatKind.Ai )
	{
		_choose = choose;
		Kind = kind;
	}

	/// <summary>
	/// Controller that picks one cell at a time. For a salvo the picks are made on a scratch copy of the board where
	/// earlier picks count as shot, so they are distinct.
	/// </summary>
	public static DelegateSeatController FromSingle( Func<TargetBoard, Coord> pick, SeatKind kind = SeatKind.Ai )
	{
		return new DelegateSeatController( ( board, _, count ) =>
		{
			var scratch = board.Clone();
			var list = new List<Coord>();
			for ( var i = 0; i < count && scratch.Count( CellState.Unknown ) > 0; i++ )
			{
				var c = pick( scratch );
				list.Add( c );
				if ( scratch.CanTarget( c ) )
				{
					scratch.Apply( c, ShotResult.Miss );
				}
			}

			return list;
		}, kind );
	}

	/// <inheritdoc />
	public SeatKind Kind { get; }

	/// <inheritdoc />
	public IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount ) => _choose( board, rules, shotCount );
}
