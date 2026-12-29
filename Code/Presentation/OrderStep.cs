using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// One fleet order on screen (GDD §4.4): it leaves its ship (the enemy's leaves the fog at the middle of the quarter it gives away), runs
/// along its cells, and the shots the rules resolved land one after the other. Times come from <see cref="OrderTiming"/>. Like a
/// <see cref="VolleyStep"/> it only shows a decided result; with cinematics Off everything is there at once.
/// </summary>
public sealed class OrderStep : IPresentationStep
{
	private const float PlaneHeight = 1500f;

	// The take-off, in ship units (tools/blender/carrier.py: bow at 3577) and seconds of Full.
	private const float DeckEnd = 3540f;
	private const float DeckSpot = 1650f;
	private const float DeckSpacing = 330f;
	private const float DeckAcceleration = 4200f;
	private const float DeckInterval = 0.22f;

	// The catapult shot of the scout: engine run-up, then along the rail.
	private const float CatapultWait = 0.3f;
	private const float CatapultShot = 0.4f;
	private const float CatapultRail = 190f;

	// The launch camera needs this long to get to the ship; the planes wait on deck for it.
	private const float CameraLeadIn = 1.3f;

	private readonly BattlefieldView _view;
	private readonly OrderGiven _order;
	private readonly EmplacementsActed _acted;
	private readonly Coord[] _cells; // what the order still reaches; a scout that is shot down was on its way to all of them
	private readonly ScanResolved _scan;
	private readonly SonarResolved _sonar;
	private readonly List<ShotSequence> _shots;
	private readonly CinematicsMode _mode;
	private readonly bool _launchCamera;
	private readonly int _generation;
	private readonly List<OrderFlyer> _flyers = new();
	private readonly List<(float At, Action Do)> _beats = new();
	private float _t;
	private bool _started;
	private bool _announced;
	private bool _lit;
	private bool _scanShown;
	private bool _sonarShown;
	private bool _stopShown;
	private bool _actedShown;
	private bool _jamShown;
	private bool _finished;
	private float _lead;
	private OrderFlyer _scout;
	private ScoutPatrol _patrol;

	/// <summary>
	/// Creates the step for an order with the shots it led to, the scan of a spotter plane or the answer to a <paramref name="sonar"/>. <paramref name="acted"/> are the emplacements
	/// that acted against it, or null; they can leave it without either.
	/// </summary>
	public OrderStep( BattlefieldView view, OrderGiven order, EmplacementsActed acted, List<ShotSequence> shots, ScanResolved scan, CinematicsMode mode, bool launchCamera = false, SonarResolved sonar = null )
	{
		_launchCamera = launchCamera;
		_view = view;
		_generation = view.Generation;
		_order = order;
		_acted = acted;
		_cells = acted is { CellsLeft.Length: > 0 } ? acted.CellsLeft : order.Cells;
		_shots = shots;
		foreach ( var shot in shots )
		{
			shot.OfOrder = true;
		}

		_scan = scan;
		_sonar = sonar;
		_mode = mode;
		Timeout = OrderTiming.Timeout( order.Order.Kind ) + (shots.Any( s => s.Sinks ) ? ShotTiming.SinkingTimeout : 0f) + (launchCamera ? CameraLeadIn : 0f);
	}

	/// <summary>True if the camera goes along with the launch of <paramref name="order"/>: the player's own aircraft, Full cinematics and not switched off. A locked camera goes too, and comes back to its view.</summary>
	public static bool HasLaunchCamera( OrderGiven order, CinematicsMode mode ) => order.Attacker == MatchSession.HumanSeat
		&& order.Order.Kind is (OrderKind.AirStrike or OrderKind.SpotterPlane)
		&& mode == CinematicsMode.Full
		&& SettingsStore.Current is { LaunchCamera: true, ReduceMotion: false }
		&& TacticalCamera.Current is { OverviewHeld: false };

	/// <summary>The order shown.</summary>
	public OrderGiven Order => _order;

	/// <inheritdoc />
	public float Timeout { get; }

	private OrderKind Kind => _order.Order.Kind;

	private bool ShotDown => Kind == OrderKind.SpotterPlane && _acted is { CellsLeft.Length: 0 };

