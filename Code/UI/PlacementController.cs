using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>
/// Input of the placement phase (GDD §6.1): drags a ship from the tray (or lifts a placed one) onto the own zone with
/// the mouse ray, rotates with R / right click, snaps to cells, and mirrors it all on the keyboard (Tab cycles ships,
/// arrows move, R rotates, X lists other ships for the place, Enter puts down / confirms, Esc cancels). The held ship is a <see cref="PlacementCursor"/>;
/// this component feeds it the pointer cell and shows the lifted preview on the battlefield. The panels only read it.
/// </summary>
public sealed partial class PlacementController : Component
{
	private const float ClickSeconds = 0.25f;

	[Property] public MatchDirector Director { get; set; }

	private FleetPlacement _bound;
	private const float DragPixels = 8f; // a right button that moves farther turns the camera
	private Vector2? _rightDownAt;
	private bool _rightClicked;
	private bool _dragging;
	private int? _trayDrag;
	private Rect _trayArea;
	private float _downAt;
	private bool _keyboard;
	private bool _pointerOnZone;
	private Vector2 _lastMouse;
	private PlacementResult? _lastFailed;
	private float _lastFailedAt;

	/// <summary>The held ship model, null outside the placement phase.</summary>
	public PlacementCursor Cursor { get; private set; }

	/// <summary>Cell under the pointer on the own zone, if any.</summary>
	public Coord? PointerCell { get; private set; }

	/// <summary>Bumped on every change the panels must redraw for (hold, rotate, move, keyboard).</summary>
	public int Version { get; private set; }

	/// <summary>True while a held ship is shown on the water (pointer on the zone, or driven by the keyboard).</summary>
	public bool PreviewVisible => Cursor is { IsHolding: true } && (_pointerOnZone || _keyboard);

	/// <summary>
	/// Mouse down on a tray row. A ship that is already placed is only focused and stays where it lies; it is lifted once
	/// the pointer is dragged out of <paramref name="trayArea"/> (screen pixels) onto the zone. A ship that is not placed yet
	/// is lifted at once: a quick click keeps carrying it, a drag drops on release.
	/// </summary>
	public void BeginFromTray( int slot, Rect trayArea )
	{
		if ( Cursor is null )
		{
			return;
		}

		UiSounds.Pickup();
		ChoosingFor = null;
		HeldEmplacement = null;
		_lastFailed = null;
		_dragging = false;
		_trayDrag = null;
		if ( Cursor.Focus( slot ) )
		{
			_trayDrag = slot;
			_trayArea = trayArea;
			_keyboard = false;
			Version++;
			return;
		}

		Cursor.Pickup( slot, PointerCell );
		_dragging = true;
		_downAt = Time.Now;
		_keyboard = false;
		Version++;
	}

	/// <summary>Randomizes the whole fleet.</summary>
	public void Randomize()
	{
		HeldEmplacement = null;
		ChoosingFor = null;
		Cursor?.Cancel();
		Director?.RandomizeFleet();
		Version++;
	}

	/// <summary>The slot whose list of ships is open, or null.</summary>
	public int? ChoosingFor { get; private set; }

	/// <summary>Opens the list of ships for a slot, or closes it if it is open for that slot already.</summary>
	public void ToggleChoice( int slot )
	{
		if ( Director?.PlacementOpen != true || Director.Placement.ChoicesFor( slot ).Count == 0 )
		{
			UiSounds.Deny();
			return;
		}

		ChoosingFor = ChoosingFor == slot ? null : slot;
		if ( ChoosingFor is not null && Cursor.HeldSlot != slot )
		{
			// The ship the list is for is the marked one, not the one clicked before.
			Cursor.Cancel();
			Cursor.Focus( slot );
		}

		UiSounds.Click();
		Version++;
	}

