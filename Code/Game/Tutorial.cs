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

namespace Schiffe.Game;

/// <summary>The cards of the Fleet Orders tutorial, in order. The names are the text tokens (<c>tutorial.&lt;name&gt;</c>).</summary>
public enum TutorialStep
{
	/// <summary>Placement: what the mode is about.</summary>
	Welcome = 0,

	/// <summary>Placement: moving and turning ships.</summary>
	Fleet = 1,

	/// <summary>Placement: the camera.</summary>
	View = 2,

	/// <summary>Placement: what emplacements are and how to build them.</summary>
	Emplacements = 3,

	/// <summary>Placement: where anti-air and the torpedo net belong.</summary>
	Shields = 4,

	/// <summary>Placement: where the listening post and the mine belong.</summary>
	Traps = 5,

	/// <summary>Placement: when emplacements act and how long they reload.</summary>
	Reload = 6,

	/// <summary>Placement: Ready ends it, from any of the cards before too.</summary>
	Ready = 7,

	/// <summary>Battle: what the screen shows about both fleets.</summary>
	Fleets = 8,

	/// <summary>Battle: the order bar.</summary>
	Orders = 9,

	/// <summary>The first hit unlocks the orders.</summary>
	FirstShot = 10,

	/// <summary>Give the spotter plane's order.</summary>
	Spotter = 11,

	/// <summary>Read the count and fire the turn's shot.</summary>
	SpotterShot = 12,

	/// <summary>The enemy has given an order too: use what it gave away.</summary>
	EnemyOrder = 13,

	/// <summary>Battle: the pause of the fleet and the cooldown of each order.</summary>
	Cooldowns = 14,

	/// <summary>Fire on until the pause is over.</summary>
	Pause = 15,

	/// <summary>Give the air strike's order, turned to another edge.</summary>
	AirStrike = 16,

	/// <summary>The anti-air battery gave itself away: shell it.</summary>
	Battery = 17,

	/// <summary>Battle: that ships can be chosen in other matches, and the two this fleet doesn't have.</summary>
	Ships = 18,

	/// <summary>The lessons are over; the match goes on as a normal one.</summary>
	Finished = 19,
}

/// <summary>
/// The Fleet Orders tutorial: a real match in which the enemy's side is fixed (<see cref="EnemyShips"/>), each of the player's first turns
/// has one move, and the enemy misses until the lessons are over. Engine-free. <see cref="MatchSession"/> asks it what is allowed; the UI
/// shows <see cref="Shown"/>: the current card, or an earlier one the player has gone back to.
/// </summary>
public sealed class TutorialGuide
{
	/// <summary>The setup of the tutorial match. The scripted cells below belong to this map.</summary>
	public static MatchSetup Setup( ulong seed ) => new()
	{
		RuleSetId = "fleet_orders",
		MapId = "archipelago",
		Difficulty = AiDifficulty.Easy,
		Seed = seed,
		Tutorial = true,
	};

	/// <summary>The enemy fleet: the marked cells hit it, whatever the seed.</summary>
	public static IReadOnlyList<ShipPlacement> EnemyShips { get; } = new[]
	{
		Ship( "carrier", 4, 2, Orientation.Vertical, 5 ),
		Ship( "battleship", 0, 10, Orientation.Horizontal, 4 ),
		Ship( "cruiser", 7, 7, Orientation.Horizontal, 3 ),
		Ship( "submarine", 7, 3, Orientation.Horizontal, 3 ),
		Ship( "destroyer", 0, 4, Orientation.Vertical, 2 ),
	};

	/// <summary>The enemy's emplacements. The battery reaches the lower half of the air strike's column.</summary>
	public static IReadOnlyList<Emplacement> EnemyEmplacements { get; } = new[]
	{
		new Emplacement( EmplacementKind.AntiAir, new Coord( 3, 8 ) ),
		new Emplacement( EmplacementKind.TorpedoNet, new Coord( 8, 8 ) ),
	};

