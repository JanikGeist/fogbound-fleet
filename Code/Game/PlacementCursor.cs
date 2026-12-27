#nullable enable

using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;

namespace Schiffe.Game;

/// <summary>
/// The ship the player currently holds while placing the fleet (mouse drag, click-to-carry or keyboard selection),
/// on top of a <see cref="FleetPlacement"/>. A held ship is taken out of its slot (so the rest of the fleet is
/// checked without it) and is put down with <see cref="Drop"/> only if legal; <see cref="Cancel"/> puts it back where
/// it was. The pointer is an <see cref="Anchor"/> cell and the ship hangs off it at <see cref="GrabIndex"/>, so a
/// ship grabbed by its middle follows the mouse by its middle and rotates around the grabbed cell. Engine-free.
/// </summary>
public sealed class PlacementCursor
{
	private readonly FleetPlacement _placement;
	private ShipPlacement? _previous;
	private Coord _lastAnchor;

	/// <summary>Creates a cursor over a placement.</summary>
	public PlacementCursor( FleetPlacement placement )
	{
		_placement = placement;
		_lastAnchor = new Coord( placement.Grid.Width / 2, placement.Grid.Height / 2 );
	}

	/// <summary>Slot of the held ship, or null.</summary>
	public int? HeldSlot { get; private set; }

	/// <summary>The slot last picked up or put down (highlighted in the tray; keyboard cycling starts from it).</summary>
	public int Selected { get; private set; } = -1;

	/// <summary>
	/// Slot of the placed ship picked in the tray without lifting it, or null. It keeps its cells (the fleet stays complete)
	/// until it is really lifted; rotating turns it in place.
	/// </summary>
	public int? FocusedSlot { get; private set; }

	/// <summary>The focused ship where it lies, or null.</summary>
	public ShipPlacement? Focused => FocusedSlot is { } s ? _placement[s] : null;

	/// <summary>True while a ship is held.</summary>
	public bool IsHolding => HeldSlot is not null;

	/// <summary>The cell the pointer (or keyboard cursor) is on.</summary>
	public Coord Anchor { get; private set; }

	/// <summary>Index along the held ship (0 = origin cell) that hangs on the <see cref="Anchor"/>.</summary>
	public int GrabIndex { get; private set; }

	/// <summary>Orientation of the held ship.</summary>
	public Orientation Orientation { get; private set; }

	/// <summary>Origin cell of the held ship's current candidate position.</summary>
	public Coord Origin => Orientation == Orientation.Horizontal ? new Coord( Anchor.X - GrabIndex, Anchor.Y ) : new Coord( Anchor.X, Anchor.Y - GrabIndex );

	/// <summary>True if the held ship came from the grid (not from the tray), so cancelling puts it back.</summary>
	public bool CameFromGrid => _previous is not null;

	/// <summary>The held ship at its candidate position, or null.</summary>
	public ShipPlacement? Candidate => HeldSlot is { } s
		? new ShipPlacement( _placement.Classes[s].Id, Origin, Orientation, _placement.Classes[s].Length )
		: null;

	/// <summary>Live check of the candidate position (valid, or the reason it is not); null when nothing is held.</summary>
	public PlacementResult? Check() => HeldSlot is { } s ? _placement.Check( s, Origin, Orientation ) : null;