	/// <summary>Puts a ship of the open list into its slot and closes the list. The ship lies where the old one did.</summary>
	public void Choose( ShipClassDef ship )
	{
		if ( ChoosingFor is not { } slot || Director?.PlacementOpen != true )
		{
			return;
		}

		if ( ship != Director.Placement.Classes[slot] && !Director.Placement.Choose( slot, ship ) )
		{
			UiSounds.Deny();
			return;
		}

		UiSounds.Rotate();
		CloseChoice();
	}

	private bool CloseChoice()
	{
		if ( ChoosingFor is null )
		{
			return false;
		}

		ChoosingFor = null;
		Version++;
		return true;
	}

	// X opens the list for the ship in hand, under the mouse or marked by the keyboard, else for the first one with a choice. The number keys pick from it.
	private void HandleChoiceKeys()
	{
		var placement = Director.Placement;
		if ( Input.Keyboard.Pressed( "x" ) && placement.Rules.ChooseShips )
		{
			if ( !CloseChoice() )
			{
				ToggleChoice( Cursor.HeldSlot ?? SlotToTurn() ?? Enumerable.Range( 0, placement.Count ).FirstOrDefault( s => placement.ChoicesFor( s ).Count > 0 ) );
			}
		}

		if ( ChoosingFor is { } slot )
		{
			var ships = placement.ChoicesFor( slot );
			for ( var i = 0; i < Math.Min( 9, ships.Count ); i++ )
			{
				if ( Input.Keyboard.Pressed( $"{i + 1}" ) )
				{
					Choose( ships[i] );
					return;
				}
			}
		}
	}

	/// <summary>Takes every ship back to the tray.</summary>
	public void Clear()
	{
		HeldEmplacement = null;
		ChoosingFor = null;
		Cursor?.Cancel();
		Director?.ClearFleet();
		Version++;
	}

	/// <summary>Locks the fleet in. False if it isn't complete.</summary>
	public bool Ready()
	{
		HeldEmplacement = null;
		ChoosingFor = null;
		Cursor?.Cancel();
		var ok = Director is { PlacementOpen: true } && Director.Ready();
		if ( ok )
		{
			UiSounds.Telegraph();
		}
		else
		{
			UiSounds.Deny();
		}

		Version++;
		return ok;
	}

	/// <summary>Online: takes Ready back, so the fleet can be moved again.</summary>
	public void Unready()
	{
		if ( Director?.Unready() == true )
		{
			UiSounds.Click();
		}
		else
		{
			UiSounds.Deny();
		}

		Version++;
	}

	/// <summary>The reason the held ship can't go where it is, or null if fine / nothing held.</summary>
	public string Reason()
	{
		if ( EmplacementReason() is { } emplacement )
		{
			return emplacement;
		}

		var live = Cursor?.Check();
		if ( live is null && _lastFailed is not null && Time.Now - _lastFailedAt < 2.5f )
		{
			live = _lastFailed;
		}

		if ( live is not { } r || r.IsValid )
		{
			return null;
		}

		var token = PlacementMessages.TokenFor( r.Reason );
		return r.ConflictShip >= 0 && Director.Placement is { } p
			? Loc.T( token, "ship", Loc.Ship( p.Classes[r.ConflictShip].Id ) )
			: Loc.T( token );
	}

	protected override void OnStart()
	{
		Director ??= Scene.GetAllComponents<MatchDirector>().FirstOrDefault();
	}

