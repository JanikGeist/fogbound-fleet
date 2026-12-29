using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Settings;
using Schiffe.Presentation;

namespace Schiffe.Game;

/// <summary>
/// Runs a match vs AI in the battle scene: owns the <see cref="MatchSession"/> (Core match, fleet keepers, seats),
/// turns its events into <see cref="ShotSequence"/>s on the <see cref="PresentationQueue"/>, unlocks the player's
/// input only once everything is presented, drives the camera by turn and handles mouse input on the enemy zone.
/// UI (<c>Schiffe.UI</c>) reads the view-model members (phase, turn, hovered cell, feed, stats, boards); the placement UI
/// uses the placement API. Mouse and keyboard targeting on the enemy zone live here. Architecture §4.3, §5.4.
/// </summary>
public sealed partial class MatchDirector : Component
{
	/// <summary>Developer overlay (phase, seed, last volley) on top of the HUD: <c>schiffe_debug_hud 1</c>.</summary>
	[ConVar( "schiffe_debug_hud" )] public static bool DebugHud { get; set; }


	/// <summary>Start a match with <see cref="MatchLaunch.Take"/> when the scene starts.</summary>
	[Property] public bool AutoStart { get; set; } = true;

	/// <summary>Take rule sets and maps from the data assets (<c>Assets/data</c>); off falls back to the Core presets.</summary>
	[Property] public bool UseDataAssets { get; set; } = true;

	[Property] public BattlefieldView Battlefield { get; set; }

	[Property] public PresentationQueue Presentation { get; set; }

	[Property] public TacticalCamera CameraRig { get; set; }

	/// <summary>Applies time of day and weather; created with the director.</summary>
	public ConditionsDirector Conditions { get; private set; }

	private readonly List<ShotSequence> _volley = new();
	private readonly TurnCamera _turnCamera = new();
	private bool _finalShown;
	private bool _ownFleetShown;
	private bool _pendingStart;
	private SmokeRun _smoke;
	private Vector2 _lastMouse;
	private bool _keyboardTargeting;
	private Coord _keyboardCell;
	private MatchStats _stats;
	private TargetBoard _boardCache;

	/// <summary>Where rule sets and maps come from: the data assets by default, the Core presets as fallback.</summary>
	public IMatchContentSource ContentSource => UseDataAssets ? DataContentSource.Instance : PresetContentSource.Instance;

	/// <summary>The running match, or null before <see cref="StartMatch"/>.</summary>
	public IMatchSession Session { get; private set; }

	/// <summary>The online transport on this object (online matches only; null in a match vs AI).</summary>
	[Property] public MatchNet Net { get; set; }

	/// <summary>The online match state (names, timers, connection, verification), or null in a match vs AI.</summary>
	public OnlineMatchSession Online => Session?.Online;

	/// <summary>True while an online match, or the wait for its opponent, is what this scene runs.</summary>
	public bool IsOnline => Net?.Coordinator is not null;

	/// <summary>True while the local fleet can still be edited (not yet locked, online).</summary>
	public bool PlacementOpen => Phase == MatchPhase.Placement && !(Online?.LocalReady ?? false);

	/// <summary>The lessons of the tutorial match, or null in every other one.</summary>
	public TutorialGuide Tutorial => (Session as MatchSession)?.Tutorial;

	/// <summary>What finishing the lessons did to the player's progress, or null until then. The match itself is never reported.</summary>
	public Schiffe.Core.Progress.ProgressReport TutorialProgress { get; private set; }

	/// <summary>Settings of the running match.</summary>
	public MatchSetup Settings => Session?.Settings.Source;

	/// <summary>
	/// Cinematics of the shots shown now: the player's setting (reduce motion shortens Full), read live so a change in
	/// the pause menu applies to the next shot. A smoke run keeps the level its own setup asks for.
	/// </summary>
	public CinematicsMode Cinematics => _smoke is not null ? Settings.Cinematics : SettingsStore.EffectiveCinematics( SettingsStore.CinematicsMode );

	// ------------------------------------------------------------------ view-model (read by UI)

	/// <summary>Current phase (Setup if no match).</summary>
	public MatchPhase Phase => Session?.Phase ?? MatchPhase.Setup;

	/// <summary>Seat whose turn it is (-1 outside the battle).</summary>
	public int CurrentSeat => Session?.CurrentSeat ?? -1;

	/// <summary>True on the player's turn (even while the previous volley is still shown).</summary>
	public bool IsPlayerTurn => Phase == MatchPhase.Battle && CurrentSeat == MatchSession.HumanSeat && !(Online?.IsVerifying ?? false);

	/// <summary>The seat whose coastal battery fires on screen right now, or null. That is nobody's turn to look at.</summary>
	public int? BatteryFiring => _batteryShown ? _batterySeat : null;

