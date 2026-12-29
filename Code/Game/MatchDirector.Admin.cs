using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Presentation;

namespace Schiffe.Game;

/// <summary>A test tool that is used by clicking a cell.</summary>
public enum AdminTool
{
	/// <summary>None: a click fires as always.</summary>
	None,

	/// <summary>A shell lands on the clicked cell of either side.</summary>
	Shell,

	/// <summary>The clicked ship is whole again.</summary>
	Repair,

	/// <summary>The first click takes an enemy ship, the second puts it down.</summary>
	Move,
}

/// <summary>The author's test tools in a match (ADR-0057): what <c>AdminPanel</c> and clicks with a tool in hand do.</summary>
public sealed partial class MatchDirector
{
	private static readonly Color TestShipColour = new( 2.2f, 0.5f, 1.8f );
	private static readonly Color TestSiteColour = new( 2.2f, 1.6f, 0.3f );
	private static readonly Color TestAimColour = new( 0.6f, 2.2f, 1.0f );
	private static readonly Color TestBlockedColour = new( 2.4f, 0.4f, 0.3f );

	private readonly List<(int Seat, IReadOnlyList<Coord> Cells, Color Colour)> _testMarks = new();
	private int? _moving; // the enemy ship in hand, held at this cell of it
	private int _movingAt;
	private Orientation _movingTo;

	/// <summary>The tool in hand.</summary>
	public AdminTool Tool { get; private set; }

	/// <summary>True while the enemy's ships and emplacements are framed online the opponent's client shows them (ADR-0059).</summary>
	public bool ShowsEnemy { get; set; }

	/// <summary>True when the match takes a test tool now.</summary>
	public bool CanUseTools => AdminAccess.Local && !IsPresenting && Session is { CanUseTools: true };

	/// <summary>The match vs AI; null online.</summary>
	public MatchSession LocalMatch => Session as MatchSession;

	/// <summary>Takes a click tool in hand, or puts it away if it is there already.</summary>
	public void TakeTool( AdminTool tool )
	{
		CancelOrder();
		_moving = null;
		Tool = Tool == tool || !AdminAccess.Local ? AdminTool.None : tool;
	}

	/// <summary>Puts the ship in hand back, or the tool away (Esc). False if there was none.</summary>
	public bool PutToolAway()
	{
		if ( Tool == AdminTool.None )
		{
			return false;
		}

		if ( _moving is null )
		{
			Tool = AdminTool.None;
		}

		_moving = null;
		return true;
	}

	/// <summary>Uses a test tool on a side. False if the match doesn't take it now.</summary>
	public bool UseTool( AdminAction action, int seat, Coord? cell = null ) => CanUseTools && Session.UseTool( action, seat, cell );

	private void ResetTools()
	{
		Tool = AdminTool.None;
		_moving = null;
		ShowsEnemy = false;
	}

	/// <summary>The mouse while a tool is in hand. True if it has taken over from aiming.</summary>
	private bool HandleTool()
	{
		if ( Phase != MatchPhase.Battle )
		{
			ResetTools();
		}

		_testMarks.Clear();
		// Hitting, repairing and moving an enemy ship need the fleet too.
		if ( (ShowsEnemy || Tool != AdminTool.None) && Session?.LookAtEnemy() is { } enemy && ShowsEnemy )
		{
			var (ships, sites) = enemy;
			for ( var i = 0; i < ships.Count; i++ )
			{
				if ( _moving != i )
				{
					_testMarks.Add( (MatchSession.AiSeat, ships[i].Cells, TestShipColour) );
				}
			}

			foreach ( var site in sites )
			{
				_testMarks.Add( (MatchSession.AiSeat, new[] { site.Cell }, TestSiteColour) );
			}
		}

		if ( Tool != AdminTool.None )
		{
			AimTool();
		}

		Battlefield.ShowTestMarks( _testMarks );
		return Tool != AdminTool.None;
	}

	private void AimTool()
	{
		Battlefield.SetHover( null );
		Battlefield.ShowReach( null, null );
		Battlefield.ShowOwnReach( null );
		Battlefield.SetGuide( null );
		if ( UiInputState.PointerOverUi || UiInputState.Modal || CameraRig is not { Arrived: true, Camera: { } cam } )
		{
			return;
		}

		var ray = cam.ScreenPixelToRay( PointerInput.Position );
		var (seat, cell) = Battlefield.EnemyZone.TryRayToCell( ray, out var enemy ) ? (MatchSession.AiSeat, enemy)
			: Battlefield.OwnZone.TryRayToCell( ray, out var own ) ? (MatchSession.HumanSeat, own) : (-1, default);
		if ( seat < 0 )
		{
			return;
		}

		if ( Tool == AdminTool.Move )
		{
			AimMove( seat, cell );
			return;
		}

		_testMarks.Add( (seat, new[] { cell }, CanUseTools ? TestAimColour : TestBlockedColour) );
		if ( PointerInput.PrimaryPressed && !UseTool( Tool == AdminTool.Shell ? AdminAction.Shell : AdminAction.Repair, seat, cell ) )
		{
			UiSounds.Deny();
		}
	}

	private void AimMove( int seat, Coord cell )
	{
		if ( seat != MatchSession.AiSeat || Session is not { } match || match.LookAtEnemy() is not { Ships: var ships } )
		{
			return;
		}

		if ( _moving is not { } index )
		{
			_testMarks.Add( (seat, new[] { cell }, TestAimColour) );
			if ( PointerInput.PrimaryPressed )
			{
				var at = Enumerable.Range( 0, ships.Count ).FirstOrDefault( i => ships[i].Covers( cell ), -1 );
				if ( at < 0 )
				{
					UiSounds.Deny();
					return;
				}

				(_moving, _movingTo) = (at, ships[at].Orientation);
				_movingAt = cell.X - ships[at].Origin.X + (cell.Y - ships[at].Origin.Y);
			}

			return;
		}

		if ( Input.Keyboard.Pressed( "r" ) )
		{
			_movingTo = _movingTo == Orientation.Horizontal ? Orientation.Vertical : Orientation.Horizontal;
		}

		var origin = _movingTo == Orientation.Horizontal ? cell.Offset( -_movingAt, 0 ) : cell.Offset( 0, -_movingAt );
		var ghost = new ShipPlacement( ships[index].ClassId, origin, _movingTo, ships[index].Length );
		_testMarks.Add( (seat, ghost.Cells, CanUseTools && match.CanMoveEnemyShip( index, origin, _movingTo ) ? TestAimColour : TestBlockedColour) );
		if ( PointerInput.PrimaryPressed )
		{
			if ( CanUseTools && match.MoveEnemyShip( index, origin, _movingTo ) )
			{
				_moving = null;
			}
			else
			{
				UiSounds.Deny();
			}
		}
	}

	// A tool has no shells to watch: the picture is rebuilt from the boards, like after a change of layout.
	private void PresentTool( AdminCommand command )
	{
		Feed?.Correct( command, Session.BoardOf( 1 - command.Seat ) );
		if ( command.Action == AdminAction.ResetSide )
		{
			Battlefield.ClearOrders();
			Battlefield.Build( Session.Grid, Settings.Seed );
		}

		if ( command.Action is AdminAction.ResetSide or AdminAction.Repair or AdminAction.Shell or AdminAction.ForgetArea )
		{
			Battlefield.RebuildFromBoards( Session );
		}
	}
}
