using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>An emplacement as it is shown now, on the water and in the HUD.</summary>
/// <param name="Cell">Its cell: land, for a mine water.</param>
/// <param name="Kind">What it is, or null while the player doesn't know.</param>
/// <param name="Destroyed">True once it was shelled or, for a mine, went off.</param>
/// <param name="Reload">Turns of the other side until it can act again.</param>
/// <param name="Seen">True if the other side knows the cell.</param>
public readonly record struct ShownEmplacement( Coord Cell, EmplacementKind? Kind, bool Destroyed, int Reload, bool Seen );

/// <summary>
/// The emplacements on the islands (GDD §4.6). The enemy's come from the player's public <see cref="TargetBoard"/> only, so nothing hidden can
/// reach the screen. The models belong to <see cref="EmplacementView"/>.
/// </summary>
public sealed partial class BattlefieldView
{
	private readonly IslandField[] _islands = new IslandField[2];
	private readonly List<ShownEmplacement>[] _emplacements = { new(), new() };
	private readonly Dictionary<(int Seat, Coord Cell), EmplacementView> _emplacementViews = new();
	private readonly Dictionary<(int Seat, Coord Cell), GameObject> _craters = new();
	private readonly List<WaterMark>[] _reach = { new(), new() };
	private readonly List<Emplacement>[] _reachShown = { new(), new() };
	private EmplacementView _emplacementGhost;

	/// <summary>Raised when emplacements act on screen.</summary>
	public event System.Action<EmplacementsActed> EmplacementsPresented;

	/// <summary>Counts changes of <see cref="EmplacementsOf"/> (for UI rebuild hashes).</summary>
	public int EmplacementVersion { get; private set; }

	/// <summary>The emplacements of <paramref name="seat"/> as presented: all of the player's, the known ones of the enemy.</summary>
	public IReadOnlyList<ShownEmplacement> EmplacementsOf( int seat ) => _emplacements[seat];

	/// <summary>Where a shot at a cell lands: on the water, or on the ground of an island.</summary>
	public Vector3 TargetPoint( int seat, Coord c )
	{
		var at = CellWorld( seat, c );
		return _grid.IsLand( c ) && _islands[seat].IsValid() ? at + new Vector3( 0, 0, _islands[seat].HeightAt( c ) ) : at;
	}

	/// <summary>True if the islands are ice: a shell throws up snow.</summary>
	internal bool IceLand => _islands[MatchSession.HumanSeat] is { Style: Schiffe.Data.IslandStyle.Ice };

	/// <summary>Where its model stands: not always the middle of the cell, which may hold a lighthouse.</summary>
	internal Vector3 StandOf( int seat, Coord c ) => _grid.IsLand( c ) && _islands[seat].IsValid() ? _islands[seat].StandAt( c ) : CellWorld( seat, c );

	// Toward the other fleet's water.
	private float FacingOf( int seat )
	{
		var to = ZoneOf( 1 - seat ).WorldPosition - ZoneOf( seat ).WorldPosition;
		return MathF.Atan2( to.y, to.x ) * 180f / MathF.PI;
	}

	/// <summary>Shows the emplacements and shelled land as the match stands now. Called whenever everything before has been presented.</summary>
	public void SyncEmplacements( IMatchSession session )
	{
		if ( TornDown || !session.Emplacements.IsActive )
		{
			return;
		}

		var own = session.BoardOf( MatchSession.AiSeat );
		var enemy = session.BoardOf( MatchSession.HumanSeat );
		Show( MatchSession.HumanSeat, session.Emplacements.Placed.Select( e => Shown( e.Cell, e.Kind, own.SiteAt( e.Cell ) ) ).ToList() );
		var final = session.FinalEnemyEmplacements;
		Show( MatchSession.AiSeat, final.Count > 0
			? final.Select( e => Shown( e.Cell, e.Kind, enemy.SiteAt( e.Cell ) ) ).ToList()
			: enemy.Sites.Select( s => Shown( s.Cell, s.Kind, s ) ).ToList() );

		foreach ( var c in _grid.LandCells )
		{
			if ( !own.CanShell( c ) && own.SiteAt( c ) is null )
			{
				AddCrater( MatchSession.HumanSeat, c );
			}

			if ( !enemy.CanShell( c ) )
			{
				Fog?.ClearCell( c ); // the board only says land: its fog thins where a shell fell
			}

			if ( !enemy.CanShell( c ) && enemy.SiteAt( c ) is null )
			{
				AddCrater( MatchSession.AiSeat, c );
			}
		}
	}