	/// <summary>The banner's turn: <see cref="IsPlayerTurn"/>, but a broadside that a battery answers stays the turn of the side that gave it.</summary>
	public bool ShowsPlayerTurn => _batterySeat is { } seat && !_batteryShown ? seat != MatchSession.HumanSeat : IsPlayerTurn;

	/// <summary>True when the player may pick a target now.</summary>
	public bool IsInputUnlocked => Session?.IsInputUnlocked ?? false;

	/// <summary>
	/// True while the mouse may pick a cell: the camera has arrived in the view the player aims in (or in the held overview).
	/// Before that a click would land on whatever cell slides under the mouse. Keyboard aim names its cell and doesn't wait.
	/// </summary>
	public bool IsAimReady => CameraRig is null || (CameraRig.Arrived && (CameraRig.OverviewHeld || CameraRig.Preset == _turnCamera.AimPreset));

	/// <summary>True while the player has locked the battle camera in one framing.</summary>
	public bool IsCameraLocked => _turnCamera.Locked is not null;

	/// <summary>True while shots are being shown.</summary>
	public bool IsPresenting => Presentation is { IsIdle: false };

	/// <summary>The enemy cell being aimed at (under the mouse, or moved to with the arrow keys), if any.</summary>
	public Coord? HoveredCell { get; private set; }

	/// <summary>True if <see cref="HoveredCell"/> can be fired at (not shot before; land only in a match with emplacements).</summary>
	public bool HoveredTargetable { get; private set; }

	/// <summary>True if the aim comes from the keyboard rather than the mouse (the HUD shows the key hints).</summary>
	public bool KeyboardTargeting => _keyboardTargeting;

	/// <summary>The shot feed and ships afloat, as <b>presented</b> (never ahead of the picture).</summary>
	public BattleFeed Feed { get; private set; }

	/// <summary>True when it is the AI's turn and it is still "thinking" (before its volley is fired).</summary>
	public bool IsAiThinking => Phase == MatchPhase.Battle && CurrentSeat == MatchSession.AiSeat && !IsPresenting && Session.IsAwaitingShot && Online is null;

	/// <summary>True once the match is over and its last shots and the final reveal have been shown (result screen time).</summary>
	public bool ResultReady => _finalShown;

	/// <summary>What this match did to the player's progress (newly unlocked achievements), once <see cref="ResultReady"/>; else null.</summary>
	public Schiffe.Core.Progress.ProgressReport Progress { get; private set; }

	/// <summary>Result numbers (GDD §6.3) once <see cref="ResultReady"/>; null before, or if the record can't be scored.</summary>
	public MatchStats Stats
	{
		get
		{
			if ( _stats is null && ResultReady )
			{
				try
				{
					_stats = MatchStats.From( Session.ToRecord() );
				}
				catch ( ArgumentException e )
				{
					Log.Warning( $"Match stats unavailable: {e.Message}" );
				}
			}

			return _stats;
		}
	}

	/// <summary>Shots the player must pick this turn (salvo: more than one).</summary>
	public int ShotsThisTurn => Session?.Human?.ShotCount ?? 0;

	/// <summary>Salvo targets picked but not fired yet.</summary>
	public IReadOnlyList<Coord> Picks => Session?.Human?.Picks ?? (IReadOnlyList<Coord>)Array.Empty<Coord>();

	/// <summary>Results of the most recent volley.</summary>
	public IReadOnlyList<ShotResolved> LastVolley => Session?.LastVolley ?? (IReadOnlyList<ShotResolved>)Array.Empty<ShotResolved>();

	/// <summary>The player's knowledge of enemy waters (a copy).</summary>
	public TargetBoard EnemyBoard => Session?.BoardOf( MatchSession.HumanSeat );

	/// <summary>The AI's knowledge of the player's waters (a copy).</summary>
	public TargetBoard OwnBoard => Session?.BoardOf( MatchSession.AiSeat );

	/// <summary>The player's board of enemy waters, copied once per change (cheap to ask every frame).</summary>
	private TargetBoard CachedEnemyBoard => _boardCache ??= Session?.BoardOf( MatchSession.HumanSeat );

	/// <summary>Winner seat once finished, else -1.</summary>
	public int Winner => Session?.Winner ?? -1;

	// ------------------------------------------------------------------ match control

	/// <summary>Starts a new match vs AI (replaces a running one).</summary>
	public void StartMatch( MatchSetup settings ) => BeginSession( new MatchSession( (settings with { Ships = SavedFleets.For( Loadout.Ships, settings.RuleSetId ) }).Resolve( ContentSource ) ), settings );