	private ShotRole Role => _order.Attacker == MatchSession.HumanSeat ? ShotRole.Outgoing : ShotRole.Incoming;

	private bool Gone => !_view.IsValid() || _view.TornDown || _view.Generation != _generation;

	private float Speed => ShotTiming.Scale( _mode ) <= 0f ? 1f : 1f / ShotTiming.Scale( _mode );

	/// <inheritdoc />
	public bool Update( float dt )
	{
		if ( Gone )
		{
			return true;
		}

		if ( !_started )
		{
			_started = true;
			Announce();
			Plan();
		}

		_t += dt;
		for ( var i = _beats.Count - 1; i >= 0; i-- )
		{
			if ( _beats[i].At <= _t )
			{
				var act = _beats[i].Do;
				_beats.RemoveAt( i );
				act();
			}
		}

		var done = _t >= End();
		foreach ( var s in _shots )
		{
			done &= s.Update( dt );
		}

		_finished = done;
		return done;
	}

	/// <inheritdoc />
	public void Complete()
	{
		if ( Gone )
		{
			return;
		}

		Announce();
		Light();
		ShowJammed();
		ShowScan();
		ShowSonar();
		ShowActed();
		foreach ( var s in _shots )
		{
			s.Complete();
		}

		ShowStop();

		if ( !_finished )
		{
			TacticalCamera.Current?.CancelFollow();

			// Skipped: nothing stays in the air, except the scout, which has its turn over the area still ahead.
			_finished = true;
			_beats.Clear();
			foreach ( var f in _flyers.Where( f => f.IsValid() && (f != _scout || ShotDown) ) )
			{
				f.GameObject.Destroy();
			}

			if ( _scout.IsValid() && !ShotDown )
			{
				_scout.SkipTo( _patrol.LapEnd );
			}
		}
	}

	private float End() => _lead + (_sonar is not null ? OrderTiming.Total( Kind, 0, _mode ) : _scan is not null || ShotDown ? OrderTiming.Total( OrderKind.SpotterPlane, 0, _mode )
		: _shots.Count > 0 ? ShotTiming.Fire( _mode )
		: Kind is OrderKind.AirStrike or OrderKind.Torpedo ? OrderTiming.Total( Kind, _cells.Max( IndexOf ) + 1, _mode ) : 0f);

	private void Announce()
	{
		if ( !_announced )
		{
			_announced = true;
			_view.PresentOrder( _order );
			if ( Kind == OrderKind.SpotterPlane )
			{
				_view.SetScoutAway( _order.Attacker, true );
			}
		}
	}

	private void Light()
	{
		if ( !_lit && _order.Quarter is { } quarter )
		{
			_lit = true;
			_view.LightQuarter( _order.Attacker, quarter );
		}
	}

	// Instead of the lamps: the attacker's own station keeps the order off the air.
	private void ShowJammed()
	{
		if ( !_jamShown && _order.Jammer is { } station )
		{
			_jamShown = true;
			_view.PresentJammed( _order.Attacker, station, _mode != CinematicsMode.Off );
		}
	}

	private void ShowScan()
	{
		if ( !_scanShown && _scan is not null )
		{
			_scanShown = true;
			_view.PresentScan( _scan );
		}
	}

	private void ShowSonar()
	{
		if ( !_sonarShown && _sonar is not null )
		{
			_sonarShown = true;
			_view.PresentSonar( _sonar );
			if ( _sonar.Echoes[0] is { Distance: not null } echo )
			{
				BattleAudio.Current?.OrderCue( SoundIds.SonarEcho, _view.CellWorld( Defender, echo.Cell ), Role, ShotBeat.Miss );
				CaptionBus.Show( CaptionKind.SonarEcho );
			}
		}
	}

	private void ShowActed()
	{
		if ( !_actedShown && _acted is not null )
		{
			Light(); // a coastal battery turns to the quarter; both are due at the same moment
			_actedShown = true;
			_view.PresentActed( _acted, Kind == OrderKind.SpotterPlane, _mode != CinematicsMode.Off );
		}
	}

