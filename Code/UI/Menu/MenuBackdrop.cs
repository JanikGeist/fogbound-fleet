using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>
/// The menu's living backdrop: the battle's ocean (the engine's <see cref="WaterBody"/> with the <see cref="OceanSurface"/> shader,
/// driven by the <see cref="SetupPreview"/>'s conditions) seen from a camera that drifts slowly over it, plus the sea ambience. No
/// gameplay, no match state. While the play setup shows its preview the camera glides out and circles the previewed map, framing it
/// right of the setup card; while the <see cref="ShipyardPreview"/> shows a ship it goes there. It comes back the way it went: the drift waits meanwhile, and the view turns back
/// to where it started. With <i>Reduce motion</i> the camera holds still and cuts instead of gliding.
/// </summary>
public sealed class MenuBackdrop : Component
{
	/// <summary>Camera that drifts; found in the scene if not set.</summary>
	[Property] public CameraComponent Camera { get; set; }

	/// <summary>Seconds for one full circle of the camera drift.</summary>
	[Property, Range( 30, 600, false )] public float DriftPeriod { get; set; } = 180f;

	/// <summary>Height of the camera above the crests in world units (the swell's height is added).</summary>
	[Property] public float Height { get; set; } = 420f;

	/// <summary>Seconds the camera takes to glide between the drift and the preview.</summary>
	[Property, Range( 0, 5, false )] public float GlideSeconds { get; set; } = 1.4f;

	/// <summary>Seconds for one full circle around the previewed map.</summary>
	[Property, Range( 30, 600, false )] public float PreviewPeriod { get; set; } = 240f;

	private WaterBody _ocean;
	private SetupPreview _preview;
	private ShipyardPreview _shipyard;
	private bool _atShipyard; // which preview the glide goes to or comes back from
	private float _driftTime;
	private float _glide;
	private bool _returning;
	private float _leftAt = 1f; // how far the glide had got (eased) when the way back began
	private float _orbit; // seconds the preview has circled since it was opened
	private float _fieldOfView = 60f; // the scene camera's own

	/// <summary>0 = drifting over the sea, 1 = framing the setup preview or the Shipyard's ship.</summary>
	public float Glide => _glide;

	protected override void OnStart()
	{
		Camera ??= Scene.GetAllComponents<CameraComponent>().FirstOrDefault( c => c.IsMainCamera );
		if ( Camera is not null )
		{
			Camera.ZFar = 2000000; // the sea ends at the far plane: at 80000 its edge showed in the map preview
			Camera.ZNear = 20;
			_fieldOfView = Camera.FieldOfView;
		}

		_ocean = Scene.GetAllComponents<WaterBody>().FirstOrDefault();
		if ( _ocean is null )
		{
			// The battle's ocean (BattlefieldView.Build), so the setup preview shows the sea the match will have.
			var go = new GameObject( false, "Ocean" ) { Parent = GameObject };
			_ocean = go.AddComponent<WaterBody>();
			_ocean.Ocean = true;
			_ocean.Depth = 4000;
			_ocean.Waves = true;
			_ocean.Effects = false;
			_ocean.Reflections = WaterBody.ReflectionType.ScreenSpace;
			_ocean.ReflectionEnvironment = WaterBody.EnvironmentMode.Sky;
			if ( OceanSurface.Create() is { } material )
			{
				_ocean.Material = material;
			}

			go.Enabled = true;
		}

		_preview = Components.GetOrCreate<SetupPreview>();
		_shipyard = Components.GetOrCreate<ShipyardPreview>();
		Components.GetOrCreate<AmbienceLoop>();
	}