	/// <summary>
	/// Starts an online match with a session the <see cref="OnlineCoordinator"/> built (host: once the guest is there; guest: when
	/// the host's setup arrived). Each fleet wears its player's paint.
	/// </summary>
	public void StartOnlineMatch( OnlineMatchSession session, OnlineSetup setup )
	{
		OnlineDebug.Trace( $"match created round {setup.Round} {setup.Match.RuleSetId}/{setup.Match.MapId} directives {(session.Directives.IsEmpty ? "none" : "yes")}" );
		BeginSession( session, setup.Match );
		if ( session.Directives.TimeScale != 1f && OnlineDebug.Allowed )
		{
			Scene.TimeScale = session.Directives.TimeScale;
			session.AutoSpeed = 1f;
		}
	}

	private float _sessionStarted;
	private readonly ShotTimeWarning _shotTime = new();

	private void BeginSession( IMatchSession session, MatchSetup settings )
	{
		Presentation?.Flush();
		if ( Session is not null )
		{
			Session.EventRaised -= OnMatchEvent;
		}

		_volley.Clear();
		ResetTools();
		_finalShown = false;
		_ownFleetShown = false;
		_stats = null;
		Progress = null;
		TutorialProgress = null;
		_sessionStarted = RealTime.Now;
		_boardCache = null;
		ResetOrders();
		_keyboardTargeting = false;
		HoveredCell = null;
		HoveredTargetable = false;

		Session = session;
		Session.EventRaised += OnMatchEvent;
		Session.Placement.Changed += OnPlacementChanged;
		Session.Emplacements.Changed += OnEmplacementsChanged;
		Feed = new BattleFeed( Session.Rules.ShipCount );
		_keyboardCell = new Coord( Session.Grid.Width / 2, Session.Grid.Height / 2 );
		Battlefield.ShotPresented -= Feed_OnShotPresented;
		Battlefield.ShotPresented += Feed_OnShotPresented;
		WatchOrders();
		if ( Session.Online is { } online )
		{
			if ( OnlineDebug.Allowed )
			{
				Components.GetOrCreate<SmokeLogCounter>();
			}

			Battlefield.OwnPaint = online.LocalInfo.Paint;
			Battlefield.EnemyPaint = online.OpponentInfo.Paint;
			Battlefield.OwnFlag = Loadout.Parse( online.LocalInfo.Flag );
			Battlefield.EnemyFlag = Loadout.Parse( online.OpponentInfo.Flag );
		}
		else
		{
			// The AI sails plain and in a colour of its own, so the two fleets stay easy to tell apart.
			Battlefield.OwnPaint = Shipyard.Paint;
			Battlefield.EnemyPaint = null;
			Battlefield.OwnFlag = Loadout.Flag;
			Battlefield.EnemyFlag = Schiffe.Core.Flags.FlagDesign.Ai;
			Battlefield.EnemyLivery = ShipLivery.ForColour( Camouflages.AiColour( Shipyard.Paint ) );
		}

		var map = UseDataAssets ? Schiffe.Data.ContentCatalog.FindMap( settings.MapId ) : null;
		Battlefield.IslandStyle = map?.IslandStyle ?? default;
		Battlefield.Landmark = map?.Landmark ?? default;
		Battlefield.ClearOrders();
		Battlefield.Build( Session.Grid, Settings.Seed );
		Conditions ??= Components.GetOrCreate<ConditionsDirector>();
		Components.GetOrCreate<TimeOfDayGrade>();
		Components.GetOrCreate<WeatherFx>();
		Conditions.Apply( settings );
		Battlefield.RebuildFromBoards( Session );
		if ( CameraRig is not null )
		{
			CameraRig.Battlefield = Battlefield;
			CameraRig.Preset = CameraPreset.OwnZone;
			CameraRig.Snap();
		}

		_turnCamera.Reset();
		Log.Info( $"Match started: {settings.RuleSetId} on {settings.MapId}, {(session.Online is null ? $"AI {settings.Difficulty}" : "online")}, seed {settings.Seed}" );
	}

	/// <summary>Restarts a match vs AI with the same settings and a new seed: new AI fleet, new coin toss. After the tutorial that is a normal match. Online the rematch is agreed in the lobby.</summary>
	public void Rematch()
	{
		if ( Online is null && Settings is { } s )
		{
			StartMatch( s with { Seed = NextSeed( s.Seed ), Tutorial = false } );
		}
	}

	private static ulong NextSeed( ulong previous )
	{
		var seed = (ulong)Sandbox.Game.Random.Int( 1, 1 << 30 );
		return seed == previous ? seed + 1 : seed;
	}

	// ------------------------------------------------------------------ placement API (placement UI comes next)