	// A torpedo that hit, or that a net caught: where it stopped, and the cells behind that stay unknown.
	private void ShowStop()
	{
		var hit = _shots.FirstOrDefault( s => s.Shot.Result.Outcome != ShotOutcome.Miss );
		if ( _stopShown || Kind != OrderKind.Torpedo || (hit is null && _cells.Length == _order.Cells.Length) )
		{
			return;
		}

		_stopShown = true;
		var stop = hit?.Shot.Target ?? _cells.MaxBy( IndexOf );
		var last = IndexOf( stop );
		_view.MarksOf( Defender ).ShowStop( _order.Order, stop, _order.Cells.Where( c => IndexOf( c ) > last ).ToList() );
	}

	private void Plan()
	{
		if ( _mode == CinematicsMode.Off )
		{
			Light();
			ShowJammed();
			ShowActed();
			ShowScan();
			ShowSonar();
			foreach ( var s in _shots )
			{
				s.Delay = 0f;
			}

			return;
		}

		if ( _launchCamera && _view.OrderOrigin( _order ).Ship is not null && TacticalCamera.Current is not null )
		{
			_lead = CameraLeadIn;
		}

		_beats.Add( (_lead + (0.5f * ShotTiming.Scale( _mode )), Light) );
		_beats.Add( (_lead + (0.5f * ShotTiming.Scale( _mode )), ShowJammed) );
		if ( _acted is not null )
		{
			// The guns open up when the planes come in, a net shows when the torpedo is in it, a listening post when the order is given.
			var kinds = _acted.Acting.Select( e => e.Kind ).ToList();
			var at = kinds.Contains( EmplacementKind.TorpedoNet ) ? float.PositiveInfinity // PlanTorpedo knows when
				: kinds.Contains( EmplacementKind.AntiAir ) ? OrderTiming.Launch( Kind, _mode )
				: 0.5f * ShotTiming.Scale( _mode );
			_beats.Add( (_lead + at, ShowActed) );
		}

		switch ( Kind )
		{
			case OrderKind.AirStrike:
				PlanAirStrike();
				break;
			case OrderKind.SpotterPlane:
				PlanScan();
				break;
			case OrderKind.Torpedo:
				PlanTorpedo();
				break;
			case OrderKind.Sonar:
				PlanSonar();
				break;
			default:
				PlanGuns();
				break;
		}
	}

	private bool Acts( EmplacementKind kind ) => _acted is not null && _acted.Acting.Any( e => e.Kind == kind );

	// The batteries fire at the planes as long as they are over the zone: tracers all the time, a shell going off among them now and then.
	private void PlanBarrage( float from, float until, FlightPath target )
	{
		const float Interval = 0.09f;
		foreach ( var gun in _acted.Acting.Where( e => e.Kind == EmplacementKind.AntiAir ) )
		{
			var muzzle = _view.StandOf( Defender, gun.Cell ) + new Vector3( 0, 0, 320f );
			for ( var i = 0; from + (i * Interval) < until; i++ )
			{
				var (at, round) = (from + (i * Interval), i);
				_beats.Add( (at, () =>
				{
					var aim = target( at + 0.12f );
					_view.Fx.Tracer( muzzle, aim + (Vector3.Random * 420f) );
					if ( round % 3 == 0 )
					{
						_view.Fx.Flak( aim + (Vector3.Random * 700f) );
					}

					if ( round % 6 == 3 )
					{
						_view.Fx.Flash( muzzle, new Color( 1f, 0.7f, 0.35f ) * 3f, 1800f, 0.25f );
						if ( Defender == MatchSession.AiSeat )
						{
							_view.FogFlash( muzzle, 0.4f, 1.2f );
						}
					}
				}) );
			}
		}
	}

	// A scout is hit on the first quarter of its lap.
	private float ShotDownAt => _lead + OrderTiming.Launch( Kind, _mode ) + (OrderTiming.Scan( _mode ) * 0.25f);

	// ------------------------------------------------------------------ guns

