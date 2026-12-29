using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// The battlefield: the engine ocean (waves from the weather preset, see <see cref="ConditionsDirector"/>), two zones side by side (own fleet left, enemy waters right, GDD §9),
/// their grids, box ships, fires and transient effects. It only shows public state plus the player's own fleet:
/// enemy ships appear only when the rules reveal them (sunk with position, or the end-of-match reveal). Everything
/// it shows can be rebuilt from the match's <see cref="TargetBoard"/>s (<see cref="RebuildFromBoards"/>).
/// </summary>
public sealed partial class BattlefieldView : Component
{
	/// <summary>Cell edge in world units (40 m).</summary>
	[Property] public float CellSize { get; set; } = 1600f;

	/// <summary>Water between the two zones, in cells.</summary>
	[Property] public float GapCells { get; set; } = 3f;

	/// <summary>Look of the land cells (set by the director from the map before <see cref="Build"/>).</summary>
	public Schiffe.Data.IslandStyle IslandStyle { get; set; }

	/// <summary>What each class of the player's fleet wears (<see cref="Schiffe.Game.Camouflages"/>; set before the ships are shown), or null for <see cref="OwnLivery"/>.</summary>
	public string OwnPaint { get; set; }

	/// <summary>What each class of the opponent's fleet wears, or null for <see cref="EnemyLivery"/>.</summary>
	public string EnemyPaint { get; set; }

	/// <summary>The flag the own ships fly.</summary>
	public Schiffe.Core.Flags.FlagDesign OwnFlag { get; set; } = Schiffe.Core.Flags.FlagDesign.Default;

	/// <summary>The flag the enemy's ships fly once they are revealed.</summary>
	public Schiffe.Core.Flags.FlagDesign EnemyFlag { get; set; } = Schiffe.Core.Flags.FlagDesign.Ai;

	/// <summary>One scheme for the whole own fleet, used without <see cref="OwnPaint"/> (review frames).</summary>
	public ShipLivery OwnLivery { get; set; } = ShipLivery.Nordmark;

	/// <summary>One scheme for the whole enemy fleet, used without <see cref="EnemyPaint"/> (the AI).</summary>
	public ShipLivery EnemyLivery { get; set; } = ShipLivery.Suedwacht;

	private static ShipLivery Livery( string paint, ShipLivery fleet, ShipPlacement ship ) =>
		paint is null ? fleet : ShipLivery.ForPaint( Schiffe.Game.Camouflages.Of( paint, ship.ClassId.Value ) );

	/// <summary>Landmark of the map (set by the director from the map before <see cref="Build"/>).</summary>
	public Schiffe.Data.IslandLandmark Landmark { get; set; }

	private GameObject _root;
	private GameObject _fx;
	private readonly List<ShipView> _ownShips = new();
	private readonly List<ShipView> _enemyShips = new();
	private IReadOnlyList<int> _firingOrder = Array.Empty<int>();
	private readonly Dictionary<(int Zone, Coord Cell), FireMarker> _fires = new();
	private readonly Dictionary<(int Zone, Coord Cell), BuoyMarker> _buoys = new();
	private readonly int[] _emitters = new int[2];
	private readonly List<CellHighlight> _picks = new();
	private CellHighlight _hover;
	private GridShape _grid;
	private readonly List<CellHighlight> _previewCells = new();
	private ShipView _ghost;
	private bool _ghostValid;
	private ColourBlindPalette _ghostPalette;

	/// <summary>The zone with the player's fleet (seat 0).</summary>
	public ZoneFrame OwnZone { get; private set; }

	/// <summary>The layout the zones were placed for (the player's setting at <see cref="Build"/> time).</summary>
	public BattlefieldLayout Layout { get; private set; } = BattlefieldLayout.SideBySide;

	/// <summary>The sea fog over the enemy waters (the own zone has none).</summary>
	public SeaFog Fog { get; private set; }

