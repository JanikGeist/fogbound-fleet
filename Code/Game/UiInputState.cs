#nullable enable

using Schiffe.Core.Grid;
using Schiffe.Core.Match;

namespace Schiffe.Game;

/// <summary>
/// Hand-over between the UI and the scene's mouse handling: the UI says whether the pointer is over one of its
/// panels, so a click on a button never also fires at the grid behind it. Set once per frame by the UI root.
/// </summary>
public static class UiInputState
{
	/// <summary>True while the pointer is over an interactive UI panel.</summary>
	public static bool PointerOverUi { get; set; }

	/// <summary>True while a modal menu (pause, settings) is open: the scene ignores aiming, firing and camera input.</summary>
	public static bool Modal { get; set; }
}

/// <summary>Keyboard aiming on the enemy grid (arrow keys).</summary>
public static class TargetAim
{
	/// <summary>
	/// Moves the aim one step in a direction, jumping over land and cells already shot at to the next cell that can
	/// be targeted on that line. If there is none on the line it moves a single cell (staying on the grid).
	/// </summary>
	public static Coord Step( TargetBoard board, Coord from, int dx, int dy )
	{
		var shape = board.Shape;
		var c = from.Offset( dx, dy );
		while ( shape.Contains( c ) )
		{
			if ( board.CanShell( c ) )
			{
				return c;
			}

			c = c.Offset( dx, dy );
		}

		return StepCell( board, from, dx, dy );
	}

	/// <summary>Moves the aim exactly one cell, also onto shot cells (aiming a fleet order), staying on the grid.</summary>
	public static Coord StepCell( TargetBoard board, Coord from, int dx, int dy )
	{
		var shape = board.Shape;
		var single = from.Offset( dx, dy );
		return shape.Contains( single ) ? single : from;
	}
}