	/// <summary>The emplacement held during placement on its candidate cell, and what it would reach. A null cell hides it.</summary>
	public void ShowEmplacementPreview( EmplacementKind? kind, Coord? cell, bool valid, bool lifted = true )
	{
		if ( OwnZone is null || !OwnZone.IsValid() )
		{
			return;
		}

		// One that is taken up again is in hand and nowhere else: its old place is empty until it is put back.
		foreach ( var ((seat, _), view) in _emplacementViews )
		{
			if ( seat == MatchSession.HumanSeat && view.IsValid() )
			{
				view.GameObject.Enabled = !(lifted && kind is not null && view.State.Kind == kind);
			}
		}

		if ( kind is not { } k || cell is not { } c || !valid || !Emplacements.FitsTerrain( _grid, k, c ) )
		{
			DropGhost();
			ShowReach( MatchSession.HumanSeat, Array.Empty<Emplacement>() );
			return;
		}

		ShowReach( MatchSession.HumanSeat, new[] { new Emplacement( k, c ) } );
		if ( !lifted )
		{
			DropGhost();
		}
		else if ( _emplacementGhost is not { } ghost || !ghost.IsValid() || ghost.State.Kind != k || ghost.State.Cell != c )
		{
			DropGhost();
			_emplacementGhost = EmplacementView.Create( _root, StandOf( MatchSession.HumanSeat, c ) + new Vector3( 0, 0, 200f ), FacingOf( MatchSession.HumanSeat ),
				new ShownEmplacement( c, k, false, 0, false ), PaletteColors.Ghost( true ) );
		}
	}

	/// <summary>
	/// The reach of the enemy's known emplacements while the player aims: of the one under the mouse, and of every ready one that counters
	/// <paramref name="order"/>.
	/// </summary>
	public void ShowReach( Coord? hovered, OrderKind? order )
	{
		var wanted = new List<Emplacement>();
		foreach ( var e in _emplacements[MatchSession.AiSeat] )
		{
			var counters = (e.Kind, order) is (EmplacementKind.AntiAir, OrderKind.AirStrike or OrderKind.SpotterPlane ) or (EmplacementKind.TorpedoNet, OrderKind.Torpedo ) or (EmplacementKind.CoastalBattery, OrderKind.Broadside or OrderKind.Bracket );
			if ( e.Kind is { } kind && !e.Destroyed && (e.Cell == hovered || (counters && e.Reload == 0)) )
			{
				wanted.Add( new Emplacement( kind, e.Cell ) );
			}
		}

		ShowReach( MatchSession.AiSeat, wanted );
	}

	/// <summary>The reach of the player's own intact emplacement under the mouse during the battle; null for none.</summary>
	public void ShowOwnReach( Coord? hovered )
	{
		var wanted = new List<Emplacement>();
		foreach ( var e in _emplacements[MatchSession.HumanSeat] )
		{
			if ( e.Cell == hovered && e.Kind is { } kind && !e.Destroyed )
			{
				wanted.Add( new Emplacement( kind, e.Cell ) );
			}
		}

		ShowReach( MatchSession.HumanSeat, wanted );
	}

