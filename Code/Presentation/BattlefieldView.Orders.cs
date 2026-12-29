using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>What the battlefield shows of fleet orders (GDD §4.4): aiming marks, scan frames, and the lamps around a quarter that was given away.</summary>
public sealed partial class BattlefieldView
{
	private sealed class ScanState
	{
		public IReadOnlyList<Coord> Cells;
		public int Left;
	}

	// A scout on station: the area it circles, and what flies there now.
	private sealed class Station
	{
		public IReadOnlyList<Coord> Cells;
		public ScoutPatrol Patrol;
		public OrderFlyer Flyer;
	}

	private readonly OrderMarks[] _marks = new OrderMarks[2];
	private WaterMark _orderShip;
	private readonly WaterMark[] _lampOutline = new WaterMark[2];
	private readonly ScanState[] _scans = new ScanState[2];
	private readonly SonarEcho[] _echoes = new SonarEcho[2];
	private readonly int[] _echoTurns = new int[2]; // turns the side that pinged still has with the answer in view
	private readonly int?[] _lampQuarter = new int?[2];
	private readonly bool[] _scoutAway = new bool[2];
	private readonly Station[] _stations = new Station[2];

	/// <summary>Raised when an order starts on screen.</summary>
	public event System.Action<OrderGiven> OrderPresented;

	/// <summary>Raised when the count of a scan appears.</summary>
	public event System.Action<ScanResolved> ScanPresented;

	/// <summary>Raised when the answer of a sonar appears.</summary>
	public event System.Action<SonarResolved> SonarPresented;

	/// <summary>The parent of short-lived effects.</summary>
	internal GameObject EffectsRoot => _fx;

	/// <summary>The order marks in the zone holding <paramref name="seat"/>'s fleet.</summary>
	public OrderMarks MarksOf( int seat ) => _marks[seat];

	/// <summary>The quarter of <paramref name="seat"/>'s zone whose lamps are lit, or null.</summary>
	public int? LitQuarter( int seat ) => _lampQuarter[seat];

	/// <summary>Forgets scans, lamps and flown scouts (a new match).</summary>
	public void ClearOrders()
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			_scans[seat] = null;
			_echoes[seat] = null;
			_lampQuarter[seat] = null;
			SetScoutAway( seat, false );
			if ( _stations[seat]?.Flyer is { } flyer && flyer.IsValid() )
			{
				flyer.GameObject.Destroy();
			}

