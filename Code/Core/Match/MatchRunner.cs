#nullable enable

using System;
using Schiffe.Core.Grid;

namespace Schiffe.Core.Match;

/// <summary>
/// Local-play driver: wires a <see cref="Match"/> with one <see cref="IFleetKeeper"/> and one <see cref="ISeatController"/> per
/// seat, so a shot is answered immediately by the defender's keeper (architecture §4.2). Each keeper's
/// <see cref="IFleetKeeper.ShipsAfloat"/> is sent with every resolution, which also covers <c>RevealOnSunk.Nothing</c>.
/// A rejected command is a driver bug and throws <see cref="InvalidOperationException"/>.
/// </summary>
public sealed class MatchRunner
{
	private readonly IFleetKeeper[] _keepers;
	private readonly ISeatController[] _controllers;
	private readonly Action<MatchEvent>? _onEvent;

	/// <summary>Creates a runner. Index = seat.</summary>
	public MatchRunner( Match match, IFleetKeeper[] keepers, ISeatController[] controllers, Action<MatchEvent>? onEvent = null )
	{
		if ( keepers.Length != 2 || controllers.Length != 2 )
		{
			throw new ArgumentException( "two keepers and two controllers are needed" );
		}

		Match = match;
		_keepers = keepers;
		_controllers = controllers;
		_onEvent = onEvent;
	}

	/// <summary>The driven match.</summary>
	public Match Match { get; }

	/// <summary>Start, commit both fleets and toss the coin offline (from the match seed).</summary>
	public void Begin()
	{
		Run( Match.Start() );
		Run( Match.CommitFleet( 0, _keepers[0].ShipsAfloat ) );
		Run( Match.CommitFleet( 1, _keepers[1].ShipsAfloat ) );
		Run( Match.TossCoin() );
	}

	/// <summary>Plays one full turn of the current seat: choose, fire, answer every shot.</summary>
	public void PlayTurn()
	{
		if ( Match.Phase != MatchPhase.Battle || Match.Step != BattleStep.AwaitingShot )
		{
			throw new InvalidOperationException( "no turn to play" );
		}

		var seat = Match.CurrentSeat;
		if ( Match.CounterTargets is { } battery )
		{
			Run( Match.FireSalvo( seat, battery ) ); // the turn proper is the next one
			AnswerShots();
			return;
		}

		if ( _controllers[seat] is IOrderController orders && Match.AvailableOrders( seat, _keepers[seat] ) is { Count: > 0 } available
			&& orders.ChooseOrder( Match.TargetBoardOf( seat ), Match.Settings.Rules, available ) is { } order )
		{
			Run( Match.GiveOrder( seat, order, _keepers[seat] ) );
			while ( Match.AnswerOrder( _keepers ) is { } answer )
			{
				Run( Match.Execute( answer ) );
			}

			if ( Match.Step != BattleStep.AwaitingShot || Match.CurrentSeat != seat )
			{
				AnswerShots();
				return;
			}
		}

		var targets = _controllers[seat].ChooseTargets( Match.TargetBoardOf( seat ), Match.Settings.Rules, Match.ShotsRequired );
		Run( Match.FireSalvo( seat, targets ) );
		AnswerShots();
	}

	private void AnswerShots()
	{
		var defender = Match.Resolver;
		while ( Match.Step == BattleStep.AwaitingResolution )
		{
			var cell = Match.NextPendingShot!.Value;
			var answer = _keepers[defender].Answer( cell );
			Run( Match.Resolve( defender, cell, answer, _keepers[defender].ShipsAfloat ) );
		}
	}

	/// <summary>Plays turns until the match is finished. Throws if it doesn't end within <paramref name="maxTurns"/>.</summary>
	public void RunToEnd( int maxTurns = 10000 )
	{
		if ( Match.Phase == MatchPhase.Setup )
		{
			Begin();
		}

		for ( var i = 0; Match.Phase == MatchPhase.Battle; i++ )
		{
			if ( i >= maxTurns )
			{
				throw new InvalidOperationException( "match did not finish" );
			}

			PlayTurn();
		}
	}

	private void Run( CommandResult result )
	{
		foreach ( var e in Match.DrainEvents() )
		{
			_onEvent?.Invoke( e );
		}

		if ( !result.IsAccepted )
		{
			throw new InvalidOperationException( $"command rejected: {result.Reason}" );
		}
	}
}