	/// <summary>Emplacements act: they show what they are. With <paramref name="shotToCome"/> (a scout) the turn is not over and counts down too.</summary>
	internal void PresentActed( EmplacementsActed acted, bool shotToCome, bool effects )
	{
		var role = acted.Defender == MatchSession.HumanSeat ? ShotRole.Outgoing : ShotRole.Incoming;
		var list = new List<ShownEmplacement>( _emplacements[acted.Defender] );
		foreach ( var e in acted.Acting )
		{
			list.RemoveAll( s => s.Cell == e.Cell );
			list.Add( new ShownEmplacement( e.Cell, e.Kind, false, Emplacements.ReloadOf( e.Kind ) + (shotToCome ? 1 : 0), true ) );
			if ( !effects )
			{
				continue;
			}

			// Its own light and sound. What it does to the planes or the torpedo belongs to the OrderStep.
			var at = StandOf( acted.Defender, e.Cell );
			switch ( e.Kind )
			{
				case EmplacementKind.AntiAir:
					Fx.Muzzle( at + new Vector3( 0, 0, 300f ), new Vector3( 0.2f, 0.1f, 1f ), 0.5f, GunSize.AntiAir );
					BattleAudio.Current?.OrderCue( SoundIds.FlakBarrage, at, role, ShotBeat.Miss );
					CaptionBus.Show( CaptionKind.AntiAir );
					break;
				case EmplacementKind.ListeningPost:
					Fx.Ping( at );
					BattleAudio.Current?.OrderCue( SoundIds.ListeningPing, at, role, ShotBeat.Miss );
					CaptionBus.Show( CaptionKind.ListeningPost );
					break;
				case EmplacementKind.CoastalBattery:
					BattleAudio.Current?.OrderCue( SoundIds.BatteryAlarm, at, role, ShotBeat.Miss );
					CaptionBus.Show( CaptionKind.CoastalBattery );
					break;
				default:
					Fx.Flash( at + new Vector3( 0, 0, 300f ), new Color( 1f, 0.8f, 0.4f ) * 6f, 2600f, 0.8f );
					break;
			}
		}

		Show( acted.Defender, list );

		// It turns to the area the broadside gave away: its own shot, at the start of the next turn, goes there.
		if ( effects && acted.Acting.Any( e => e.Kind == EmplacementKind.CoastalBattery ) )
		{
			var attacker = 1 - acted.Defender;
			BatteryOf( acted.Defender )?.AimAt( LitQuarter( attacker ) is { } quarter ? QuarterMiddle( ZoneOf( attacker ), quarter ) : ZoneOf( attacker ).WorldPosition );
		}

		EmplacementsPresented?.Invoke( acted );
	}

	/// <summary>The attacker's own jamming station silences the order just given, and shows itself with it.</summary>
	internal void PresentJammed( int seat, Coord cell, bool effects )
	{
		var list = new List<ShownEmplacement>( _emplacements[seat] );
		list.RemoveAll( s => s.Cell == cell );
		list.Add( new ShownEmplacement( cell, EmplacementKind.JammingStation, false, Emplacements.ReloadOf( EmplacementKind.JammingStation ), true ) );
		Show( seat, list );
		if ( !effects )
		{
			return;
		}

		var at = StandOf( seat, cell );
		Fx.Jam( at );
		BattleAudio.Current?.OrderCue( SoundIds.Jamming, at, seat == MatchSession.HumanSeat ? ShotRole.Outgoing : ShotRole.Incoming, ShotBeat.Miss );
		CaptionBus.Show( CaptionKind.JammingStation );
		if ( _emplacementViews.TryGetValue( (seat, cell), out var view ) && view.IsValid() )
		{
			view.Jam( Fx );
		}
	}

	/// <summary>The coastal battery of <paramref name="seat"/> as far as it is shown and stands; null for none. The enemy's shows once it has acted.</summary>
	internal EmplacementView BatteryOf( int seat )
	{
		foreach ( var ((owner, _), view) in _emplacementViews )
		{
			if ( owner == seat && view.IsValid() && view.State is { Kind: EmplacementKind.CoastalBattery, Destroyed: false } )
			{
				return view;
			}
		}

		return null;
	}

	private static ShownEmplacement Shown( Coord cell, EmplacementKind? kind, EmplacementSite site )
		=> new( cell, kind, site?.Destroyed ?? false, site?.Reload ?? 0, site is not null );

	// A shell on an island: rubble where an emplacement stood, a crater anywhere else.
	private void ApplyLandShot( ShotResolved shot )
	{
		if ( shot.Defender == MatchSession.AiSeat )
		{
			Fog?.ClearCell( shot.Target );
		}

		if ( shot.Result.Outcome != ShotOutcome.Destroyed )
		{
			AddCrater( shot.Defender, shot.Target );
			return;
		}

		ShowGone( shot );
	}

	// What stood or lay there is destroyed, and shows what it was.
	private void ShowGone( ShotResolved shot )
	{
		var list = new List<ShownEmplacement>( _emplacements[shot.Defender] );
		var kind = shot.Result.Outcome == ShotOutcome.Mine ? EmplacementKind.Mine : shot.Result.Emplacement;
		list.RemoveAll( s => s.Cell == shot.Target );
		list.Add( new ShownEmplacement( shot.Target, kind, true, 0, true ) );
		Show( shot.Defender, list );
	}

