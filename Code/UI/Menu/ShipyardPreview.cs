using Schiffe.Core.Flags;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>
/// The Shipyard's ship: one <see cref="ShipView"/> afloat on the menu ocean in the chosen paint, and the camera orbit the player turns
/// around it. <see cref="MenuBackdrop"/> puts the camera there while <see cref="Showing"/>. The orbit idles round slowly until
/// the player takes over (never with <i>Reduce motion</i>).
/// </summary>
public sealed class ShipyardPreview : Component
{
	private const float CellSize = 1600f;
	private const float StartAzimuth = -38f; // off the bow, with the sun behind the camera, on the side the menu's drift camera comes from
	private const float StartElevation = 17f;
	private const float FlagAzimuth = 145f; // from astern: the after guns would hide it from ahead
	private const float FlagElevation = 16f;
	private const float FlagDistance = 0.13f; // of the distance that shows the whole ship

	/// <summary>Horizontal field of view the ship is seen with (narrower than the menu's, so the hull isn't distorted).</summary>
	public const float FieldOfView = 38f;

	/// <summary>Where the ship lies: away from the menu's drift camera, so the glide never passes through the hull.</summary>
	private static readonly Vector3 Berth = new( -14000f, 6000f, 0f );

	/// <summary>Degrees per second the view turns by itself.</summary>
	[Property, Range( 0, 30, false )] public float IdleTurn { get; set; } = 7f;

	/// <summary>True while the Shipyard shows a ship.</summary>
	public bool Showing { get; private set; }

	/// <summary>Share of the screen's width the sidebar covers (the ship is centred in the rest).</summary>
	public float SidebarShare { get; set; }

	/// <summary>The ship on show, or null.</summary>
	public ShipView Ship { get; private set; }

	/// <summary>
	/// The flag the ship flies. The flag maker sets the design being edited, as often as it likes; null goes back to the player's own
	/// (<see cref="Loadout.Flag"/>).
	/// </summary>
	public FlagDesign Flag
	{
		get => _flag ?? Loadout.Flag;
		set
		{
			_flag = value;
			if ( Ship.IsValid() )
			{
				Ship.Flag = Flag;
			}
		}
	}

	/// <summary>Where the player turned the view to (azimuth, elevation, zoom), for verification.</summary>
	public (float Azimuth, float Elevation, float Zoom) View => (_azimuth, _elevation, _zoom);

	private GameObject _root;
	private string _classId;
	private ShipLivery _livery;
	private FlagDesign _flag;
	private bool _idle;
	private float _azimuth = StartAzimuth;
	private float _elevation = StartElevation;
	private float _zoom = 1f;
	private float _shownAzimuth = StartAzimuth;
	private float _shownElevation = StartElevation;
	private float _shownZoom = 1f;
	private float _focus; // 0 looks at the whole ship, 1 at its flag
	private float _shownFocus;
	private float _shownLength;
	private (float Azimuth, float Elevation, float Zoom, float Focus) _left; // the view when the player went back

	/// <summary>Shows a class in a paint; cheap when nothing changed.</summary>
	public void Show( string classId, ShipPaint paint )
	{
		if ( !Showing )
		{
			ResetView();
			_idle = true;
			if ( !Ship.IsValid() ) // else the camera is still on its way back: carry on from there
			{
				_shownAzimuth = _azimuth;
				_shownElevation = _elevation;
				_shownZoom = _zoom;
				_shownFocus = _focus;
				_shownLength = 0f;
			}
		}

		Showing = true;
		var livery = ShipLivery.ForPaint( paint );
		if ( _classId != classId || !Ship.IsValid() )
		{
			_classId = classId;
			_livery = livery;
			Build();
		}
		else if ( _livery != livery )
		{
			_livery = livery;
			Ship.Livery = livery;
		}
	}

	/// <summary>Hands the camera back to the drift. The ship stays until the camera is back (<see cref="Clear"/>).</summary>
	public void Hide()
	{
		Showing = false;
		var turns = MathF.Round( (_shownAzimuth - StartAzimuth) / 360f ) * 360f; // the short way round
		_left = (_shownAzimuth - turns, _shownElevation, _shownZoom, _shownFocus);
	}

	/// <summary>
	/// Turns the view back to the first one while the camera leaves, so it goes the way it came: 1 = as the player left it, 0 = the
	/// first view.
	/// </summary>
	public void TurnBack( float amount )
	{
		_azimuth = _shownAzimuth = MathX.Lerp( StartAzimuth, _left.Azimuth, amount );
		_elevation = _shownElevation = MathX.Lerp( StartElevation, _left.Elevation, amount );
		_zoom = _shownZoom = MathX.Lerp( 1f, _left.Zoom, amount );
		_focus = _shownFocus = _left.Focus * amount;
	}

	/// <summary>Removes the ship once the camera is back; cheap when there is none.</summary>
	public void Clear()
	{
		if ( _root is null )
		{
			return;
		}

		_classId = null;
		_root?.Destroy();
		_root = null;
		Ship = null;
	}