	private void PlanGuns()
	{
		var (from, _, ship) = _view.OrderOrigin( _order );
		var stagger = OrderTiming.Stagger( Kind, _mode );
		for ( var i = 0; i < _shots.Count; i++ )
		{
			var shot = _shots[i];
			shot.Delay = i * stagger;
			if ( ship is not null )
			{
				shot.Gun = new BattlefieldView.ShotLaunch( ship.Muzzle( i ), ship, true );
			}
			else if ( Kind is OrderKind.Broadside or OrderKind.Bracket )
			{
				// The guns stay unseen: the fog lights up where they fired.
				var muzzle = from + new Vector3( 0, (i - ((_shots.Count - 1) * 0.5f)) * 420f, 420f );
				shot.Gun = new BattlefieldView.ShotLaunch( muzzle, null, true );
				_beats.Add( (shot.Delay, () => _view.FogFlash( muzzle, 0.7f, 3.2f )) );
			}
		}
	}

	// ------------------------------------------------------------------ sonar

	// The rings run out over the water from the pinged cell; the answer shows once they have.
	private void PlanSonar()
	{
		var at = _view.CellWorld( Defender, _order.Order.Aim );
		_beats.Add( (0f, () =>
		{
			_view.Fx.Ping( at );
			BattleAudio.Current?.OrderCue( SoundIds.SonarPing, at, Role, ShotBeat.Miss );
			CaptionBus.Show( CaptionKind.Sonar );
		}) );
		_beats.Add( (OrderTiming.Listen( _mode ), ShowSonar) );
	}

	// ------------------------------------------------------------------ lines

	private int Defender => 1 - _order.Attacker;

	private ZoneFrame Target => _view.ZoneOf( Defender );

	private int IndexOf( Coord c ) => (_order.Order.Rotation & 3) switch
	{
		0 => c.X,
		1 => c.Y,
		2 => Target.Columns - 1 - c.X,
		_ => Target.Rows - 1 - c.Y,
	};

	private Vector3 EdgeStart( float outside )
	{
		var (column, row) = _view.MarksOf( Defender ).EdgePoint( _order.Order, outside );
		return WaterMark.At( Target, column, row );
	}

