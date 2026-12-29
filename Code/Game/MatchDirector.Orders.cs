using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Settings;
using Schiffe.Presentation;

namespace Schiffe.Game;

/// <summary>
/// Fleet orders in the running match (GDD §4.4): the order bar's state, choosing and aiming an order, and queueing its presentation. The bar
/// shows <see cref="Orders"/> as presented: it is read again only once everything on screen has played.
/// </summary>
public sealed partial class MatchDirector
{
	/// <summary>The latest order on screen, for the message at the top.</summary>
	/// <param name="Attacker">The seat that gave it.</param>
	/// <param name="Kind">The order.</param>
	/// <param name="Quarter">The quarter it gave away, or null.</param>
	/// <param name="Found">Ship cells a scan counted, or null before the count or for other orders.</param>
	/// <param name="Acted">The enemy's or the player's emplacements that acted against it, or null.</param>
	/// <param name="Echo">What a sonar heard, or null before the answer or for other orders.</param>
	/// <param name="Jammed">True if a jamming station kept its area secret.</param>
	public readonly record struct OrderNotice( int Attacker, OrderKind Kind, int? Quarter, int? Found, EmplacementsActed Acted = null, bool Jammed = false, SonarEcho Echo = null )
	{
		/// <summary>True for a spotter plane that was shot down: no count, the shot is still to come.</summary>
		public bool IsShotDown => Kind == OrderKind.SpotterPlane && Acted is { CellsLeft.Length: 0 };
	}

	private const float NoticeSeconds = 5f;

	// Crossing the cards on the way to the grid must not swing the camera.
	private const float PeekDelay = 0.3f;

	// The gaps between the cards, and a mouse that slips off for a moment, must not swing it back.
	private const float PeekHold = 0.6f;

	private readonly List<Coord> _rapid = new();
	private IReadOnlyList<OrderSlot> _orders = Array.Empty<OrderSlot>();
	private IReadOnlyList<Coord> _aimCells;
	private IReadOnlyList<Coord> _aimOpen;
	private FleetOrder _aimOrder;
	private TargetBoard _aimBoard;
	private Coord? _turnedFor; // the cell a bracket has turned to by itself; R turns it on from there
	private OrderGiven _order;
	private EmplacementsActed _acted;
	private OrderNotice? _notice;
	private float _noticeAge;
	private int? _mined;
	private float _minedAge;
	private bool _ordersDirty = true;
	private bool _orderThisTurn;
	private bool _batteryShot; // the shots coming in now are those of a coastal battery
	private int? _batterySeat; // whose battery it is, until its shots have been shown
	private bool _batteryShown; // the broadside has been shown, the battery's shots are next or in the air
	private float _hoveredFor;
	private float _unhoveredFor;

	/// <summary>True in a match with fleet orders.</summary>
	public bool HasOrders => Session?.Rules.FleetOrders ?? false;

	/// <summary>The player's five orders as the order bar shows them (empty in every other mode).</summary>
	public IReadOnlyList<OrderSlot> Orders => _orders;

	/// <summary>The order being aimed, or null while a plain shot is.</summary>
	public OrderKind? SelectedOrder { get; private set; }

	/// <summary>The order whose card is under the mouse, or null (the order bar sets it).</summary>
	public OrderKind? HoveredOrder { get; set; }

	/// <summary>The order whose ship is highlighted, on the water and in the fleet list: the hovered card's, else the one being aimed.</summary>
	public OrderKind? PointedOrder => Phase == MatchPhase.Battle ? HoveredOrder ?? SelectedOrder : null;

	/// <summary>The edge or turn of the aimed order, 0 to 3 (<see cref="OrderPattern"/>).</summary>
	public int OrderRotation { get; private set; }

	/// <summary>Cells marked for a rapid fire so far.</summary>
	public IReadOnlyList<Coord> RapidMarks => _rapid;

	/// <summary>Shots a rapid fire has now.</summary>
	public int RapidShots => SlotOf( OrderKind.RapidFire ) is { } slot && CachedEnemyBoard is { } board ? OrderPattern.RapidShots( slot.Strength, board ) : 0;

	/// <summary>The aimed order, or null if none is aimed at a cell.</summary>
	public FleetOrder AimedOrder => _aimOrder;