	/// <summary>The player's fleet being placed (slots, classes, check results).</summary>
	public FleetPlacement Placement => Session?.Placement;

	/// <summary>Live check for dragging slot <paramref name="slot"/> to a cell.</summary>
	public PlacementResult CheckPlacement( int slot, Coord origin, Orientation orientation ) => Placement.Check( slot, origin, orientation );

	/// <summary>Places or moves a ship.</summary>
	public PlacementResult TryPlaceShip( int slot, Coord origin, Orientation orientation ) => Placement.TryPlace( slot, origin, orientation );

	/// <summary>Moves a placed ship.</summary>
	public PlacementResult TryMoveShip( int slot, Coord origin ) => Placement.TryMove( slot, origin );

	/// <summary>Rotates a placed ship.</summary>
	public PlacementResult TryRotateShip( int slot ) => Placement.TryRotate( slot );

	/// <summary>Random legal fleet.</summary>
	public bool RandomizeFleet() => Session?.RandomizePlacement() ?? false;

	/// <summary>Removes every ship and emplacement.</summary>
	public void ClearFleet()
	{
		Placement?.Clear();
		Session?.Emplacements.Clear();
	}

	/// <summary>Locks the fleet and starts the battle. False if the fleet is incomplete or illegal.</summary>
	public bool Ready()
	{
		if ( Session?.Ready() != true )
		{
			return false;
		}

		if ( Session.Rules.ChooseShips && !IsAutomated )
		{
			Loadout.Ships = SavedFleets.With( Loadout.Ships, Settings.RuleSetId, Session.Placement.Classes );
		}

		return true;
	}

	/// <summary>Online: takes Ready back while the opponent is still placing.</summary>
	public bool Unready() => Online?.Unready() ?? false;

	// ------------------------------------------------------------------ battle API

	/// <summary>Fires at (or, in a salvo, picks) an enemy cell. False if input is locked or the cell can't be targeted.</summary>
	public bool Fire( Coord cell )
	{
		var ok = Session?.RequestFire( cell ) ?? false;
		FlushVolley();
		return ok;
	}

	/// <summary>The player gives up.</summary>
	public void Forfeit()
	{
		Session?.Forfeit();
		FlushVolley();
	}

	/// <summary>Plays a seeded AI-vs-AI smoke run (used by the <c>smoke_match</c> MCP tool).</summary>
	public SmokeRun StartSmoke( IReadOnlyList<MatchSetup> matches, float timeScale, float timeoutSeconds )
	{
		_smoke?.Abort( "replaced by a new smoke run" );
		_smoke = new SmokeRun( this, matches, timeScale, timeoutSeconds );
		_smoke.Begin();
		return _smoke;
	}

	protected override void OnStart()
	{
		Battlefield ??= Components.GetInDescendantsOrSelf<BattlefieldView>() ?? Scene.GetAllComponents<BattlefieldView>().FirstOrDefault();
		Presentation ??= Components.GetInDescendantsOrSelf<PresentationQueue>() ?? Scene.GetAllComponents<PresentationQueue>().FirstOrDefault();
		CameraRig ??= Scene.GetAllComponents<TacticalCamera>().FirstOrDefault();
		Components.GetOrCreate<BattleAudio>();
		Components.GetOrCreate<ShotSkip>();
		SettingsStore.Changed += OnSettingsChanged;
		Log.Info( $"Director start: active {Networking.IsActive}, host {Networking.IsHost}, client {Networking.IsClient}, connecting {Networking.IsConnecting}" );
		OnlineDebug.Trace( $"director start: active {Networking.IsActive} host {Networking.IsHost} client {Networking.IsClient} scene {Scene.Name} cheats {OnlineDebug.Allowed}" );
		_pendingStart = AutoStart && Session is null;
		TryAutoStart();
	}

	/// <summary>
	/// Starts what the scene was loaded for: an online match if this machine is in a lobby (the guest's networking may still be
	/// coming up on the first frames, so this is retried), else the match vs AI the menu chose.
	/// </summary>
	private void TryAutoStart()
	{
		if ( !_pendingStart || Session is not null )
		{
			_pendingStart = false;
			return;
		}

		if ( Networking.IsActive && (MatchLaunch.NextOnline is not null || Networking.IsClient) )
		{
			_pendingStart = false;
			BeginOnline();
		}
		else if ( !Networking.IsConnecting )
		{
			_pendingStart = false;
			StartMatch( MatchLaunch.Take() );
		}
	}