	// Paths of planes are written in seconds of Full; Short flies them faster.
	private void PlanAirStrike()
	{
		var launch = OrderTiming.Launch( Kind, CinematicsMode.Full );
		var fall = OrderTiming.BombFall( _mode );
		var run = WaterMark.Along( _order.Order.Rotation );
		var side = new Vector3( -run.y, run.x, 0 );
		var speed = OrderTiming.PlaneSpeed * Target.CellSize;
		var start = EdgeStart( OrderTiming.PlaneLeadIn + 0.5f ) + new Vector3( 0, 0, PlaneHeight );
		var over = launch + ((OrderTiming.PlaneLeadIn + _cells.Max( IndexOf ) + 1f) / OrderTiming.PlaneSpeed);
		var (from, forward, ship) = _view.OrderOrigin( _order );
		from += new Vector3( 0, 0, 80f );

		// A damaged carrier covers fewer cells and sends fewer planes.
		var count = Math.Clamp( (_order.Cells.Length + 1) / 2, 3, 5 );
		var paths = new FlightPath[count];
		for ( var i = 0; i < count; i++ )
		{
			// A wedge: the leader, then pairs further back, out and up.
			var pair = (i + 1) / 2;
			var slot = start + (side * (i % 2 == 0 ? -420f : 420f) * pair) - (run * 420f * pair) + new Vector3( 0, 0, 60f * pair );
			var release = i * DeckInterval;
			var spot = DeckSpot - (i * DeckSpacing);
			var lift = ship is null ? release : release + MathF.Sqrt( 2f * (DeckEnd - spot) / DeckAcceleration );
			var liftSpeed = ship is null ? 1500f : DeckAcceleration * (lift - release);
			var air = launch - lift;

			Vector3 Path( float t )
			{
				if ( t >= launch )
				{
					var away = MathF.Max( 0f, t - over );
					return slot + (run * speed * (t - launch)) + new Vector3( 0, 0, 500f * away * away );
				}

				var (a, ahead) = (from, forward);
				if ( ship.IsValid() )
				{
					var bow = OnDeck( ship, DeckEnd, 0f );
					(a, ahead) = (bow.Position, bow.Rotation.Forward);
				}

				return Curve( a, a + (ahead * liftSpeed * air * 0.33f) + new Vector3( 0, 0, 120 ), slot - (run * speed * air * 0.33f), slot, Math.Clamp( (t - lift) / air, 0f, 1f ) );
			}

			// Down the middle of the flight deck, one after the other; the tail comes up as the plane gathers speed.
			Transform? Roll( float t )
			{
				if ( t >= lift || !ship.IsValid() )
				{
					return null;
				}

				var rolled = MathF.Max( 0f, t - release );
				var tail = 1f - Math.Clamp( rolled / (0.6f * (lift - release)), 0f, 1f );
				return OnDeck( ship, spot + (0.5f * DeckAcceleration * rolled * rolled), OrderFlyer.TailDown * tail );
			}

			paths[i] = t => Path( (t - _lead) * Speed );
			_flyers.Add( OrderFlyer.Plane( _view.EffectsRoot, paths[i], _lead + ((over + 3.5f) / Speed), scout: false, ship is null ? null : t => Roll( (t - _lead) * Speed ), ship is null ? release / Speed : 0f ) );
		}

		if ( ship is null )
		{
			_view.FogFlash( from, 0.8f, 1.6f );
		}
		else if ( _lead > 0f )
		{
			// Beside the flight deck, looking at the middle of the formation: down the deck first, then after the planes as they climb away.
			TacticalCamera.Current.Follow( t =>
			{
				var k = Math.Clamp( (t - _lead) / 2.4f, 0f, 1f );
				k = k * k * (3f - (2f * k));
				var planes = _flyers.Where( f => f.IsValid() ).ToList();
				var middle = planes.Count == 0 ? Beside( ship, Vector3.Zero ) : planes.Aggregate( Vector3.Zero, ( sum, f ) => sum + f.WorldPosition ) / planes.Count;
				return (Beside( ship, new Vector3( -1100f + (1500f * k), 1250f, 1650f + (500f * k) ) ), middle);
			}, CameraLeadIn, _lead + 2.4f );
		}

		_beats.Add( (_lead, () => BattleAudio.Current?.OrderCue( SoundIds.PlaneFlyBy, from, Role )) );
		_beats.Add( (_lead + ((launch - 0.5f) / Speed), () => BattleAudio.Current?.OrderCue( SoundIds.PlaneFlyBy, start, Role )) );
		for ( var i = 0; i < _shots.Count; i++ )
		{
			var shot = _shots[i];
			var plane = paths[i % 3]; // the leader and the first pair fly over the line itself
			var arrival = _lead + OrderTiming.Arrival( Kind, IndexOf( shot.Shot.Target ), _mode );
			shot.Delay = arrival;
			shot.Delivery = ShotDelivery.Carried;
			var to = _view.CellWorld( Defender, shot.Shot.Target );
			_beats.Add( (arrival - fall, () =>
			{
				var release = plane( arrival - fall ) - new Vector3( 0, 0, 40 );
				_flyers.Add( OrderFlyer.Bomb( _view.EffectsRoot, t =>
				{
					var k = Math.Clamp( t / fall, 0f, 1.1f );
					return Vector3.Lerp( release, to, k, false ).WithZ( release.z.LerpTo( to.z, k * k, false ) );
				}, fall ) );
			}) );
		}

		if ( Acts( EmplacementKind.AntiAir ) )
		{
			// Those shot down are the last of the wedge, once every bomb is on its way; the others break off.
			var off = _lead + (over / Speed);
			PlanBarrage( _lead + (launch / Speed), off + 0.4f, paths[0] );
			var cut = _order.Cells.Length - _cells.Length;
			var lost = Math.Clamp( (int)MathF.Ceiling( count * cut / (float)_order.Cells.Length ), 0, count - 1 );
			for ( var i = 0; i < lost; i++ )
			{
				_flyers[count - 1 - i].ShootDown( off + 0.05f + (0.24f * i), _view, Role );
			}
		}

		if ( _shots.Count > 0 )
		{
			_beats.Add( (_shots.Min( s => s.Delay ) - fall, () => BattleAudio.Current?.OrderCue( SoundIds.BombFall, _view.CellWorld( Defender, _shots[0].Shot.Target ), Role )) );
		}
	}