	protected override void OnUpdate()
	{
		var director = Director;
		var placement = director is { PlacementOpen: true } ? director.Placement : null;
		if ( placement is null )
		{
			if ( Cursor is not null )
			{
				Cursor = null;
				_bound = null;
				_dragging = false;
				_trayDrag = null;
				HeldEmplacement = null;
				ChoosingFor = null;
				director?.Battlefield?.ShowPlacementPreview( null, false );
				director?.Battlefield?.ShowEmplacementPreview( null, null, false );
			}

			return;
		}

		if ( placement != _bound )
		{
			_bound = placement;
			Cursor = new PlacementCursor( placement );
			HeldEmplacement = null;
			ChoosingFor = null;
			_dragging = false;
			_trayDrag = null;
			Version++;
		}

		UpdatePointer( director );
		UpdateRightClick();
		HandleKeys();
		if ( !EmplacementMouse() )
		{
			HandleMouse();
		}

		ShowEmplacementPreview( director );

		if ( Cursor.Focused is { } focused )
		{
			director.Battlefield.ShowPlacementPreview( focused, true, lifted: false );
			return;
		}

		var preview = PreviewVisible ? Cursor.Candidate : null;
		director.Battlefield.ShowPlacementPreview( preview, preview is not null && (Cursor.Check()?.IsValid ?? false) );
	}

	/// <summary>The right button turns the camera when dragged (<see cref="TacticalCamera"/>), so it counts as a click only if the mouse stayed put.</summary>
	private void UpdateRightClick()
	{
		var mouse = PointerInput.Position;
		if ( PointerInput.SecondaryPressed )
		{
			_rightDownAt = UiInputState.PointerOverUi ? null : mouse;
		}

		if ( _rightDownAt is { } from && (mouse - from).Length > DragPixels )
		{
			_rightDownAt = null;
		}

		_rightClicked = false;
		if ( PointerInput.SecondaryReleased )
		{
			_rightClicked = _rightDownAt is not null;
			_rightDownAt = null;
		}
	}

	private void UpdatePointer( MatchDirector director )
	{
		var mouse = PointerInput.Position;
		if ( (mouse - _lastMouse).LengthSquared > 4f )
		{
			_keyboard = false;
		}

		_lastMouse = mouse;
		PointerCell = null;
		_pointerOnZone = false;
		if ( director.CameraRig?.Camera is { } cam && director.Battlefield?.OwnZone is { } zone
			&& zone.TryRayToCell( cam.ScreenPixelToRay( mouse ), out var cell ) )
		{
			PointerCell = cell;
			_pointerOnZone = true;
			if ( Cursor.IsHolding && !_keyboard && Cursor.Anchor != cell )
			{
				Cursor.PointTo( cell );
				Version++;
			}
		}
	}

	/// <summary>Keyboard: cycles to the next ship of the tray and lifts it.</summary>
	public void KeyCycle( int step )
	{
		if ( Cursor is null )
		{
			return;
		}

		HeldEmplacement = null;
		Cursor.Cycle( step );
		UiSounds.Pickup();
		_keyboard = true;
		Version++;
	}

	/// <summary>Keyboard: moves the held ship by cells.</summary>
	public void KeyMove( int dx, int dy )
	{
		if ( Cursor?.FocusedSlot is { } focused )
		{
			Cursor.Pickup( focused ); // the arrows lift the focused ship from where it lies
		}

		if ( Cursor is not { IsHolding: true } )
		{
			return;
		}

		_keyboard = true;
		Cursor.Nudge( dx, dy );
		Version++;
	}

	/// <summary>Keyboard: Enter. Puts the held ship down, or confirms the fleet when nothing is held and it is complete.</summary>
	public void KeyConfirm()
	{
		if ( Cursor is null )
		{
			return;
		}

		if ( Cursor.IsHolding )
		{
			Drop();
		}
		else if ( Director.Placement.IsComplete && Built.IsComplete )
		{
			Ready();
		}
	}

	/// <summary>Lets go of the held ship or emplacement (it goes back where it was).</summary>
	public void CancelHold()
	{
		HeldEmplacement = null;
		ChoosingFor = null;
		Cursor?.Cancel();
		Version++;
	}

	/// <summary>Esc: lets go of what is held or focused. False when there is nothing, so the key can open the pause menu instead.</summary>
	public bool CancelByKey()
	{
		if ( CloseChoice() )
		{
			return true;
		}

		if ( HeldEmplacement is null && Cursor is not { IsHolding: true } and not { FocusedSlot: not null } )
		{
			return false;
		}

		CancelHold();
		return true;
	}