	/// <summary>The enemy's waters (seat 1).</summary>
	public ZoneFrame EnemyZone { get; private set; }

	/// <summary>Grid of the own zone.</summary>
	public GridOverlay OwnGrid { get; private set; }

	/// <summary>Grid of the enemy zone.</summary>
	public GridOverlay EnemyGrid { get; private set; }

	/// <summary>Own ship views, in fleet order.</summary>
	public IReadOnlyList<ShipView> OwnShips => _ownShips;

	/// <summary>Enemy ships currently shown (revealed only).</summary>
	public IReadOnlyList<ShipView> EnemyShips => _enemyShips;

	/// <summary>The gun a shell leaves: where, which ship (null for the hidden enemy) and whether the muzzle is visible.</summary>
	/// <param name="Point">The muzzle position.</param>
	/// <param name="Ship">The firing ship (the player's), or null.</param>
	/// <param name="Visible">True if the muzzle flash and blast are shown; false for the enemy, whose shells come out of the fog.</param>
	public readonly record struct ShotLaunch( Vector3 Point, ShipView Ship, bool Visible );

	/// <summary>Raised when a shot has been shown (its marker applied), so the HUD never gets ahead of the picture.</summary>
	public event System.Action<ShotResolved> ShotPresented;

	/// <summary>Fires burning right now.</summary>
	public int FireCount => _fires.Count;

	/// <summary>Buoys floating on missed cells right now.</summary>
	public int BuoyCount => _buoys.Count;

	/// <summary>The effects of shots and sinkings (null before <see cref="Build"/>).</summary>
	public ShotFx Fx { get; private set; }

	/// <summary>Persistent fire emitters in the zone holding <paramref name="seat"/>'s fleet (the art direction caps this at 20).</summary>
	public int EmittersIn( int seat ) => _emitters[seat];

	/// <summary>The zone holding <paramref name="seat"/>'s fleet.</summary>
	public ZoneFrame ZoneOf( int seat ) => seat == MatchSession.HumanSeat ? OwnZone : EnemyZone;

	/// <summary>The grid of the zone holding <paramref name="seat"/>'s fleet.</summary>
	public GridOverlay GridOf( int seat ) => seat == MatchSession.HumanSeat ? OwnGrid : EnemyGrid;

	/// <summary>Counts <see cref="Build"/> calls: a sequence created for an earlier build belongs to a match that is gone.</summary>
	public int Generation { get; private set; }

	/// <summary>True once the view is being destroyed: queued presentation must not touch it any more.</summary>
	public bool TornDown { get; private set; }

	protected override void OnDestroy() => TornDown = true;