	/// <summary>What the player can build here: the kinds the lessons explain. A coastal battery would answer the scripted broadside.</summary>
	public static IReadOnlyList<EmplacementKind> Choices { get; } = new[] { EmplacementKind.AntiAir, EmplacementKind.TorpedoNet, EmplacementKind.ListeningPost, EmplacementKind.Mine };

	private const int StrikeColumn = 4;
	private const int FromNorth = 1;

	private readonly Coord[] _column;
	private bool _moved;

	/// <summary>Creates the guide at its first lesson.</summary>
	public TutorialGuide( GridShape grid )
	{
		_column = new Coord[grid.Height];
		for ( var y = 0; y < _column.Length; y++ )
		{
			_column[y] = new Coord( StrikeColumn, y );
		}
	}

	/// <summary>Number of cards, the closing words included.</summary>
	public const int StepCount = (int)TutorialStep.Finished + 1;

	/// <summary>The current lesson: how far the player has got.</summary>
	public TutorialStep Step { get; private set; }

	/// <summary>The card on the screen: <see cref="Step"/>, or an earlier one to read again.</summary>
	public TutorialStep Shown { get; private set; }

	/// <summary>True if the card on the screen is the current one and not one to read again.</summary>
	public bool IsCurrent => Shown == Step;

	/// <summary>True if there is an earlier card.</summary>
	public bool CanGoBack => Shown > TutorialStep.Welcome;

	/// <summary>True if there is a later card to read: one seen before, or the current one only explains. The others wait for their move.</summary>
	public bool CanGoOn => Shown < Step || OnlyExplains;

	/// <summary>True if the current lesson asks for nothing but reading.</summary>
	public bool OnlyExplains => Step is < TutorialStep.Ready or TutorialStep.Fleets or TutorialStep.Orders or TutorialStep.Cooldowns or TutorialStep.Ships;

	/// <summary>True until the lessons are over.</summary>
	public bool IsRunning => Step != TutorialStep.Finished;

	/// <summary>True while the player has made the move of this lesson and watches what comes of it.</summary>
	public bool IsWatching => _moved;

	/// <summary>The order this lesson asks for, or null.</summary>
	public OrderKind? Order => Step switch
	{
		TutorialStep.Spotter => OrderKind.SpotterPlane,
		TutorialStep.AirStrike => OrderKind.AirStrike,
		_ => null,
	};

	/// <summary>The cells to click: one, or for the air strike any of its column. Empty when there is nothing to click.</summary>
	public IReadOnlyList<Coord> Marks => _moved ? Array.Empty<Coord>() : Step switch
	{
		TutorialStep.FirstShot => new[] { new Coord( 8, 7 ) }, // the cruiser
		TutorialStep.Spotter or TutorialStep.SpotterShot => new[] { new Coord( 4, 3 ) }, // three cells of the carrier around it
		TutorialStep.EnemyOrder => new[] { new Coord( 2, 10 ) }, // the battleship, in the area its broadside gave away
		TutorialStep.Pause => new[] { new Coord( 1, 10 ) },
		TutorialStep.AirStrike => _column,
		TutorialStep.Battery => new[] { EnemyEmplacements[0].Cell },
		_ => Array.Empty<Coord>(),
	};

	/// <summary>True if the player may fire a shot at a cell now.</summary>
	public bool Allows( Coord cell ) => !IsRunning || (Order is null && IsMarked( cell ));

	/// <summary>True if the player may choose an order now.</summary>
	public bool Allows( OrderKind kind ) => !IsRunning || (!_moved && Order == kind);

	/// <summary>True if the player may give an order as it is aimed.</summary>
	public bool Allows( FleetOrder order ) => !IsRunning || (Allows( order.Kind ) && IsMarked( order.Aim )
		&& (order.Kind != OrderKind.AirStrike || (order.Rotation & 3) == FromNorth));

	/// <summary>Turns to the next card, if <see cref="CanGoOn"/>.</summary>
	public void Next()
	{
		if ( Shown < Step )
		{
			Shown++;
		}
		else if ( OnlyExplains )
		{
			GoTo( Step + 1 );
		}
	}