	/// <summary>Turns the held ship by 90°, else the one under the pointer, else the one focused in the tray.</summary>
	public void Rotate()
	{
		if ( Cursor is null )
		{
			return;
		}

		if ( Cursor.IsHolding )
		{
			Cursor.Rotate();
			UiSounds.Rotate();
			Version++;
		}
		else if ( SlotToTurn() is { } slot )
		{
			// Not holding anything: turn the ship in place, if it still fits.
			var r = _bound.TryRotate( slot );
			_lastFailed = r.IsValid ? null : r;
			_lastFailedAt = Time.Now;
			if ( r.IsValid )
			{
				UiSounds.Rotate();
			}
			else
			{
				UiSounds.Deny();
			}

			Version++;
		}
	}

	/// <summary>The placed ship a rotation applies to. A ship hidden behind a panel doesn't count as under the pointer.</summary>
	private int? SlotToTurn()
	{
		if ( !UiInputState.PointerOverUi && PointerCell is { } cell && Cursor.SlotAt( cell ) is var slot and >= 0 )
		{
			return slot;
		}

		return Cursor.FocusedSlot;
	}

	private void HandleKeys()
	{
		if ( Input.Keyboard.Pressed( "tab" ) )
		{
			KeyCycle( 1 );
		}

		var (dx, dy) = KeyboardNav.ArrowStep();
		if ( dx != 0 || dy != 0 )
		{
			KeyMove( dx, dy );
		}

		if ( Input.Keyboard.Pressed( "r" ) )
		{
			Rotate();
		}

		HandleChoiceKeys();

		if ( Input.Keyboard.Pressed( "enter" ) )
		{
			KeyConfirm();
		}
	}

	private void HandleMouse()
	{
		var overUi = UiInputState.PointerOverUi;
		if ( PointerInput.PrimaryPressed && !overUi )
		{
			CloseChoice();
		}

		if ( _rightClicked && !overUi )
		{
			Rotate();
		}

		if ( PointerInput.PrimaryPressed && !overUi && PointerCell is { } cell )
		{
			if ( Cursor.IsHolding )
			{
				Drop();
			}
			else if ( Cursor.SlotAt( cell ) is var slot and >= 0 )
			{
				Cursor.Pickup( slot, cell );
				UiSounds.Pickup();
				_dragging = true;
				_downAt = Time.Now;
				_keyboard = false;
				Version++;
			}
			else if ( Cursor.FocusedSlot is not null )
			{
				CancelHold(); // a click on open water ends the focus
			}
		}

		var released = PointerInput.PrimaryReleased;
		if ( _trayDrag is { } dragged )
		{
			if ( released || Cursor.FocusedSlot != dragged )
			{
				_trayDrag = null;
			}
			else if ( PointerCell is { } target && !_trayArea.IsInside( PointerInput.Position ) )
			{
				// Dragged out of the tray onto the water: only now does the placed ship leave its cells.
				_trayDrag = null;
				Cursor.Pickup( dragged );
				Cursor.PointTo( target );
				_dragging = true;
				_downAt = Time.Now - ClickSeconds; // always a drag, never a click: releasing puts it down
				_keyboard = false;
				Version++;
			}
		}

		if ( _dragging && released )
		{
			_dragging = false;
			if ( Time.Now - _downAt >= ClickSeconds && Cursor.IsHolding )
			{
				// A real drag: drop where it was released, or put it back.
				if ( !_pointerOnZone || !Drop().IsValid )
				{
					Cursor.Cancel();
				}

				Version++;
			}
		}
	}

	private PlacementResult Drop()
	{
		var r = Cursor.Drop();
		if ( r.IsValid )
		{
			UiSounds.Drop();
		}
		else
		{
			UiSounds.Deny();
		}

		_lastFailed = r.IsValid ? null : r;
		_lastFailedAt = Time.Now;
		Version++;
		return r;
	}
}