	/// <summary>Cells the aimed order covers and how many of them are not shot yet.</summary>
	public (int Cells, int Open) AimedCells => (_aimCells?.Count ?? 0, _aimOpen?.Count ?? 0);

	/// <summary>The cells to number: the marks of a rapid fire, or the shells of an aimed bracket that fall in any case.</summary>
	private IReadOnlyList<Coord> NumberedCells => SelectedOrder == OrderKind.Bracket && _aimCells is not null ? _aimCells : RapidMarks;

	/// <summary>True if turning changes the chosen order.</summary>
	public bool CanTurnOrder => SelectedOrder is { } kind && SlotOf( kind ) is { } slot && OrderPattern.CanRotate( kind, slot.Strength );

	/// <summary>True while the player may choose an order: their turn, nothing playing, and no order given yet this turn.</summary>
	public bool CanGiveOrder => HasOrders && IsInputUnlocked && !_orderThisTurn && !IsPresenting;

	/// <summary>The order the message at the top announces, or null.</summary>
	public OrderNotice? Notice => _notice;

	/// <summary>The seat that just hit a mine on screen, or null.</summary>
	public int? Mined => _mined;

	/// <summary>Chooses an order to aim (choosing it again puts it back). False if it can't be used now.</summary>
	public bool SelectOrder( OrderKind kind )
	{
		if ( SelectedOrder == kind )
		{
			CancelOrder();
			return true;
		}

		if ( !CanGiveOrder || SlotOf( kind ) is not { IsUsable: true } || Tutorial?.Allows( kind ) == false )
		{
			UiSounds.Deny();
			return false;
		}

		CancelOrder();
		SelectedOrder = kind;
		UiSounds.Pickup();
		return true;
	}

	/// <summary>Puts the chosen order back; nothing is spent. True if there was one.</summary>
	public bool CancelOrder()
	{
		if ( SelectedOrder is null )
		{
			return false;
		}

		SelectedOrder = null;
		_turnedFor = null;
		_rapid.Clear();
		ClearAim();
		return true;
	}

	/// <summary>Turns the chosen order: the next edge for an air strike or a torpedo.</summary>
	public void TurnOrder()
	{
		if ( CanTurnOrder )
		{
			OrderRotation = (OrderRotation + 1) & 3;
			UiSounds.Rotate();
		}
	}

	/// <summary>Points the chosen order at a cell (what the mouse does every frame; also for automation).</summary>
	public void AimOrder( Coord? aim )
	{
		if ( SelectedOrder is not { } kind || kind == OrderKind.RapidFire || aim is not { } cell || SlotOf( kind ) is not { } slot )
		{
			ClearAim();
			return;
		}

		var board = CachedEnemyBoard;
		if ( kind == OrderKind.Bracket && _turnedFor != cell )
		{
			_turnedFor = cell;
			OrderRotation = OrderPattern.BracketTurn( cell, OrderRotation, slot.Strength, board );
		}

		if ( _aimOrder is { } old && old.Kind == kind && old.Aim == cell && old.Rotation == OrderRotation && ReferenceEquals( _aimBoard, board ) )
		{
			return;
		}

		_aimBoard = board;
		if ( kind == OrderKind.Sonar )
		{
			// The cell of the ping, and dashed the open cells in range it can't hear behind an island.
			var range = Sonar.RangeOf( slot.Strength, Session.Grid );
			_aimOrder = FleetOrder.Ping( cell ) with { Rotation = OrderRotation };
			_aimOpen = Session.Grid.IsWater( cell ) ? new[] { cell } : Array.Empty<Coord>();
			_aimCells = _aimOpen.Concat( Session.Grid.WaterCells.Where( c => _aimOpen.Count > 0 && c != cell && board.CanTarget( c )
				&& Math.Max( Math.Abs( c.X - cell.X ), Math.Abs( c.Y - cell.Y ) ) <= range && !Sonar.Hears( Session.Grid, cell, c ) ) ).ToList();
			var rings = _aimOpen.Count == 0 ? new List<List<Coord>>() : Enumerable.Range( 1, range ).Select( d => Sonar.Ring( board, cell, d ) ).ToList();
			Battlefield.SetOrderAim( _aimOrder, _aimCells, _aimOpen, range, rings: rings );
			return;
		}

		_aimOrder = FleetOrder.Aimed( kind, cell, OrderRotation );
		_aimCells = OrderPattern.CellsOn( _aimOrder, slot.Strength, board );
		_aimOpen = OrderPattern.OpenCells( _aimOrder, slot.Strength, board );
		Battlefield.SetOrderAim( _aimOrder, _aimCells, _aimOpen, reach: kind == OrderKind.Bracket ? OrderPattern.BracketReach( _aimOrder, slot.Strength, board ) : null );
	}