	/// <summary>The slot whose ship covers <paramref name="cell"/>, or -1.</summary>
	public int SlotAt( Coord cell )
	{
		for ( var i = 0; i < _placement.Count; i++ )
		{
			if ( _placement[i] is { } p && p.Covers( cell ) )
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>
	/// Picks a placed ship without moving it (a click on its tray row). Any ship held before is put back first.
	/// False if the slot's ship is not on the grid, so there is nothing to focus.
	/// </summary>
	public bool Focus( int slot )
	{
		Cancel();
		if ( _placement[slot] is null )
		{
			return false;
		}

		Selected = slot;
		FocusedSlot = slot;
		return true;
	}

	/// <summary>
	/// Lifts a slot's ship. A placed ship is taken off the grid (remembered for <see cref="Cancel"/>) and hangs on
	/// <paramref name="grabCell"/> if that is one of its cells; an unplaced ship starts horizontal, hanging by its
	/// middle on <paramref name="grabCell"/> or on the last cursor position. Any ship held before is put back first.
	/// </summary>
	public void Pickup( int slot, Coord? grabCell = null )
	{
		Cancel();
		Selected = slot;
		var cls = _placement.Classes[slot];
		if ( _placement[slot] is { } placed )
		{
			_previous = placed;
			Orientation = placed.Orientation;
			var along = grabCell is { } g && placed.Covers( g )
				? (placed.Orientation == Orientation.Horizontal ? g.X - placed.Origin.X : g.Y - placed.Origin.Y)
				: placed.Length / 2;
			GrabIndex = along;
			Anchor = Orientation == Orientation.Horizontal
				? new Coord( placed.Origin.X + along, placed.Origin.Y )
				: new Coord( placed.Origin.X, placed.Origin.Y + along );
			_placement.Remove( slot );
		}
		else
		{
			_previous = null;
			Orientation = Orientation.Horizontal;
			GrabIndex = cls.Length / 2;
			Anchor = grabCell ?? _lastAnchor;
		}

		HeldSlot = slot;
	}

	/// <summary>Moves the pointer to a cell (the held ship follows).</summary>
	public void PointTo( Coord cell )
	{
		Anchor = cell;
	}

	/// <summary>Moves the keyboard cursor by cells, staying on the grid.</summary>
	public void Nudge( int dx, int dy )
	{
		var g = _placement.Grid;
		Anchor = new Coord( System.Math.Clamp( Anchor.X + dx, 0, g.Width - 1 ), System.Math.Clamp( Anchor.Y + dy, 0, g.Height - 1 ) );
	}

	/// <summary>Turns the held ship by 90° around the grabbed cell.</summary>
	public void Rotate()
	{
		if ( IsHolding )
		{
			Orientation = Orientation == Orientation.Horizontal ? Orientation.Vertical : Orientation.Horizontal;
		}
	}

	/// <summary>Puts the held ship down if legal. Returns the check; when invalid the ship stays held.</summary>
	public PlacementResult Drop()
	{
		if ( HeldSlot is not { } slot )
		{
			return PlacementResult.Ok;
		}

		var r = _placement.TryPlace( slot, Origin, Orientation );
		if ( r.IsValid )
		{
			_lastAnchor = Anchor;
			HeldSlot = null;
			_previous = null;
		}

		return r;
	}

	/// <summary>Lets go: a ship from the grid goes back where it was, one from the tray returns to the tray. Also ends the focus.</summary>
	public void Cancel()
	{
		FocusedSlot = null;
		if ( HeldSlot is not { } slot )
		{
			return;
		}

		if ( _previous is { } prev )
		{
			_placement.TryPlace( slot, prev.Origin, prev.Orientation );
		}

		_lastAnchor = Anchor;
		HeldSlot = null;
		_previous = null;
	}

	/// <summary>Cancels and picks the next (<paramref name="step"/> = 1) or previous (-1) ship of the tray order.</summary>
	public void Cycle( int step )
	{
		var n = _placement.Count;
		if ( n == 0 )
		{
			return;
		}

		var start = Selected < 0 ? (step > 0 ? -1 : 0) : Selected;
		Pickup( (((start + step) % n) + n) % n );
	}
}

/// <summary>Maps a failed placement check to the localization token of its reason.</summary>
public static class PlacementMessages
{
	/// <summary>Token for a reason, e.g. <c>battle.place.err.touches</c> (the "touches {ship}" text takes a ship name).</summary>
	public static string TokenFor( PlacementError error ) => error switch
	{
		PlacementError.OutOfBounds => "battle.place.err.bounds",
		PlacementError.OnLand => "battle.place.err.land",
		PlacementError.Overlaps => "battle.place.err.overlaps",
		PlacementError.Touches => "battle.place.err.touches",
		_ => "battle.place.err.other",
	};
}