	private void Show( int seat, List<ShownEmplacement> states )
	{
		states.Sort( ( a, b ) => _grid.IndexOf( a.Cell ).CompareTo( _grid.IndexOf( b.Cell ) ) );
		if ( states.SequenceEqual( _emplacements[seat] ) )
		{
			return;
		}

		foreach ( var old in _emplacements[seat].Except( states ) )
		{
			if ( _emplacementViews.TryGetValue( (seat, old.Cell), out var kept ) && kept.IsValid() && states.Any( s => s.Cell == old.Cell && kept.TryUpdate( s ) ) )
			{
				continue; // the same thing with another number on it
			}

			if ( _emplacementViews.Remove( (seat, old.Cell), out var view ) && view.IsValid() )
			{
				view.GameObject.Destroy();
			}
		}

		foreach ( var s in states.Except( _emplacements[seat] ) )
		{
			if ( _emplacementViews.TryGetValue( (seat, s.Cell), out var kept ) && kept.IsValid() )
			{
				continue;
			}

			_emplacementViews[(seat, s.Cell)] = EmplacementView.Create( _root, StandOf( seat, s.Cell ), FacingOf( seat ), s, null );
		}

		_emplacements[seat] = states;
		EmplacementVersion++;
		ClearGround( seat );
	}

	// No tree or hut grows through an emplacement, and a shell leaves none standing. Only what is shown counts, so the enemy's gaps tell nothing new.
	private void ClearGround( int seat )
	{
		if ( _islands[seat].IsValid() )
		{
			_islands[seat].Clear( _emplacements[seat].Where( e => _grid.IsLand( e.Cell ) ).Select( e => (StandOf( seat, e.Cell ), 0.34f * CellSize) )
				.Concat( _craters.Keys.Where( k => k.Seat == seat ).Select( k => (StandOf( seat, k.Cell ), 0.25f * CellSize) ) ) );
		}
	}

	private void AddCrater( int seat, Coord c )
	{
		if ( !_craters.ContainsKey( (seat, c) ) )
		{
			_craters[(seat, c)] = EmplacementView.Crater( _root, StandOf( seat, c ), $"Shelled {c}" );
			ClearGround( seat );
		}
	}

	private void ShowReach( int seat, IReadOnlyList<Emplacement> of )
	{
		if ( of.SequenceEqual( _reachShown[seat] ) )
		{
			return;
		}

		_reachShown[seat] = new List<Emplacement>( of );
		var cells = new HashSet<Coord>();
		var islands = Emplacements.Islands( _grid );
		foreach ( var e in of )
		{
			foreach ( var c in _grid.AllCells )
			{
				if ( e.Kind == EmplacementKind.AntiAir ? Emplacements.InAntiAirRange( e.Cell, c )
					: e.Kind == EmplacementKind.CoastalBattery ? Emplacements.InCoastalRange( e.Cell, c )
					: e.Kind == EmplacementKind.TorpedoNet && Emplacements.InNet( _grid, islands, e.Cell, c ) )
				{
					cells.Add( c );
				}
			}
		}

		var marks = _reach[seat];
		var used = 0;
		foreach ( var c in cells )
		{
			if ( !_grid.IsWater( c ) )
			{
				continue; // the ground would hide it
			}

			// Outlined where the area ends, so the whole reach reads as one shape.
			var sides = (cells.Contains( c.Offset( 0, -1 ) ) ? 0 : 1) | (cells.Contains( c.Offset( -1, 0 ) ) ? 0 : 2)
				| (cells.Contains( c.Offset( 0, 1 ) ) ? 0 : 4) | (cells.Contains( c.Offset( 1, 0 ) ) ? 0 : 8);
			if ( used == marks.Count )
			{
				marks.Add( WaterMark.Create( ZoneOf( seat ), $"Reach {used}" ) );
			}

			marks[used++].Show( MarkShape.Area, c.X, c.Y, new Color( 2.4f, 0.75f, 0.12f, 1f ), sides );
		}

		for ( var i = used; i < marks.Count; i++ )
		{
			marks[i].Hide();
		}
	}

	private void DropGhost()
	{
		if ( _emplacementGhost.IsValid() )
		{
			_emplacementGhost.GameObject.Destroy();
		}

		_emplacementGhost = null;
	}

	// The objects go with the battlefield's root; the next sync builds them again.
	private void ForgetEmplacements()
	{
		_emplacementViews.Clear();
		_craters.Clear();
		_emplacementGhost = null;
		for ( var seat = 0; seat < 2; seat++ )
		{
			_islands[seat] = null;
			_emplacements[seat] = new List<ShownEmplacement>();
			_reach[seat].Clear();
			_reachShown[seat].Clear();
		}

		EmplacementVersion++;
	}
}