	/// <summary>
	/// Builds water, zones and grids for a match (replaces anything built before). <paramref name="seed"/> (the match seed) shapes the
	/// sea fog's banks and edge, so they differ per match and come back the same on a rebuild.
	/// </summary>
	public void Build( GridShape grid, ulong seed = 0 )
	{
		Generation++;
		ShipModels.Reset(); // the class meshes are built on first use and shared by every ship of the match
		_root?.Destroy();
		_ownShips.Clear();
		_enemyShips.Clear();
		_fires.Clear();
		_buoys.Clear();
		System.Array.Clear( _emitters );
		_picks.Clear();
		_previewCells.Clear();
		_ghost = null;
		_grid = grid;
		ForgetEmplacements();

		_root = new GameObject( true, "Battlefield (runtime)" );
		_root.Parent = GameObject;
		_fx = Child( "Effects" );
		Fx = new ShotFx( _fx );

		var oceanObject = Child( "Ocean" );
		oceanObject.Enabled = false; // configure first: the water reads its settings when it is enabled
		var ocean = oceanObject.AddComponent<WaterBody>();
		ocean.Ocean = true;
		ocean.Depth = 4000;
		ocean.Waves = true; // the ConditionsDirector sets the wave settings from the weather preset
		ocean.Effects = false; // no splash particles for objects entering the water (and no missing stock texture)
		ocean.Reflections = WaterBody.ReflectionType.ScreenSpace; // the shader reflects only the sky (ADR-0026); planar would render a view for nothing
		ocean.ReflectionEnvironment = WaterBody.EnvironmentMode.Sky;
		if ( OceanSurface.Create() is { } oceanMaterial )
		{
			ocean.Material = oceanMaterial; // wind sea, whitecaps and crest light (ADR-0023); the ConditionsDirector drives it
		}

		oceanObject.Enabled = true;

		Layout = SettingsStore.Current.BattlefieldLayout;
		var span = System.Math.Max( grid.Width, grid.Height ) * CellSize;
		var at = BattlefieldLayouts.ZoneCentres( Layout, span, GapCells * CellSize );
		OwnZone = Zone( "Zone Own", new Vector3( at.OwnX, at.OwnY, 0 ), grid, 1f );
		// Far zones are small on screen in the stacked layout (PoC F14): their labels grow with the distance.
		EnemyZone = Zone( "Zone Enemy", new Vector3( at.EnemyX, at.EnemyY, 0 ), grid, Layout == BattlefieldLayout.Stacked ? 1.5f : 1f );
		OwnGrid = OwnZone.Components.Get<GridOverlay>();
		EnemyGrid = EnemyZone.Components.Get<GridOverlay>();
		EnemyGrid.Hazed = true;
		Fog = EnemyZone.AddComponent<SeaFog>();
		Fog.Setup( EnemyZone, SettingsStore.Current.FogDensity, (OwnZone.WorldPosition - EnemyZone.WorldPosition).Normal, GapCells, seed );
		ApplySettings();

		_islands[MatchSession.HumanSeat] = IslandField.Build( _root, OwnZone, grid, IslandStyle, Landmark );
		_islands[MatchSession.AiSeat] = IslandField.Build( _root, EnemyZone, grid, IslandStyle, Landmark );

		_hover = Highlight( EnemyZone, "Hover", PaletteColors.Of( PaletteRole.Hover ) );
		BuildOrderMarks();
	}

	/// <summary>Applies the display settings that can change while a battlefield exists: fog density and the grid look.</summary>
	public void ApplySettings()
	{
		var s = SettingsStore.Current;
		GraphicsApplier.Apply( Scene, s.GraphicsQuality );
		if ( Fog is not null && Fog.IsValid() )
		{
			Fog.Density = s.FogDensity;
		}

		if ( _ghost is not null && _ghost.IsValid() && _ghostPalette != s.ColourBlindPalette )
		{
			_ghost.GameObject.Destroy(); // rebuilt in the new palette by the next preview update
			_ghost = null;
		}

		foreach ( var g in new[] { OwnGrid, EnemyGrid } )
		{
			if ( g is not null && g.IsValid() )
			{
				g.HighContrast = s.HighContrastGrid;
				g.Palette = s.ColourBlindPalette;
				g.Components.Get<FloatGrid>().HighContrast = s.HighContrastGrid;
			}
		}

		ApplyLampOutlines();
	}

	/// <summary>World centre of a cell in the zone of <paramref name="seat"/>'s fleet.</summary>
	public Vector3 CellWorld( int seat, Coord c ) => ZoneOf( seat ).CellCentre( c );

	/// <summary>Where a shell of <paramref name="attacker"/> starts (see <see cref="Launch"/>).</summary>
	public Vector3 LaunchPoint( int attacker, int volleyIndex ) => Launch( attacker, volleyIndex ).Point;