	// A point of the ship without its rolling and pitching, so the camera stays calm.
	private static Vector3 Beside( ShipView ship, Vector3 shipSpace )
		=> ship.IsValid() ? ship.WorldPosition.WithZ( 0 ) + (Rotation.FromYaw( ship.WorldRotation.Yaw() ) * shipSpace) : shipSpace;

	// A plane with its main wheels at x on the centre line of the flight deck, its nose up by some degrees.
	private static Transform OnDeck( ShipView ship, float x, float noseUp )
		=> OrderFlyer.Standing( ship.PointToWorld( new Vector3( x, 0, ShipAssets.FlightDeck ) ), ship.WorldRotation, noseUp );

	// The scout leaves the cruiser's catapult and circles the scanned area. The count shows when the first lap is closed; the plane stays
	// on station until its side has the turn again (BattlefieldView.RecallScout).
	private void PlanScan()
	{
		var launch = _lead + OrderTiming.Launch( Kind, _mode );
		var cells = _order.Cells;
		var (from, forward, ship) = _view.OrderOrigin( _order );
		var catapult = ship is null ? null : ShipAssets.Catapult( "cruiser" );
		from += new Vector3( 0, 0, 60f );
		var run = (_view.MiddleOf( Defender, cells ) - from).WithZ( 0 ).Normal;
		var patrol = _view.PatrolOver( Defender, cells, run, launch, OrderTiming.Scan( _mode ) );
		var shot = _lead + (CatapultWait / Speed);
		var lift = catapult is null ? _lead : shot + (CatapultShot / Speed);
		var air = launch - lift;

		Transform Rail( float along )
		{
			var (at, yaw) = catapult.Value;
			var turn = Rotation.FromYaw( yaw );
			return new Transform( ship.PointToWorld( at + (turn.Forward * along) ), ship.WorldRotation * turn );
		}

		Vector3 Path( float t )
		{
			if ( t >= launch )
			{
				return patrol.At( t );
			}

			var (a, ahead) = (from, forward);
			if ( catapult is not null && ship.IsValid() )
			{
				var end = Rail( CatapultRail );
				(a, ahead) = (end.Position, end.Rotation.Forward);
			}

			return Curve( a, a + (ahead * 2200f) + new Vector3( 0, 0, 250 ), patrol.Entry - (run * patrol.EntrySpeed * air * 0.33f), patrol.Entry, Math.Clamp( (t - lift) / air, 0f, 1f ) );
		}

		Transform? OnRail( float t )
		{
			if ( t >= lift || !ship.IsValid() )
			{
				return null;
			}

			var k = Math.Clamp( (t - shot) * Speed / CatapultShot, 0f, 1f );
			return Rail( CatapultRail * k * k );
		}

		_patrol = patrol;
		_scout = OrderFlyer.Plane( _view.EffectsRoot, Path, float.PositiveInfinity, scout: true, catapult is null ? null : OnRail );
		_flyers.Add( _scout );
		if ( ShotDown )
		{
			PlanBarrage( launch, ShotDownAt + 0.1f, Path );
			_scout.ShootDown( ShotDownAt, _view, Role );
		}
		else
		{
			_view.StationScout( _order.Attacker, cells, patrol, _scout );
		}

		if ( ship is null )
		{
			_view.FogFlash( from, 0.7f, 1.4f ); // the catapult charge
		}
		else
		{
			_beats.Add( (shot, () =>
			{
				if ( ship.IsValid() )
				{
					_view.Fx.Steam( catapult is null ? from : Rail( 0f ).Position, 0.35f );
					ship.Float.Kick( 0.25f );
				}
			}) );
			if ( _lead > 0f )
			{
				// From high behind the catapult, looking the way it fires, then a little way after the plane.
				var scout = _scout;
				var (spot, yaw) = catapult ?? (new Vector3( -692f, 0f, 200f ), -62f);
				var fires = Rotation.FromYaw( yaw ).Forward;
				TacticalCamera.Current.Follow( t =>
				{
					var deck = Beside( ship, spot );
					var plane = scout.IsValid() ? scout.WorldPosition : deck;
					var k = Math.Clamp( (t - shot) / 0.6f, 0f, 1f );
					var along = (plane - deck) * k;
					return (Beside( ship, spot - (fires * 1900f) + new Vector3( 0, 0, 1250f ) ) + (along * 0.55f) + new Vector3( 0, 0, along.Length * 0.2f ), deck + along);
				}, CameraLeadIn, lift + 1.2f );
			}
		}

		_beats.Add( (shot, () => BattleAudio.Current?.OrderCue( SoundIds.PlaneFlyBy, from, Role )) );
		_beats.Add( (launch, () => BattleAudio.Current?.OrderCue( SoundIds.PlaneFlyBy, patrol.Entry, Role )) );
		_beats.Add( (patrol.LapEnd, ShowScan) );
	}