	/// <summary>
	/// Online: starts the transport on this object. The host queues its setup (the match begins when the guest's scene is ready),
	/// the guest waits for the host's setup. Both get their <see cref="OnlineMatchSession"/> through <see cref="OnlineCoordinator.MatchCreated"/>.
	/// </summary>
	private void BeginOnline()
	{
		Net ??= Components.Get<MatchNet>() ?? Components.GetOrCreate<MatchNet>();
		var coordinator = Net.Begin( ContentSource );
		coordinator.MatchCreated += StartOnlineMatch;
		coordinator.Failed += reason =>
		{
			Log.Warning( $"Online match setup failed: {reason}" );
			OnlineLobby.SetError( "online.error.setup", reason );
			MatchLaunch.ReturnToMenu();
		};
		if ( Networking.IsHost && MatchLaunch.NextOnline is { } setup )
		{
			var directives = MatchLaunch.NextDirectives ?? new OnlineDirectives();
			MatchLaunch.NextOnline = null;
			MatchLaunch.NextDirectives = null;
			coordinator.StartMatch( setup, directives );
		}

		Log.Info( $"Online: {(Networking.IsHost ? "hosting" : "joined")}, waiting for the match" );
		OnlineDebug.Trace( "online begun" );
	}

	protected override void OnDestroy()
	{
		SettingsStore.Changed -= OnSettingsChanged;
	}

	private void OnSettingsChanged() => Battlefield?.ApplySettings();

	/// <summary>
	/// A changed battlefield layout is applied between shots: the view is rebuilt from the public boards (it holds no
	/// state of its own), so nothing about the match changes, only where the zones sit.
	/// </summary>
	private void ApplyLayoutChange()
	{
		if ( Battlefield.Layout == SettingsStore.Current.BattlefieldLayout || !Presentation.IsIdle )
		{
			return;
		}

		var preset = CameraRig?.Preset ?? CameraPreset.OwnZone;
		Battlefield.Build( Session.Grid, Settings.Seed );
		Battlefield.RebuildFromBoards( Session );
		if ( Phase == MatchPhase.Placement )
		{
			Battlefield.ShowOwnFleet( Session.OwnShips );
		}

		if ( CameraRig is not null )
		{
			CameraRig.Preset = preset;
			CameraRig.Snap();
		}
	}

	protected override void OnUpdate()
	{
		TryAutoStart();
		AnchorLedger.Tick();
		PlayersOnline.Tick( IsOnline ? "online" : "vs AI" );
		if ( Session is null && !IsOnline )
		{
			return;
		}

		var dt = Time.Delta;
		if ( Session is not null )
		{
			ApplyLayoutChange();
			Presentation.Advance( dt );
		}

		if ( IsOnline )
		{
			Net.Pump( dt, Presentation.IsIdle );
		}
		else
		{
			Session.Tick( dt, Presentation.IsIdle );
		}

		if ( Session is null )
		{
			return;
		}

		if ( TutorialProgress is null && Tutorial is { IsRunning: false } )
		{
			TutorialProgress = ProgressStore.ReportTutorial();
		}

		ReportForTests();
		if ( Online is { LocalReady: false } )
		{
			_ownFleetShown = false; // also after taking Ready back
		}
		else if ( Online is not null && !_ownFleetShown && Phase == MatchPhase.Placement )
		{
			_ownFleetShown = true;
			Battlefield.ShowOwnFleet( Session.OwnShips );
		}

		FlushVolley();
		UpdateOrders();

		HandleInput();
		UpdateCamera();
		if ( _shotTime.Update( Online?.TurnSecondsLeft, IsPlayerTurn && Session.Human is not null ) )
		{
			RadioCallouts.Current?.Say( CalloutKind.TimeRunningOut, ShotRole.Outgoing );
		}

		if ( !_finalShown && Feed is not null )
		{
			MusicPlayback.Set( MusicCues.InMatch( Phase, Feed.Afloat( MatchSession.HumanSeat ), Feed.Afloat( MatchSession.AiSeat ), Feed.Total ) );
		}

		if ( Phase == MatchPhase.Finished && Presentation.IsIdle && !_finalShown )
		{
			_finalShown = true;
			if ( Online is not null )
			{
				OnlineLobby.Room?.MatchEnded( Winner == MatchSession.HumanSeat );
			}

			Battlefield.ShowFinalReveal( Session );
			var won = Winner == MatchSession.HumanSeat;
			MusicPlayback.Set( won ? MusicCue.Victory : MusicCue.Defeat );
			if ( Session.Reason == FinishReason.FleetDestroyed )
			{
				RadioCallouts.Current?.Say( CalloutKind.FleetLost, won ? ShotRole.Outgoing : ShotRole.Incoming );
			}

			var automated = IsAutomated;
			if ( !automated )
			{
				VictoryEffects.Play( Battlefield, won, won ? Online?.LocalInfo.Effect ?? Loadout.Effect : Online?.OpponentInfo.Effect ?? "" );
			}

			Log.Info( $"Match finished: winner seat {Winner} ({Session.Reason}) after {Session.Turns} turns" );
			Progress = Tutorial is not null || Session.ToolsUsed ? null : ProgressStore.ReportMatch( Session, automated || AnchorLedger.IsTest, RealTime.Now - _sessionStarted );
		}

		_smoke?.Update();
		if ( DebugHud )
		{
			DrawDebugHud();
		}
	}