	/// <summary>Turns to the card before, to read it again. The lesson and its marked cells stay.</summary>
	public void Back()
	{
		if ( CanGoBack )
		{
			Shown--;
		}
	}

	private void GoTo( TutorialStep step ) => Shown = Step = step;

	/// <summary>The battle begins; the player may have pressed Ready before reading everything.</summary>
	internal void BattleStarted() => GoTo( TutorialStep.Fleets );

	/// <summary>The player made the move of this lesson.</summary>
	internal void Moved()
	{
		_moved = IsRunning;
		Shown = Step;
	}

	/// <summary>The player may act again and everything has been shown: time for the next lesson.</summary>
	internal void InputReady()
	{
		if ( _moved )
		{
			_moved = false;
			GoTo( Step + 1 );
		}
	}

	private bool IsMarked( Coord cell )
	{
		foreach ( var c in Marks )
		{
			if ( c == cell )
			{
				return true;
			}
		}

		return false;
	}

	private static ShipPlacement Ship( string id, int x, int y, Orientation orientation, int length ) => new( new ShipClassId( id ), new Coord( x, y ), orientation, length );
}

/// <summary>
/// The enemy of the tutorial. During the lessons it knows where the player's side lies and misses it on purpose, and it gives the one order
/// a lesson is about. After that the normal AI plays, which knows only the public board.
/// </summary>
public sealed class TutorialOpponent : ITurnSeat
{
	private readonly ITurnSeat _ai;
	private readonly TutorialGuide _guide;
	private readonly Func<Coord, bool> _isTaken;
	private readonly DeterministicRng _rng;

	/// <summary>Creates the opponent. <paramref name="isTaken"/> tells whether the player has a ship or an emplacement on a cell.</summary>
	public TutorialOpponent( ITurnSeat ai, TutorialGuide guide, Func<Coord, bool> isTaken, DeterministicRng rng )
	{
		_ai = ai;
		_guide = guide;
		_isTaken = isTaken;
		_rng = rng;
	}

	/// <inheritdoc />
	public SeatKind Kind => SeatKind.Ai;

	/// <inheritdoc />
	public void BeginTurn( TargetBoard board, RuleSet rules, int shotCount ) => _ai.BeginTurn( board, rules, shotCount );

	/// <inheritdoc />
	public bool Advance( float dt ) => _ai.Advance( dt );

	/// <inheritdoc />
	public FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available )
	{
		if ( !_guide.IsRunning )
		{
			return _ai.ChooseOrder( board, rules, available );
		}

		if ( _guide.Step != TutorialStep.SpotterShot )
		{
			return null;
		}

		foreach ( var a in available )
		{
			if ( a.Kind == OrderKind.Broadside )
			{
				return FleetOrder.Aimed( a.Kind, Harmless( board, c => OrderPattern.CellsOf( FleetOrder.Aimed( a.Kind, c, 0 ), a.Strength, board.Shape, board.HasEmplacements ) ), 0 );
			}
		}

		return null;
	}

	/// <inheritdoc />
	public IReadOnlyList<Coord> ChooseTargets( TargetBoard board, RuleSet rules, int shotCount )
		=> _guide.IsRunning ? new[] { Harmless( board, c => new[] { c } ) } : _ai.ChooseTargets( board, rules, shotCount );

	// Open water whose whole pattern misses. 20 taken cells can't block 121 of them, so there always is one.
	private Coord Harmless( TargetBoard board, Func<Coord, IReadOnlyList<Coord>> pattern )
	{
		var cells = new List<Coord>();
		foreach ( var c in board.Shape.AllCells )
		{
			if ( !board.Shape.IsWater( c ) || !board.CanShell( c ) )
			{
				continue;
			}

			var hits = false;
			foreach ( var p in pattern( c ) )
			{
				hits |= _isTaken( p );
			}

			if ( !hits )
			{
				cells.Add( c );
			}
		}

		return cells[_rng.NextInt( cells.Count )];
	}
}