	// One torpedo all the way: out of the tube, to the chosen edge and down the line.
	private void PlanTorpedo()
	{
		var run = WaterMark.Along( _order.Order.Rotation );
		var (from, forward, ship) = _view.OrderOrigin( _order );
		var outside = OrderTiming.TorpedoLeadIn + 0.5f;
		var entry = EdgeStart( outside );
		var toward = (entry - from).WithZ( 0 ).Normal;
		var ahead = ship is null ? toward : forward.WithZ( 0 ).Normal;
		if ( ship is not null )
		{
			// The stern tubes, if the bow points the other way.
			ahead *= Vector3.Dot( ahead, toward ) < 0f ? -1f : 1f;
			from += ahead * ship.Placement.Length * 0.4f * Target.CellSize;
		}

		var track = new TorpedoTrack( Target, from, ahead, entry, run, outside );
		var early = (OrderTiming.TorpedoTransit - track.Transit) / Speed; // the times allow for the longest way

		// A burst of air at the tube.
		_view.Fx.Boil( from );
		if ( ship is null )
		{
			_view.FogFlash( from, 0.6f, 1.1f );
		}

		BattleAudio.Current?.OrderCue( SoundIds.TorpedoLaunch, from, Role );
		foreach ( var shot in _shots )
		{
			shot.Delay = OrderTiming.Arrival( Kind, IndexOf( shot.Shot.Target ), _mode ) - early;
			shot.Delivery = ShotDelivery.Carried;
			shot.Silent = true;
		}

		var hit = _shots.FirstOrDefault( s => s.Shot.Result.Outcome != ShotOutcome.Miss );
		var last = hit is not null ? IndexOf( hit.Shot.Target ) : _cells.Max( IndexOf );
		var caught = hit is null && Acts( EmplacementKind.TorpedoNet );
		var end = OrderTiming.Arrival( Kind, last, _mode ) - early + (hit is null && !caught ? 0.35f / Speed : 0f);
		var torpedo = OrderFlyer.Torpedo( _view.EffectsRoot, t => track.At( t * Speed ), end, t => !_view.IsLandAt( track.At( t * Speed ) ) );
		_flyers.Add( torpedo );
		_view.LightFog( torpedo.GameObject, () => 1f, new Color( 1.5f, 1.9f, 2.1f ), 1.3f, 0.7f ); // its wake shines through the fog
		_beats.Add( (track.Transit / Speed, () => BattleAudio.Current?.OrderCue( SoundIds.TorpedoRun, entry, Role )) );
		if ( hit is not null || _cells.Length < _order.Cells.Length )
		{
			_beats.Add( (end, ShowStop) );
		}

		if ( Acts( EmplacementKind.TorpedoNet ) )
		{
			_beats.Add( (end, ShowActed) );
			if ( caught )
			{
				_beats.Add( (end, () =>
				{
					var at = _view.CellWorld( Defender, _cells.MaxBy( IndexOf ) );
					_view.Fx.NetCatch( at );
					BattleAudio.Current?.OrderCue( SoundIds.NetCatch, at, Role, ShotBeat.Hit );
					CaptionBus.Show( CaptionKind.TorpedoNet );
				}) );
			}
		}
	}

	private static Vector3 Curve( Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t )
	{
		var u = 1f - t;
		return (a * (u * u * u)) + (b * (3f * u * u * t)) + (c * (3f * u * t * t)) + (d * (t * t * t));
	}
}