	protected override void OnUpdate()
	{
		MusicPlayback.Set( Schiffe.Core.Settings.MusicCue.Menu );
		if ( Camera is null )
		{
			return;
		}

		var still = SettingsStore.Current.ReduceMotion;
		if ( !still )
		{
			_driftTime += Time.Delta * (1f - Eased( _glide )); // waits while the camera is away, so it comes back to where it left
		}

		var target = _preview is not null && (_preview.Showing || _shipyard.Showing) ? 1f : 0f;
		if ( target > 0f && _glide <= 0f )
		{
			_atShipyard = _shipyard.Showing;
			_orbit = 0f;
			_returning = false;
		}
		else if ( target > 0f && _atShipyard != _shipyard.Showing )
		{
			target = 0f; // on the way back from the other preview: finish that first
		}

		if ( target <= 0f && _glide > 0f && !_returning )
		{
			_returning = true;
			_leftAt = Eased( _glide );
			_orbit = MathF.IEEERemainder( _orbit, PreviewPeriod ); // the short way round
		}
		else if ( target > 0f && _returning )
		{
			_returning = false;
			_orbit *= Turned();
		}

		if ( target > 0f && !still )
		{
			_orbit += Time.Delta;
		}

		// A slow frame (first use of a model or shader) delays the glide a little instead of making it jump.
		var step = MathF.Min( Time.Delta, 1f / 30f );
		_glide = still || GlideSeconds <= 0f ? target : _glide.Approach( target, step / GlideSeconds );

		if ( _glide <= 0f && !_shipyard.Showing )
		{
			_shipyard.Clear();
		}

		var a = _driftTime / DriftPeriod * MathF.PI * 2f;
		// Above the swell of the current weather (its height blends with the conditions), so a crest never swallows the camera.
		var height = Height + (2.2f * (_ocean.IsValid() ? _ocean.WaveHeight : 0f));
		var driftPosition = new Vector3( MathF.Cos( a ) * 2500f, MathF.Sin( a ) * 2500f, height );
		var driftRotation = Rotation.LookAt( new Vector3( 0, 0, height - 300f ) - driftPosition, Vector3.Up );
		if ( _glide <= 0f || _preview is null )
		{
			Camera.FieldOfView = _fieldOfView;
			Camera.WorldPosition = driftPosition;
			Camera.WorldRotation = driftRotation;
			return;
		}

		var e = Eased( _glide );
		var turned = Turned();
		if ( _returning && _atShipyard )
		{
			_shipyard.TurnBack( turned );
		}

		var (previewPosition, previewRotation) = _atShipyard
			? _shipyard.Pose( _ocean.IsValid() ? _ocean.WaveHeight : 0f )
			: PreviewPose( (_driftTime + (_orbit * turned)) / PreviewPeriod * MathF.PI * 2f );
		Camera.FieldOfView = MathX.Lerp( _fieldOfView, _atShipyard ? ShipyardPreview.FieldOfView : _fieldOfView, e );
		Camera.WorldPosition = Vector3.Lerp( driftPosition, previewPosition, e );
		Camera.WorldRotation = Rotation.Slerp( driftRotation, previewRotation, e );
	}

	/// <summary>
	/// How much of the player's turn of the view is left: 1 until the way back, then falling faster than the glide, so the camera is
	/// soon on the path it came by.
	/// </summary>
	private float Turned()
	{
		var left = _returning ? MathF.Min( Eased( _glide ) / _leftAt, 1f ) : 1f;
		return left * left;
	}

	private static float Eased( float t ) => t * t * (3f - (2f * t));

	/// <summary>
	/// The preview camera: on a slow circle around the map, looking down at it at a low angle and aimed left of its centre, so the map
	/// sits in the right part of the screen beside the setup card. In the online lobby (<see cref="SetupPreview.Centred"/>) it sits in the middle.
	/// </summary>
	private (Vector3 Position, Rotation Rotation) PreviewPose( float angle )
	{
		var s = _preview.Span;
		var centre = _preview.Centre;
		var around = new Vector3( -MathF.Cos( angle ), -MathF.Sin( angle ), 0f );
		if ( _preview.Centred )
		{
			// Between the two seats of the lobby and above its setup strip: further away, aimed below the map.
			var high = centre + (around * (1.45f * s)) + (Vector3.Up * (1.35f * s));
			return (high, Rotation.LookAt( centre + (around * (0.28f * s)) - high, Vector3.Up ));
		}

		var position = centre + (around * (1.3f * s)) + (Vector3.Up * (0.95f * s));
		var flat = Rotation.LookAt( (centre - position).WithZ( 0f ), Vector3.Up );
		var aim = centre - (flat.Right * (0.4f * s)) + (around * (0.1f * s));
		return (position, Rotation.LookAt( aim - position, Vector3.Up ));
	}
}