	/// <summary>Turns the view by degrees; the player has taken over.</summary>
	public void Turn( float azimuth, float elevation )
	{
		_idle = false;
		_azimuth += azimuth;
		_elevation = Math.Clamp( _elevation + elevation, 2f, 88f );
	}

	/// <summary>Moves closer (negative steps) or away.</summary>
	public void Zoom( float steps )
	{
		_idle = false;
		_zoom = Math.Clamp( _zoom * MathF.Pow( 1.12f, steps ), 0.4f, 1.5f );
	}

	/// <summary>Back to the first view.</summary>
	public void ResetView() => LookFrom( StartAzimuth, StartElevation, 1f );

	/// <summary>The steep view of the tactical camera, where mostly the deck shows.</summary>
	public void BattleView() => LookFrom( -20f, 56f, 1.15f );

	/// <summary>Close to the flag, from the side where its face shows.</summary>
	public void FlagView() => LookFrom( FlagAzimuth, FlagElevation, 1f, focus: 1f );

	private void LookFrom( float azimuth, float elevation, float zoom, float focus = 0f )
	{
		_idle = false;
		_focus = focus;
		_azimuth = azimuth + (MathF.Round( (_azimuth - azimuth) / 360f ) * 360f); // the short way round
		_elevation = elevation;
		_zoom = zoom;
	}

	private void Build()
	{
		_root?.Destroy();
		_root = new GameObject( true, "Shipyard (runtime)" ) { Parent = GameObject };
		_root.WorldPosition = Berth;
		var zone = _root.AddComponent<ZoneFrame>();
		zone.Columns = 5;
		zone.Rows = 5;
		zone.CellSize = CellSize;
		var length = RuleSetPresets.Classes.FirstOrDefault( s => s.Id.Value == _classId )?.Length ?? 3;
		var placement = new ShipPlacement( new ShipClassId( _classId ), new Coord( 0, 2 ), Orientation.Horizontal, length );
		Ship = ShipView.Create( _root, zone, placement, _livery, $"Shipyard {_classId}" );
		Ship.Flag = Flag;
	}

	/// <summary>Where a victory effect plays in the preview: over the ship on show, sized to it. Null without a ship.</summary>
	private VictoryStage EffectStage() => _root.IsValid() && Ship.IsValid()
		? new VictoryStage( _root, new[] { Ship }, Ship.Float.Anchor.WithZ( 0f ), Ship.Float.Length * 0.5f )
		: null;

	protected override void OnEnabled() => VictoryEffects.PreviewStage = EffectStage;

	protected override void OnDisabled()
	{
		VictoryEffects.StopPreview();
		VictoryEffects.PreviewStage = null;
	}

	protected override void OnUpdate()
	{
		if ( !Showing || !Ship.IsValid() )
		{
			return;
		}

		var still = SettingsStore.Current.ReduceMotion;
		if ( _idle && !still )
		{
			_azimuth += IdleTurn * Time.Delta;
		}

		var k = still ? 1f : 1f - MathF.Exp( -9f * Time.Delta );
		_shownAzimuth = MathX.Lerp( _shownAzimuth, _azimuth, k );
		_shownElevation = MathX.Lerp( _shownElevation, _elevation, k );
		_shownZoom = MathX.Lerp( _shownZoom, _zoom, k );
		_shownFocus = MathX.Lerp( _shownFocus, _focus, k );
		_shownLength = _shownLength <= 0f ? Ship.Float.Length : MathX.Lerp( _shownLength, Ship.Float.Length, k );
	}

	/// <summary>The camera pose for the current view: the whole ship fits beside the sidebar, whatever its length.</summary>
	public (Vector3 Position, Rotation Rotation) Pose( float waveHeight )
	{
		var aspect = Screen.Width / MathF.Max( 1f, Screen.Height );
		var tanX = MathF.Tan( FieldOfView * MathF.PI / 360f );
		var length = _shownLength > 0f ? _shownLength : 4000f;
		var distance = MathF.Max( length * 0.6f / (tanX * (1f - SidebarShare)), length * 0.34f / (tanX / aspect) ) * _shownZoom;

		var centre = (Ship.IsValid() ? Ship.Float.Anchor : Berth) + (Vector3.Up * length * 0.05f);
		if ( _shownFocus > 0f && Ship.IsValid() && Ship.FlagPosition is { } flag )
		{
			centre = Vector3.Lerp( centre, flag, _shownFocus );
			distance *= MathX.Lerp( 1f, FlagDistance, _shownFocus );
		}

		var (a, e) = (_shownAzimuth * MathF.PI / 180f, _shownElevation * MathF.PI / 180f);
		var outward = new Vector3( MathF.Cos( a ) * MathF.Cos( e ), MathF.Sin( a ) * MathF.Cos( e ), MathF.Sin( e ) );
		var position = centre + (outward * distance);
		position.z = MathF.Max( position.z, 60f + (2.2f * waveHeight) ); // never inside a crest

		// Turning the camera towards the sidebar puts the ship in the middle of the free part.
		var facing = Rotation.LookAt( centre - position, Vector3.Up );
		var aim = centre - (facing.Right * (SidebarShare * tanX * distance));
		return (position, Rotation.LookAt( aim - position, Vector3.Up ));
	}
}