	/// <summary>
	/// The gun a shell leaves. The player's shells leave a random surviving own ship (drawn anew for every volley; a salvo goes
	/// through the whole fleet in random order), at its forward turrets, so the muzzle flash is on the ship. The opponent's all
	/// come from above the middle of its grid, out of the fog: no flash, no ship, nothing about its hidden fleet.
	/// </summary>
	public ShotLaunch Launch( int attacker, int volleyIndex )
	{
		if ( attacker == MatchSession.HumanSeat )
		{
			var afloat = _ownShips.Where( s => !s.IsSunk ).ToList();
			if ( afloat.Count > 0 )
			{
				// The count changes when a ship sinks; then the old order no longer fits.
				if ( volleyIndex == 0 || _firingOrder.Count != afloat.Count )
				{
					_firingOrder = ShotMix.FiringOrder( afloat.Count, Random.Shared );
				}

				var ship = afloat[_firingOrder[volleyIndex % _firingOrder.Count]];
				return new ShotLaunch( ship.Muzzle( volleyIndex ), ship, true );
			}

			return new ShotLaunch( OwnZone.WorldPosition + new Vector3( 0, 0, 450 ), null, true );
		}

		// Every enemy shell starts above the middle of the enemy grid, so its path never points back at a hidden ship.
		return new ShotLaunch( EnemyZone.WorldPosition + new Vector3( 0, 0, 900 ), null, false );
	}

	/// <summary>Shows the player's ships (placement or locked fleet). Sunk flags come from the own grid's marks.</summary>
	public void ShowOwnFleet( IReadOnlyList<ShipPlacement> ships )
	{
		foreach ( var s in _ownShips )
		{
			s.GameObject.Destroy();
		}

		_ownShips.Clear();
		for ( var i = 0; i < ships.Count; i++ )
		{
			_ownShips.Add( ShipView.Create( _root, OwnZone, ships[i], Livery( OwnPaint, OwnLivery, ships[i] ), $"Own {ships[i].ClassId} {i}" ) );
			_ownShips[i].Flag = OwnFlag;
		}

		foreach ( var s in _ownShips )
		{
			s.ScoutAboard = !_scoutAway[MatchSession.HumanSeat];
			foreach ( var c in s.Placement.Cells )
			{
				if ( OwnGrid.Get( c ) is CellMark.Hit or CellMark.Sunk )
				{
					s.MarkHit( c );
				}
			}

			if ( IsDestroyed( OwnGrid, s.Placement ) )
			{
				s.SetSunk( instant: true );
			}
		}
	}

	/// <summary>Shows the hovered enemy cell (null hides it).</summary>
	public void SetHover( Coord? cell, bool targetable = true )
	{
		if ( _hover is null )
		{
			return;
		}

		_hover.Color = PaletteColors.Of( targetable ? PaletteRole.Hover : PaletteRole.HoverBlocked );
		_hover.Show( cell );
	}

	/// <summary>
	/// Shows the ship held during placement: a lifted ghost on its candidate cells plus a highlight per cell, green
	/// when legal, red when not (GDD §6.1). Null hides it. With <paramref name="lifted"/> false only the cells are
	/// highlighted, for a placed ship that is picked but still lies in the water.
	/// </summary>
	public void ShowPlacementPreview( ShipPlacement ship, bool valid, bool lifted = true )
	{
		if ( OwnZone is null )
		{
			return;
		}

		if ( (ship is null || !lifted) && _ghost is not null )
		{
			_ghost.GameObject.Destroy();
			_ghost = null;
		}

		if ( ship is null )
		{
			foreach ( var h in _previewCells )
			{
				h.Show( null );
			}

			return;
		}

		if ( lifted && (_ghost is null || !_ghost.Placement.Equals( ship ) || _ghostValid != valid) )
		{
			_ghost?.GameObject.Destroy();
			_ghostValid = valid;
			_ghostPalette = PaletteColors.Current;
			_ghost = ShipView.Create( _root, OwnZone, ship, ShipLivery.Ghost( PaletteColors.Ghost( valid ) ), "Placement ghost" );
			_ghost.AircraftAboard = false;
			_ghost.WorldPosition += new Vector3( 0, 0, 260 ); // lifted out of the water (PoC placement look)
		}

		var cells = ship.Cells;
		while ( _previewCells.Count < cells.Count )
		{
			_previewCells.Add( Highlight( OwnZone, $"Preview {_previewCells.Count}", PaletteColors.Of( PaletteRole.PlacementValid ) ) );
		}

		for ( var i = 0; i < _previewCells.Count; i++ )
		{
			if ( i < cells.Count )
			{
				_previewCells[i].Color = PaletteColors.Of( valid ? PaletteRole.PlacementValid : PaletteRole.PlacementInvalid );
			}

			_previewCells[i].Show( i < cells.Count ? cells[i] : null );
		}
	}