	/// <summary>True in a match a test plays by itself.</summary>
	private bool IsAutomated => _smoke is not null || Session.Human is null || Online is { Directives.IsEmpty: false };

	/// <summary>Net tests: once an automated guest's match is over it tells the host how it ended (and how many console errors it saw).</summary>
	private void ReportForTests()
	{
		if ( Online is not { Result: { } result } online || online.Directives.IsEmpty || Net is null || online.IsHost || !OnlineDebug.Allowed )
		{
			return;
		}

		var counter = Components.GetOrCreate<SmokeLogCounter>();
		Net.SendReportOnce( System.Text.Json.JsonSerializer.Serialize( new
		{
			Winner = result.Winner,
			Reason = result.Reason.ToString(),
			Culprit = result.Culprit,
			result.Verified,
			Phase = online.Phase.ToString(),
			Turns = online.Turns,
			Errors = counter.Errors,
		} ) );
	}

	internal void EndSmoke( SmokeRun run )
	{
		if ( _smoke == run )
		{
			_smoke = null;
		}
	}

	private void OnPlacementChanged()
	{
		if ( Session is not null && Phase == MatchPhase.Placement )
		{
			Battlefield.ShowOwnFleet( Session.OwnShips );
		}
	}

	private void OnEmplacementsChanged()
	{
		if ( Session is not null && Phase == MatchPhase.Placement )
		{
			Battlefield.SyncEmplacements( Session );
		}
	}

	private void Feed_OnShotPresented( ShotResolved shot )
	{
		Feed?.Add( shot );
		if ( shot.Result.Outcome == ShotOutcome.Mine && !_batteryShown ) // a battery's shot costs nobody time
		{
			_mined = shot.Attacker;
			_minedAge = 0f;
		}

		UiSounds.LogTick();
	}

	private void OnMatchEvent( MatchEvent e )
	{
		_boardCache = null;
		_ordersDirty = true;
		switch ( e )
		{
			case AdminActed a:
				Presentation.Enqueue( new CueStep( () => PresentTool( a.Command ) ) );
				break;
			case OrderGiven o:
				_order = o;
				break;
			case EmplacementsActed a:
				_acted = a;
				break;
			case AreaGivenAway g when _order is { } listened:
				_order = listened with { Quarter = g.Area }; // the order has not been shown yet: it gives away the smaller area at once
				break;
			case ScanResolved s:
				PresentScan( s );
				break;
			case SonarResolved s:
				PresentSonar( s );
				break;
			case ShotResolved r:
				_volley.Add( new ShotSequence( Battlefield, r, null, Cinematics, _volley.Count,
					_volley.Count * (_batteryShot ? ShotTiming.BatteryPace( Cinematics ) : 0.3f * ShotTiming.Scale( Cinematics )) ) { FromBattery = _batteryShot } );
				break;
			case ShipSunk { Placement: { } p } s:
				var last = _volley.LastOrDefault( v => v.Shot.Defender == s.Defender && p.Covers( v.Shot.Target ) );
				if ( last is not null )
				{
					last.Revealed = p;
				}

				break;
			case TurnStarted t:
				FlushVolley( turnOver: true );
				_orderThisTurn = false;
				if ( _batteryShot )
				{
					Presentation.Enqueue( new CueStep( () => (_batterySeat, _batteryShown) = (null, false) ) );
				}

				_batteryShot = t.Cause == TurnCause.CounterShot;
				if ( _batteryShot )
				{
					_batterySeat = t.Seat;
					Presentation.Enqueue( new CueStep( () => _batteryShown = true ) ); // once the broadside has been shown
				}

				// A scout stays over its area for a whole turn: until its side has the turn again (an extra shot is still the same one).
				if ( t.Cause != TurnCause.ExtraShot )
				{
					Presentation.Enqueue( new CueStep( () =>
					{
						Battlefield.RecallScout( t.Seat );
						Battlefield.PassEchoes( t.Seat );
					} ) );
				}

				// The coin decided who starts; show it before the first shot. The tutorial has no toss.
				if ( t.TurnNumber == 1 && Tutorial is null && !IsAutomated )
				{
					Presentation.Enqueue( new CoinFlipStep( t.Seat == MatchSession.HumanSeat, SettingsStore.Current.ReduceMotion ) );
				}

				// The radio call when the turn comes back to the player, after the shots of the last turn have been shown.
				if ( t.Seat == MatchSession.HumanSeat && t.TurnNumber > 1 && !_batteryShot )
				{
					Presentation.Enqueue( new CueStep( () => RadioCallouts.Current?.Say( CalloutKind.YourTurn, ShotRole.Outgoing ) ) );
				}

				break;
			case MatchFinished:
				FlushVolley();
				Presentation.Enqueue( new CueStep( () =>
				{
					Battlefield.RecallScout( MatchSession.HumanSeat );
					Battlefield.RecallScout( MatchSession.AiSeat );
					Battlefield.ClearEcho( MatchSession.HumanSeat );
					Battlefield.ClearEcho( MatchSession.AiSeat );
				} ) );
				break;
			case PhaseChanged { To: MatchPhase.Battle }:
				Battlefield.ShowOwnFleet( Session.OwnShips );
				break;
		}
	}