			_stations[seat] = null;
		}
	}

	/// <summary>The circle around a scanned area in <paramref name="defender"/>'s zone, entered along <paramref name="run"/>.</summary>
	internal ScoutPatrol PatrolOver( int defender, IReadOnlyList<Coord> cells, Vector3 run, float start, float lap )
	{
		float across = cells.Max( c => c.X ) - cells.Min( c => c.X ) + 1, down = cells.Max( c => c.Y ) - cells.Min( c => c.Y ) + 1;
		var radius = ((MathF.Sqrt( (across * across) + (down * down) ) * 0.5f) + 0.35f) * ZoneOf( defender ).CellSize;
		return new ScoutPatrol( MiddleOf( defender, cells ) + new Vector3( 0, 0, 1200f ), run, radius, start, lap );
	}

	/// <summary>The middle of some cells in the zone of <paramref name="seat"/>'s fleet.</summary>
	internal Vector3 MiddleOf( int seat, IReadOnlyList<Coord> cells ) => cells.Aggregate( Vector3.Zero, ( sum, c ) => sum + CellWorld( seat, c ) ) / Math.Max( 1, cells.Count );

	/// <summary>The scout of <paramref name="attacker"/> stays over the area it scans until <see cref="RecallScout"/>.</summary>
	internal void StationScout( int attacker, IReadOnlyList<Coord> cells, ScoutPatrol patrol, OrderFlyer flyer )
		=> _stations[attacker] = new Station { Cells = cells, Patrol = patrol, Flyer = flyer };

	/// <summary>True while the scout of <paramref name="attacker"/> circles.</summary>
	public bool IsScoutOnStation( int attacker ) => _stations[attacker] is not null;

	/// <summary>
	/// The scout of <paramref name="attacker"/> flies off: a whole turn has passed since its scan. The frame and the count go with it, so from
	/// here on the player has to remember them. The next scout is ready on the catapult.
	/// </summary>
	public void RecallScout( int attacker )
	{
		if ( _stations[attacker] is { } station && station.Flyer.IsValid() )
		{
			station.Flyer.Life = station.Patrol.Leave( station.Flyer.Elapsed );
		}

		_stations[attacker] = null;
		SetScoutAway( attacker, false );
		var defender = 1 - attacker;
		_scans[defender] = null;
		if ( _marks[defender].IsValid() )
		{
			_marks[defender].ShowScan( Array.Empty<Coord>(), 0 );
		}
	}

	/// <summary>Turns of the side that pinged for which the marks of the answer stay.</summary>
	public const int EchoTurns = 2;

	/// <summary>
	/// The turn passes to <paramref name="seat"/>. A ping takes the whole turn, so its answer stays through the next <see cref="EchoTurns"/> turns of the
	/// side that pinged and goes when they are over.
	/// </summary>
	public void PassEchoes( int seat )
	{
		_echoTurns[1 - seat]--;
		if ( _echoTurns[seat] <= 0 )
		{
			ClearEcho( seat );
		}
	}

	/// <summary>Takes away the answer to a ping on a seat's waters.</summary>
	public void ClearEcho( int seat )
	{
		_echoes[seat] = null;
		if ( _marks[seat].IsValid() )
		{
			_marks[seat].ShowEcho( null );
		}
	}

	// After a rebuild (a changed layout), which took the plane with it, the scout circles on over the new place of its area.
	private void RestoreScouts()
	{
		for ( var attacker = 0; attacker < 2; attacker++ )
		{
			if ( _stations[attacker] is { } station )
			{
				station.Patrol = PatrolOver( 1 - attacker, station.Cells, Vector3.Forward, -ScoutPatrol.StationLap, ScoutPatrol.StationLap );
				station.Flyer = OrderFlyer.Plane( _fx, station.Patrol.At, float.PositiveInfinity, scout: true );
			}
		}
	}

	/// <summary>The cruiser of <paramref name="seat"/> has launched its scout (or has it again): the plane on its catapult goes or comes back.</summary>
	internal void SetScoutAway( int seat, bool away )
	{
		_scoutAway[seat] = away;
		foreach ( var ship in seat == MatchSession.HumanSeat ? _ownShips : _enemyShips )
		{
			ship.ScoutAboard = !away;
		}
	}

	/// <summary>Shows what an aimed order would hit in enemy waters; null cells take the marks away. <paramref name="range"/>: how far a sonar hears,
	/// <paramref name="rings"/>: the cells each distance from 1 on would mean, <paramref name="reach"/>: the cells a bracket gets to if it keeps hitting.</summary>
	public void SetOrderAim( FleetOrder order, IReadOnlyList<Coord> cells, IReadOnlyList<Coord> open, int range = 0, IReadOnlyList<Coord> reach = null, IReadOnlyList<List<Coord>> rings = null )
	{
		if ( _marks[MatchSession.AiSeat] is not { } marks || !marks.IsValid() )
		{
			return;
		}

		if ( order is null || cells is null )
		{
			marks.HideAim();
		}
		else
		{
			marks.ShowAim( order, cells, open, range, reach, rings );
		}
	}

	/// <summary>Frames the enemy cells the tutorial asks for. Null or empty for none.</summary>
	public void SetGuide( IReadOnlyList<Coord> cells )
	{
		if ( _marks[MatchSession.AiSeat] is { } marks && marks.IsValid() )
		{
			marks.ShowGuide( cells );
		}
	}

	/// <summary>Marks the water around the player's own ship that gives <paramref name="kind"/>, breathing slowly. Null or a sunk ship takes the mark away.</summary>
	public void ShowOrderShip( OrderKind? kind )
	{
		var ship = kind is { } k ? _ownShips.FirstOrDefault( s => s.Placement.ClassId == FleetOrders.ClassOf( k ) && !s.IsSunk ) : null;
		if ( ship is null )
		{
			if ( _orderShip.IsValid() )
			{
				_orderShip.Hide();
			}

			return;
		}

		if ( !_orderShip.IsValid() )
		{
			_orderShip = WaterMark.Create( OwnZone, "Order ship" );
		}

		var cells = ship.Placement.Cells;
		var (first, last) = (cells[0], cells[^1]);
		var light = SettingsStore.Current.ReduceMotion ? 1f : 0.85f + (0.15f * MathF.Sin( Time.Now * 4f ));
		var pick = PaletteColors.Of( PaletteRole.Pick );
		var color = pick * pick * (1.7f * light); // squared: sunlit water washes the plain colour out
		_orderShip.Show( MarkShape.Cell, (first.X + last.X) * 0.5f, (first.Y + last.Y) * 0.5f, color.WithAlpha( 1f ), 0, Math.Abs( last.X - first.X ) + 1, Math.Abs( last.Y - first.Y ) + 1 );
	}

	/// <summary>Numbers the cells marked for a rapid fire.</summary>
	public void SetOrderNumbers( IReadOnlyList<Coord> cells )
	{
		if ( _marks[MatchSession.AiSeat] is { } marks && marks.IsValid() )
		{
			marks.ShowNumbers( cells );
		}
	}

	/// <summary>
	/// Where an order leaves from. The player's leaves its own ship. The enemy's leaves the exact middle of the quarter it gives away, never
	/// the ship's cell; without a quarter it leaves the middle of the grid, as every enemy shell does.
	/// </summary>
	public (Vector3 Point, Vector3 Forward, ShipView Ship) OrderOrigin( OrderGiven order )
	{
		if ( order.Attacker == MatchSession.HumanSeat )
		{
			var id = FleetOrders.ClassOf( order.Order.Kind );
			var ship = _ownShips.FirstOrDefault( s => s.Placement.ClassId == id );
			return ship is null ? (OwnZone.WorldPosition, Vector3.Forward, null) : (ship.WorldPosition, ship.WorldRotation.Forward, ship);
		}

		var middle = order.Quarter is { } q ? QuarterMiddle( EnemyZone, q ) : EnemyZone.WorldPosition;
		return (middle, (OwnZone.WorldPosition - middle).WithZ( 0 ).Normal, null);
	}

	/// <summary>True over an island cell of either zone.</summary>
	internal bool IsLandAt( Vector3 at ) => (OwnZone.TryWorldToCell( at, out var c ) || EnemyZone.TryWorldToCell( at, out c )) && _grid.IsLand( c );

	/// <summary>Lights the floats around the quarter an order gave away, in the zone of the seat that gave it.</summary>
	public void LightQuarter( int seat, int quarter )
	{
		if ( _lampQuarter[seat] == quarter || TornDown || ZoneOf( seat ) is not { } zone || !zone.IsValid() )
		{
			return;
		}

		_lampQuarter[seat] = quarter;
		ShowLamps( seat, zone, quarter );
	}

	/// <summary>Puts the lamps in <paramref name="seat"/>'s zone out: the other player has shot since.</summary>
	public void LampsOut( int seat )
	{
		if ( _lampQuarter[seat] is null || ZoneOf( seat ) is not { } zone || !zone.IsValid() )
		{
			return;
		}

		_lampQuarter[seat] = null;
		zone.Components.Get<FloatGrid>().LampsOut();
		ApplyLampOutlines();
	}

	internal void PresentOrder( OrderGiven order ) => OrderPresented?.Invoke( order );

	internal void PresentScan( ScanResolved scan )
	{
		// Cells already hit when the plane passed are part of the count, so only later hits lower it.
		var grid = GridOf( scan.Defender );
		var hit = scan.Area.Cells.Count( c => grid.Get( c ) is CellMark.Hit or CellMark.Sunk );
		_scans[scan.Defender] = new ScanState { Cells = scan.Area.Cells, Left = scan.Area.Count - hit };
		ShowScan( scan.Defender );
		ScanPresented?.Invoke( scan );
	}

	internal void PresentSonar( SonarResolved sonar )
	{
		_echoes[sonar.Defender] = sonar.Echoes[0];
		_echoTurns[sonar.Defender] = EchoTurns;
		_marks[sonar.Defender].ShowEcho( sonar.Echoes[0] );
		SonarPresented?.Invoke( sonar );
	}

	/// <summary>A muzzle flash inside the fog of the enemy zone: the banks light up from within, the ship stays unseen.</summary>
	internal void FogFlash( Vector3 at, float seconds, float radiusCells )
	{
		if ( Fog is null )
		{
			return;
		}

		var go = new GameObject( true, "Fog flash" );
		go.Parent = _fx;
		go.WorldPosition = at;
		var glow = go.AddComponent<FadingGlow>();
		glow.Seconds = seconds;
		Fog.AddGlow( go, () => glow.IsValid() ? glow.Level : 0f, new Color( 2.8f, 1.7f, 0.7f ), radiusCells, 0.9f );
	}

	/// <summary>Lights the enemy zone's fog around a moving object.</summary>
	internal void LightFog( GameObject source, Func<float> level, Color color, float radiusCells, float strength ) => Fog?.AddGlow( source, level, color, radiusCells, strength );

	private void BuildOrderMarks()
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			var zone = ZoneOf( seat );
			_marks[seat] = zone.AddComponent<OrderMarks>();
			_marks[seat].Zone = zone;
			_lampOutline[seat] = null;
		}
	}

	// After a rebuild of the view (a changed layout) the scans and lamps of the running match come back.
	private void RestoreOrderMarks()
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			ShowScan( seat );
			_marks[seat].ShowEcho( _echoes[seat] );
			if ( _lampQuarter[seat] is { } quarter )
			{
				ShowLamps( seat, ZoneOf( seat ), quarter );
			}
		}

		RestoreScouts();
	}

	private void ShowScan( int seat )
	{
		if ( _scans[seat] is { } scan && _marks[seat].IsValid() )
		{
			_marks[seat].ShowScan( scan.Cells, scan.Left );
		}
	}

	private void CountDownScan( ShotResolved shot )
	{
		if ( shot.Result.Outcome is ShotOutcome.Hit or ShotOutcome.Sunk && _scans[shot.Defender] is { Left: > 0 } scan && scan.Cells.Contains( shot.Target ) )
		{
			scan.Left--;
			ShowScan( shot.Defender );
		}
	}

	private void ShowLamps( int seat, ZoneFrame zone, int quarter )
	{
		var floats = zone.Components.Get<FloatGrid>();
		floats.LightLamps( FloatGridMath.QuarterLamps( zone.GridMath, _grid, quarter ) );
		if ( seat == MatchSession.AiSeat )
		{
			// A few lights are enough for the fog: one on every second cell of the outline.
			foreach ( var (x, y) in FloatGridMath.QuarterLamps( zone.GridMath, _grid, quarter ).Where( ( _, i ) => i % 2 == 0 ) )
			{
				var go = new GameObject( true, "Lamp glow" );
				go.Parent = _fx;
				go.WorldPosition = zone.WorldPosition + new Vector3( x, y, 0 );
				var life = go.AddComponent<LampGlow>();
				life.Floats = floats;
				Fog?.AddGlow( go, () => floats.IsValid() ? floats.LampLevel : 0f, new Color( 2.4f, 1.3f, 0.45f ), 1.1f, 0.4f );
			}
		}

		ApplyLampOutlines();
	}

	// The high-contrast grid doesn't rely on small lights: it adds a plain outline of the quarter while they are lit.
	private void ApplyLampOutlines()
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			var zone = ZoneOf( seat );
			if ( _grid is null || !zone.IsValid() )
			{
				continue;
			}

			if ( _lampQuarter[seat] is { } quarter && SettingsStore.Current.HighContrastGrid )
			{
				var (origin, w, h) = Quarters.Area( quarter, _grid );
				_lampOutline[seat] ??= WaterMark.Create( zone, "Quarter outline" );
				_lampOutline[seat].Show( MarkShape.Frame, origin.X + ((w - 1) * 0.5f), origin.Y + ((h - 1) * 0.5f), new Color( 1f, 0.72f, 0.25f ), 0, w, h );
			}
			else if ( _lampOutline[seat].IsValid() )
			{
				_lampOutline[seat].Hide();
			}
		}
	}

	private Vector3 QuarterMiddle( ZoneFrame zone, int quarter )
	{
		var (origin, w, h) = Quarters.Area( quarter, _grid );
		return WaterMark.At( zone, origin.X + ((w - 1) * 0.5f), origin.Y + ((h - 1) * 0.5f) );
	}
}

/// <summary>Removes the fog glow of a lamp once the lamps are out.</summary>
internal sealed class LampGlow : Component
{
	private bool _lit;

	/// <summary>The floats whose lamps are followed.</summary>
	public FloatGrid Floats { get; set; }

	protected override void OnUpdate()
	{
		var on = Floats.IsValid() && Floats.LampLevel > 0f;
		if ( _lit && !on )
		{
			GameObject.Destroy();
		}

		_lit |= on;
	}
}