	/// <summary>Shows salvo picks that are not fired yet.</summary>
	public void SetPicks( IReadOnlyList<Coord> picks )
	{
		while ( _picks.Count < picks.Count )
		{
			_picks.Add( Highlight( EnemyZone, $"Pick {_picks.Count}", PaletteColors.Of( PaletteRole.Pick ) ) );
		}

		var pick = PaletteColors.Of( PaletteRole.Pick );
		for ( var i = 0; i < _picks.Count; i++ )
		{
			_picks[i].Color = pick;
			_picks[i].Show( i < picks.Count ? picks[i] : null );
		}
	}

	/// <summary>
	/// Applies one presented shot: grid mark, buoy or fire, sunk reveal. Idempotent per shot. <paramref name="sinkSeconds"/> is how long
	/// a sunk ship takes to go down (0 = at once); the ship that sinks is returned so the caller can finish it early (skip).
	/// </summary>
	public ShipView ApplyShot( ShotResolved shot, ShipPlacement revealed, float sinkSeconds = 0f )
	{
		var grid = GridOf( shot.Defender );
		if ( TornDown || grid is null || !grid.IsValid() )
		{
			return null; // the view is gone or being rebuilt (match restarted mid-presentation)
		}

		ShotPresented?.Invoke( shot );
		CountDownScan( shot );
		if ( _grid.IsLand( shot.Target ) )
		{
			ApplyLandShot( shot );
			return null;
		}

		if ( shot.Defender == MatchSession.AiSeat )
		{
			// The shot is public: its cell dissolves out of the fog, and a hit also thins the veil around it so the fire reads.
			if ( shot.Result.Outcome is ShotOutcome.Miss or ShotOutcome.Mine or ShotOutcome.Destroyed )
			{
				Fog?.ClearCell( shot.Target );
			}
			else
			{
				Fog?.MarkHit( shot.Target );
			}
		}

		if ( shot.Result.Outcome is ShotOutcome.Mine or ShotOutcome.Destroyed ) // land is done with: this is a decoy hulk
		{
			grid.Set( shot.Target, CellMark.Miss );
			ShowGone( shot );
			return null;
		}

		if ( shot.Result.Outcome == ShotOutcome.Miss )
		{
			grid.Set( shot.Target, CellMark.Miss );
			AddBuoy( shot.Defender, shot.Target );
			return null;
		}

		grid.Set( shot.Target, CellMark.Hit );
		AddFire( shot.Defender, shot.Target, 0f );
		ShipView sinking = null;

		if ( revealed is not null )
		{
			foreach ( var c in revealed.Cells )
			{
				grid.Set( c, CellMark.Sunk );
			}

			BurnOut( shot.Defender, revealed, sinkSeconds );

			if ( shot.Defender != MatchSession.HumanSeat )
			{
				var view = RevealEnemy( revealed, sunk: false );
				view.SetSunk( sinkSeconds <= 0f, sinkSeconds );
				sinking = view;
			}
		}

		if ( shot.Defender == MatchSession.HumanSeat )
		{
			// Own ships: we know our own fleet, so a ship whose cells are all hit shows as sunk in any reveal mode.
			foreach ( var s in _ownShips.Where( s => s.Placement.Covers( shot.Target ) ) )
			{
				s.Float.Kick( 1f ); // a hit rocks the ship
				s.MarkHit( shot.Target );
				if ( !s.IsSunk && IsDestroyed( grid, s.Placement ) )
				{
					BurnOut( shot.Defender, s.Placement, sinkSeconds );
					s.SetSunk( sinkSeconds <= 0f, sinkSeconds );
					sinking = s;
				}
			}
		}

		return sinking;
	}