	private void FlushVolley( bool turnOver = false )
	{
		// Emplacements can leave an order without a shot or a scan. It is one of those once the match has moved on; before that, online, the
		// answers are still on their way.
		if ( _volley.Count == 0 && (_order is null || !(turnOver || Session.IsAwaitingShot)) )
		{
			return;
		}

		var hit = _volley.Count > 0 ? _volley[0].Shot.Defender : 1 - _order.Attacker;
		var launchCamera = _order is { } given && OrderStep.HasLaunchCamera( given, Cinematics ); // it goes straight to the ship
		if ( Cinematics != CinematicsMode.Off && !launchCamera )
		{
			Presentation.Enqueue( new FramingStep( CameraPreset.Overview ) ); // the camera pulls back before the guns fire
		}

		var shots = new List<ShotSequence>( _volley );
		_volley.Clear();
		if ( _order is { } order )
		{
			_order = null;
			PresentOrder( order, shots, null );
		}
		else
		{
			Presentation.Enqueue( new VolleyStep( shots, 0.3f * ShotTiming.Scale( Cinematics ) ) );
		}

		// The lamps around a quarter burn until the other side's next shot or order has landed.
		Presentation.Enqueue( new CueStep( () => Battlefield.LampsOut( hit ) ) );
	}

	// Reading the own waters is possible at any time, also in the enemy's turn.
	private Coord? OwnCellUnderMouse()
		=> !UiInputState.PointerOverUi && !UiInputState.Modal && CameraRig?.Camera is { } cam && Battlefield.OwnZone is { } zone && zone.IsValid()
			&& zone.TryRayToCell( cam.ScreenPixelToRay( PointerInput.Position ), out var cell ) ? cell : null;

	private void HandleInput()
	{
		Mouse.Visibility = MouseVisibility.Visible;

		HoveredCell = null;
		HoveredTargetable = false;
		if ( HandleTool() )
		{
			return;
		}

		if ( IsPlayerTurn && Session.Human is not null && CameraRig?.Camera is { } cam )
		{
			var mouse = PointerInput.Position;
			var moved = (mouse - _lastMouse).LengthSquared > 1f;
			_lastMouse = mouse;
			if ( moved )
			{
				_keyboardTargeting = false;
			}

			var board = CachedEnemyBoard;
			Coord? aim = null;
			if ( !_keyboardTargeting && IsAimReady )
			{
				var ray = cam.ScreenPixelToRay( mouse );
				if ( Battlefield.EnemyZone.TryRayToCell( ray, out var cell ) )
				{
					aim = cell;
				}
			}

			if ( IsInputUnlocked )
			{
				var (dx, dy) = KeyboardNav.ArrowStep();
				if ( dx != 0 || dy != 0 )
				{
					AimStep( dx, dy, aim );
				}

				OrderKeys();
			}

			if ( _keyboardTargeting )
			{
				aim = _keyboardCell;
			}

			HoveredCell = aim;
			HoveredTargetable = aim is { } a && board.CanShell( a ) && Tutorial?.Allows( a ) != false;
			AimOrder( aim );

			if ( IsInputUnlocked && !UiInputState.Modal && HoveredCell is { } target )
			{
				var click = !_keyboardTargeting && !UiInputState.PointerOverUi && PointerInput.PrimaryPressed;
				if ( click || Input.Keyboard.Pressed( "enter" ) )
				{
					if ( SelectedOrder is null )
					{
						FireAt( target );
					}
					else
					{
						ConfirmOrder();
					}
				}
			}

			if ( IsInputUnlocked && RapidMarks.Count > 0 && Input.Keyboard.Pressed( "backspace" ) )
			{
				_rapid.RemoveAt( _rapid.Count - 1 );
			}
			else if ( IsInputUnlocked && Picks.Count > 0 && Input.Keyboard.Pressed( "backspace" ) )
			{
				Session.CancelPick( Picks[^1] );
			}
		}

		if ( !IsInputUnlocked )
		{
			CancelOrder();
		}

		// While an order is aimed its own marks replace the cell under the mouse (a rapid fire marks cells one by one, like a salvo).
		var cellAim = SelectedOrder is null or OrderKind.RapidFire;
		Battlefield.SetHover( IsInputUnlocked && cellAim ? HoveredCell : null, HoveredTargetable );
		Battlefield.ShowReach( HoveredCell, SelectedOrder );
		if ( Phase != MatchPhase.Placement )
		{
			Battlefield.ShowOwnReach( OwnCellUnderMouse() ); // while placing, the placement controller shows it
		}

		Battlefield.SetPicks( RapidMarks.Count > 0 ? RapidMarks : Picks );
		Battlefield.SetOrderNumbers( NumberedCells );
		Battlefield.SetGuide( IsInputUnlocked ? Tutorial?.Marks : null );
	}

