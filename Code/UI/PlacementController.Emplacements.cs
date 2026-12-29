using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>
/// Placing emplacements (GDD §4.6): a click on a row of the list or on a built one takes it in hand, a click on an island (for the mine, on open water) puts it there, Esc
/// or a right click puts it back. A right click on a built one removes it. Building on an island that is taken replaces what stands there.
/// </summary>
public sealed partial class PlacementController
{
	private bool _emplacementDrag;
	private bool _tooMany;

	/// <summary>The emplacement in hand, or null.</summary>
	public EmplacementKind? HeldEmplacement { get; private set; }

	private EmplacementPlacement Built => Director?.Session?.Emplacements;

	/// <summary>Mouse down on a row of the emplacement list: takes it in hand, or puts it back if it is.</summary>
	public void BeginEmplacement( EmplacementKind kind )
	{
		if ( Cursor is null || Built is not { IsActive: true } )
		{
			return;
		}

		ChoosingFor = null;
		if ( HeldEmplacement == kind )
		{
			CancelHold();
			return;
		}

		Cursor.Cancel();
		_dragging = false;
		_trayDrag = null;
		Hold( kind );
	}

	private void Hold( EmplacementKind? kind )
	{
		HeldEmplacement = kind;
		_emplacementDrag = kind is not null;
		_tooMany = false;
		_lastFailed = null;
		_downAt = Time.Now;
		_keyboard = false;
		if ( kind is not null )
		{
			UiSounds.Pickup();
		}

		Version++;
	}

	private string EmplacementReason()
	{
		if ( HeldEmplacement is { } kind && PointerCell is { } cell && Built.Check( kind, cell ) is var check and not EmplacementCheck.Ok )
		{
			return Loc.T( check switch
			{
				EmplacementCheck.TooMany => "emplacement.err.many",
				EmplacementCheck.NotWater => "emplacement.err.water",
				EmplacementCheck.OnShip => "emplacement.err.ship",
				_ => "emplacement.err.land",
			} );
		}

		return _tooMany && Time.Now - _lastFailedAt < 2.5f ? Loc.T( "emplacement.err.many" ) : null;
	}

	/// <summary>The mouse while an emplacement is in hand or over a built one. True if it was used and ships must not react to it.</summary>
	private bool EmplacementMouse()
	{
		if ( Built is not { IsActive: true } built )
		{
			return false;
		}

		var overUi = UiInputState.PointerOverUi;
		if ( HeldEmplacement is not { } kind )
		{
			if ( _rightClicked && !overUi && !Cursor.IsHolding && PointerCell is { } over && built.At( over ) is { } unwanted )
			{
				built.Remove( unwanted );
				UiSounds.Drop();
				Version++;
				return true;
			}

			if ( PointerInput.PrimaryPressed && !overUi && !Cursor.IsHolding && PointerCell is { } at && built.At( at ) is { } there )
			{
				Cursor.Cancel();
				Hold( there );
				return true;
			}

			return false;
		}

		if ( _rightClicked && !overUi )
		{
			CancelHold();
			return true;
		}

		var dropped = _emplacementDrag && PointerInput.PrimaryReleased && Time.Now - _downAt >= ClickSeconds;
		if ( PointerInput.PrimaryReleased )
		{
			_emplacementDrag = false;
		}

		if ( !overUi && PointerCell is { } cell && (dropped || PointerInput.PrimaryPressed) )
		{
			var check = built.TryPlace( kind, cell );
			if ( check == EmplacementCheck.Ok )
			{
				Hold( null );
				UiSounds.Drop();
			}
			else
			{
				_tooMany = check == EmplacementCheck.TooMany;
				_lastFailedAt = Time.Now;
				UiSounds.Deny();
				Version++;
			}
		}

		return true;
	}

	private void ShowEmplacementPreview( MatchDirector director )
	{
		var pointer = UiInputState.PointerOverUi ? null : PointerCell;
		if ( HeldEmplacement is { } held )
		{
			director.Battlefield.ShowEmplacementPreview( held, pointer, pointer is { } c && Built.Check( held, c ) == EmplacementCheck.Ok );
		}
		else
		{
			// Resting the mouse on a built one shows its reach.
			var kind = pointer is { } c && !Cursor.IsHolding ? Built.At( c ) : null;
			director.Battlefield.ShowEmplacementPreview( kind, pointer, kind is not null, lifted: false );
		}
	}
}