	/// <summary>
	/// Rebuilds every mark, fire and revealed ship from public state (late join, reconnect, after a flush). No effects.
	/// </summary>
	public void RebuildFromBoards( IMatchSession session )
	{
		foreach ( var f in _fires.Values )
		{
			f.GameObject.Destroy();
		}

		foreach ( var b in _buoys.Values )
		{
			b.GameObject.Destroy();
		}

		_fires.Clear();
		_buoys.Clear();
		System.Array.Clear( _emitters );
		foreach ( var s in _enemyShips )
		{
			s.GameObject.Destroy();
		}

		_enemyShips.Clear();

		// The board seat X holds is about the *other* seat's zone.
		Fog?.Sync( session.BoardOf( MatchSession.HumanSeat ), true );
		EnemyGrid.Rebuild( _grid, session.BoardOf( MatchSession.HumanSeat ) );
		OwnGrid.Rebuild( _grid, session.BoardOf( MatchSession.AiSeat ) );
		foreach ( var c in _grid.AllCells )
		{
			// Persistent state only, no effects: fires come back pre-warmed, buoys where the misses are.
			if ( EnemyGrid.Get( c ) == CellMark.Hit )
			{
				AddFire( MatchSession.AiSeat, c, 2f );
			}
			else if ( EnemyGrid.Get( c ) == CellMark.Miss )
			{
				AddBuoy( MatchSession.AiSeat, c );
			}

			if ( OwnGrid.Get( c ) == CellMark.Hit )
			{
				AddFire( MatchSession.HumanSeat, c, 2f );
			}
			else if ( OwnGrid.Get( c ) == CellMark.Miss )
			{
				AddBuoy( MatchSession.HumanSeat, c );
			}
		}

		foreach ( var p in session.RevealedTo( MatchSession.HumanSeat ) )
		{
			RevealEnemy( p, sunk: true );
		}

		ShowOwnFleet( session.OwnShips );
		RestoreOrderMarks();
		SyncEmplacements( session );
		ShowFinalReveal( session );
	}

	/// <summary>End of match: the opponent's whole fleet is revealed in place (GDD §6.3).</summary>
	public void ShowFinalReveal( IMatchSession session )
	{
		if ( session.FinalEnemyFleet is not { } fleet )
		{
			return;
		}

		Fog?.ClearAll();
		SyncEmplacements( session );
		for ( var i = 0; i < fleet.Count; i++ )
		{
			if ( !_enemyShips.Any( s => s.Placement.Equals( fleet[i] ) ) )
			{
				RevealEnemy( fleet[i], session.IsEnemyShipSunk( i ) );
			}
		}
	}

	/// <summary>The winner's water with the winner's ships still afloat, for a victory effect. Call it after <see cref="ShowFinalReveal"/>; null before <see cref="Build"/>.</summary>
	public VictoryStage VictoryStage( bool ownWon )
	{
		var zone = ownWon ? OwnZone : EnemyZone;
		return _root.IsValid() && zone.IsValid()
			? new VictoryStage( _root, (ownWon ? _ownShips : _enemyShips).Where( s => s.IsValid() && !s.IsSunk ).ToList(), zone.WorldPosition.WithZ( 0f ),
				MathF.Max( zone.Extent.x, zone.Extent.y ) * 0.5f, ownWon ? null : Fog )
			: null;
	}