	/// <summary>Left click or Enter with an order chosen: gives it, or marks a cell of a rapid fire (the last mark fires).</summary>
	public bool ConfirmOrder()
	{
		if ( SelectedOrder is not { } kind || !CanGiveOrder )
		{
			return false;
		}

		FleetOrder order;
		if ( kind == OrderKind.RapidFire )
		{
			if ( HoveredCell is not { } cell )
			{
				return false;
			}

			if ( _rapid.Remove( cell ) )
			{
				return true;
			}

			if ( !CachedEnemyBoard.CanShell( cell ) )
			{
				UiSounds.Deny();
				return false;
			}

			_rapid.Add( cell );
			if ( _rapid.Count < RapidShots )
			{
				return true;
			}

			order = FleetOrder.Rapid( _rapid.ToArray() );
		}
		else if ( _aimOrder is { } aimed && _aimOpen.Count > 0 )
		{
			order = aimed.Kind == OrderKind.Sonar ? FleetOrder.Ping( aimed.Aim ) : aimed;
		}
		else
		{
			UiSounds.Deny();
			return false;
		}

		if ( Tutorial?.Allows( order ) == false )
		{
			UiSounds.Deny(); // the order stays in hand, to be aimed as the lesson says
			return false;
		}

		var ok = Session.RequestOrder( order );
		if ( ok )
		{
			_orderThisTurn = true;
			CancelOrder();
		}
		else
		{
			_rapid.Clear();
			UiSounds.Deny();
		}

		FlushVolley();
		return ok;
	}

	private OrderSlot? SlotOf( OrderKind kind )
	{
		foreach ( var slot in _orders )
		{
			if ( slot.Kind == kind )
			{
				return slot;
			}
		}

		return null;
	}

	private void OrderKeys()
	{
		if ( UiInputState.Modal || !HasOrders )
		{
			return;
		}

		for ( var i = 0; i < _orders.Count; i++ )
		{
			if ( Input.Keyboard.Pressed( (i + 1).ToString() ) )
			{
				SelectOrder( _orders[i].Kind );
			}
		}

		if ( SelectedOrder is not null && Input.Keyboard.Pressed( "r" ) )
		{
			TurnOrder();
		}
	}

	private void ClearAim()
	{
		if ( _aimOrder is null )
		{
			return;
		}

		_aimOrder = null;
		_aimCells = null;
		_aimOpen = null;
		_aimBoard = null;
		Battlefield?.SetOrderAim( null, null, null );
	}

	// The aiming view leaves the player's own ships out, so resting on a card pulls the camera back until the mouse leaves it or the order is chosen.
	private void PointAtOrderShip()
	{
		_hoveredFor = HoveredOrder is null ? 0f : _hoveredFor + Time.Delta;
		_unhoveredFor = HoveredOrder is null ? _unhoveredFor + Time.Delta : 0f;
		Battlefield.ShowOrderShip( PointedOrder );
		if ( CameraRig is not null )
		{
			// Once out, the camera stays out for as long as the mouse moves among the cards, whichever they are.
			var wanted = CameraRig.Peek ? _unhoveredFor < PeekHold : _hoveredFor > PeekDelay && SlotOf( HoveredOrder.Value ) is { State: not OrderState.Lost };
			CameraRig.Peek = wanted && SelectedOrder is null && CanGiveOrder && !IsCameraLocked && !UiInputState.Modal;
		}
	}

	private void ResetOrders()
	{
		CancelOrder();
		HoveredOrder = null;
		_hoveredFor = 0f;
		if ( CameraRig is not null )
		{
			CameraRig.Peek = false;
		}

		OrderRotation = 0;
		_orders = Array.Empty<OrderSlot>();
		_order = null;
		_acted = null;
		_notice = null;
		_mined = null;
		_ordersDirty = true;
		_orderThisTurn = false;
		_batteryShot = false;
		_batterySeat = null;
		_batteryShown = false;
	}