	/// <summary>
	/// Keyboard aiming: moves the aim one step, jumping over land and shot cells. <paramref name="from"/> is where the
	/// aim starts if it isn't on the keyboard yet (the mouse cell).
	/// </summary>
	public void AimStep( int dx, int dy, Coord? from = null )
	{
		if ( Session is null || !IsPlayerTurn )
		{
			return;
		}

		if ( !_keyboardTargeting && from is { } start )
		{
			_keyboardCell = start;
		}

		_keyboardTargeting = true;
		_keyboardCell = SelectedOrder is null or OrderKind.RapidFire
			? TargetAim.Step( CachedEnemyBoard, _keyboardCell, dx, dy )
			: TargetAim.StepCell( CachedEnemyBoard, _keyboardCell, dx, dy ); // an order may be aimed at shot cells too
		HoveredCell = _keyboardCell;
		HoveredTargetable = CachedEnemyBoard.CanShell( _keyboardCell );
	}

	/// <summary>Fires at a cell, or in a salvo takes back a pick that was already made there (what click and Enter do).</summary>
	public bool FireAt( Coord target )
	{
		if ( Session is null || !IsInputUnlocked )
		{
			return false;
		}

		if ( Picks.Contains( target ) )
		{
			return Session.CancelPick( target );
		}

		if ( Tutorial?.Allows( target ) == false )
		{
			UiSounds.Deny();
			return false;
		}

		return Fire( target );
	}

	/// <summary>Locks the camera in the framing on screen for the battle, or lets it follow the turns again (<c>L</c> and the HUD button).</summary>
	public void ToggleCameraLock()
	{
		if ( CameraRig is not null && Phase == MatchPhase.Battle )
		{
			_turnCamera.ToggleLock( CameraRig.Shown );
		}
	}

	private void UpdateCamera()
	{
		if ( CameraRig is null )
		{
			return;
		}

		// Only once the battle camera has taken over, so the placement view can't be locked.
		if ( CameraRig.Preset != CameraPreset.OwnZone && !UiInputState.Modal && Input.Keyboard.Pressed( KeyboardNav.CameraLockKey ) )
		{
			ToggleCameraLock();
		}

		CameraRig.Locked = Phase == MatchPhase.Battle && IsCameraLocked;

		// Shots are watched in the overview of both zones; it holds through the opponent's turn and a moment after the
		// player's turn comes back, so the last hit is seen before the view returns to enemy waters.
		// A lock holds one framing through all of that; the end of the match still shows both zones.
		CameraRig.Preset = Phase switch
		{
			MatchPhase.Battle => _turnCamera.Update( Time.Delta, IsPlayerTurn, IsPresenting ),
			MatchPhase.Finished => CameraPreset.Overview,
			_ => CameraPreset.OwnZone,
		};
		if ( Tool != AdminTool.None )
		{
			CameraRig.Preset = CameraPreset.Overview; // a tool works on both sides
		}
	}

	private void DrawDebugHud()
	{
		var s = Session;
		var last = s.LastVolley.Count > 0 ? string.Join( ", ", s.LastVolley.Select( r => $"{r.Target} {r.Result.Outcome}" ) ) : "-";
		var text = $"{Settings.RuleSetId} / {Settings.MapId} / AI {Settings.Difficulty} / seed {Settings.Seed}\n{s.Phase} seat {s.CurrentSeat} turn {s.Turns} rejected {s.RejectedCommands}\nhover {HoveredCell?.ToString() ?? "-"}  last: {last}";
		DebugOverlay.ScreenText( new Vector2( 24, 24 ), text, 16, TextFlag.LeftTop, Color.White, 0 );
	}
}