	private ShipView RevealEnemy( ShipPlacement p, bool sunk )
	{
		var view = ShipView.Create( _root, EnemyZone, p, Livery( EnemyPaint, EnemyLivery, p ), $"Enemy {p.ClassId} (revealed)" );
		view.ScoutAboard = !_scoutAway[MatchSession.AiSeat];
		view.Flag = EnemyFlag;
		foreach ( var c in p.Cells )
		{
			if ( EnemyGrid.Get( c ) is CellMark.Hit or CellMark.Sunk )
			{
				view.MarkHit( c );
			}
		}

		if ( sunk )
		{
			view.SetSunk( instant: true );
		}

		_enemyShips.Add( view );
		return view;
	}

	private void AddFire( int defender, Coord c, float preWarm )
	{
		var key = (defender, c);
		if ( _fires.ContainsKey( key ) )
		{
			return;
		}

		// The zone's emitter budget decides how much of a fire this hit gets (flames and smoke, smoke only, nothing).
		var detail = FireBudget.Next( _emitters[defender], FireBudget.CapFor( Schiffe.Game.SettingsStore.Current.GraphicsQuality ) );
		var fire = FireMarker.Create( _fx, CellWorld( defender, c ) + new Vector3( 0, 0, 40 ), $"Fire {c}", detail, preWarm );
		_emitters[defender] += fire.Emitters;
		_fires[key] = fire;
		if ( defender == MatchSession.AiSeat )
		{
			Fog?.AddGlow( fire.GameObject, () => fire.IsValid() ? fire.Glow : 0f, new Color( 2.6f, 1.15f, 0.35f ), 1.7f, 0.3f ); // the fire lights the fog around it
		}
	}

	// A sunk ship's fires die down once it has gone under (flames, light and smoke thin out over a few seconds) and give their
	// emitters back to the zone's budget; the wreck keeps one thin wisp of its own.
	private void BurnOut( int defender, ShipPlacement ship, float sinkSeconds )
	{
		foreach ( var c in ship.Cells )
		{
			if ( _fires.TryGetValue( (defender, c), out var fire ) && fire.IsValid() && !fire.BurningOut )
			{
				_emitters[defender] = System.Math.Max( 0, _emitters[defender] - fire.Emitters );
				fire.BurnOut( sinkSeconds + 0.5f, BurnOutSeconds );
			}
		}
	}

	/// <summary>Seconds a fire on a sunk ship takes to die down.</summary>
	public const float BurnOutSeconds = 4f;

	private void AddBuoy( int defender, Coord c )
	{
		var key = (defender, c);
		if ( !_buoys.ContainsKey( key ) )
		{
			var buoy = BuoyMarker.Create( _fx, CellWorld( defender, c ), $"Buoy {c}" );
			_buoys[key] = buoy;
			if ( defender == MatchSession.AiSeat )
			{
				Fog?.AddGlow( buoy.GameObject, () => buoy.IsValid() ? buoy.Lamp : 0f, new Color( 1.8f, 1.8f, 1.8f ), 0.8f, 0.45f ); // the lamp lights the thinned fog
			}
		}
	}

	private static bool IsDestroyed( GridOverlay grid, ShipPlacement p )
	{
		return p.Cells.All( c => grid.Get( c ) is CellMark.Hit or CellMark.Sunk );
	}

	private ZoneFrame Zone( string name, Vector3 centre, GridShape grid, float labelScale )
	{
		var go = Child( name );
		go.WorldPosition = centre;
		var frame = go.AddComponent<ZoneFrame>();
		frame.Columns = grid.Width;
		frame.Rows = grid.Height;
		frame.CellSize = CellSize;
		var overlay = go.AddComponent<GridOverlay>();
		overlay.Rebuild( grid, null );
		go.AddComponent<FloatGrid>().Build( frame, grid, labelScale );
		return frame;
	}

	private CellHighlight Highlight( ZoneFrame zone, string name, Color color )
	{
		var go = new GameObject( true, name );
		go.Parent = zone.GameObject;
		var h = go.AddComponent<CellHighlight>();
		h.Frame = zone;
		h.Color = color;
		return h;
	}

	private GameObject Child( string name )
	{
		var go = new GameObject( true, name );
		go.Parent = _root;
		return go;
	}
}