	private void WatchOrders()
	{
		Battlefield.OrderPresented -= OnOrderPresented;
		Battlefield.OrderPresented += OnOrderPresented;
		Battlefield.ScanPresented -= OnScanPresented;
		Battlefield.ScanPresented += OnScanPresented;
		Battlefield.SonarPresented -= OnSonarPresented;
		Battlefield.SonarPresented += OnSonarPresented;
		Battlefield.EmplacementsPresented -= OnEmplacementsPresented;
		Battlefield.EmplacementsPresented += OnEmplacementsPresented;
	}

	private void OnEmplacementsPresented( EmplacementsActed acted )
	{
		Feed?.AddActed( acted );
		UiSounds.LogTick();
		if ( _notice is { } n )
		{
			_notice = n with { Acted = acted };
			_noticeAge = 0f;
		}
	}

	private void OnOrderPresented( OrderGiven order )
	{
		Feed?.AddOrder( order );
		_notice = new OrderNotice( order.Attacker, order.Order.Kind, order.Quarter, null, Jammed: order.Jammer is not null );
		_noticeAge = 0f;
		if ( order.Attacker != MatchSession.HumanSeat )
		{
			RadioCallouts.Current?.Say( CalloutKind.EnemyOrder, ShotRole.Incoming, order: order.Order.Kind );
		}
	}

	private void OnScanPresented( ScanResolved scan )
	{
		Feed?.AddScan( scan.Area.Count );
		UiSounds.LogTick();
		if ( _notice is { } n )
		{
			_notice = n with { Found = scan.Area.Count };
			_noticeAge = 0f;
		}
	}

	private void OnSonarPresented( SonarResolved sonar )
	{
		Feed?.AddSonar( sonar.Echoes[0].Distance );
		UiSounds.LogTick();
		if ( _notice is { } n )
		{
			_notice = n with { Echo = sonar.Echoes[0] };
			_noticeAge = 0f;
		}
	}

	// A ping is a whole turn without a shot.
	private void PresentSonar( SonarResolved sonar )
	{
		if ( _order is { } order )
		{
			_order = null;
			if ( Cinematics != CinematicsMode.Off )
			{
				Presentation.Enqueue( new FramingStep( CameraPreset.Overview ) );
			}

			PresentOrder( order, new List<ShotSequence>(), null, sonar );
			Presentation.Enqueue( new CueStep( () => Battlefield.LampsOut( sonar.Defender ) ) );
		}
	}

	// A scan ends no turn, so nothing else would flush it.
	private void PresentScan( ScanResolved scan )
	{
		if ( _order is { } order )
		{
			_order = null;
			if ( Cinematics != CinematicsMode.Off && !OrderStep.HasLaunchCamera( order, Cinematics ) )
			{
				Presentation.Enqueue( new FramingStep( CameraPreset.Overview ) );
			}

			PresentOrder( order, new List<ShotSequence>(), scan );
		}
	}

	private void PresentOrder( OrderGiven order, List<ShotSequence> shots, ScanResolved scan, SonarResolved sonar = null )
	{
		var acted = _acted;
		_acted = null;
		Presentation.Enqueue( new OrderStep( Battlefield, order, acted, shots, scan, Cinematics, OrderStep.HasLaunchCamera( order, Cinematics ), sonar ) );
		Presentation.Enqueue( new CueStep( () => Feed?.EndOrder() ) );
	}

	private void UpdateOrders()
	{
		if ( !HasOrders )
		{
			return;
		}

		if ( _ordersDirty && !IsPresenting )
		{
			_ordersDirty = false;
			_orders = Session.Orders;
			Battlefield.SyncEmplacements( Session );
		}

		PointAtOrderShip();

		if ( _mined is not null && !IsPresenting && (_minedAge += Time.Delta) > NoticeSeconds )
		{
			_mined = null;
		}

		if ( _notice is { } notice && !IsPresenting )
		{
			// The count of the player's own scan stays until they fire; everything else is read in a few seconds.
			_noticeAge += Time.Delta;
			var waiting = (notice.Found is not null || notice.IsShotDown) && notice.Attacker == MatchSession.HumanSeat && IsPlayerTurn;
			if ( !waiting && _noticeAge > NoticeSeconds )
			{
				_notice = null;
			}
		}
	}
}
