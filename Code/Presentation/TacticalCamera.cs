using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// Tactical camera rig: a high angle (~50°) over one zone with the whole grid in frame, blending smoothly between
/// presets that the director picks by turn (<see cref="TurnCamera"/>: shots are watched in the overview of both zones).
/// On top of the preset the player has a <b>limited</b> view change (right-drag to orbit, wheel to zoom to the mouse, the mouse at the edge of the screen to move a zoomed-in view, <c>Home</c> to
/// reset; limits in <see cref="CameraOrbit"/>). Holding <c>Tab</c> in battle (<see cref="OverviewKeyEnabled"/>) pulls the view out
/// to the overview of both zones and lets go of it smoothly on release. <i>Reduce motion</i> turns off shake and orbit drift.
/// </summary>
public sealed class TacticalCamera : Component
{
	private const float FastBlend = 12f;
	private const float EdgeMargin = 0.025f; // of the screen height: the strip along the edges that moves a zoomed-in view
	private const float EdgeSpeed = 0.8f; // of the camera's distance per second, so it feels the same at every zoom
	private const float SettleFraction = 0.06f; // of the zone size: close enough to call the framing reached
	private const float ArriveFraction = 0.02f; // of the zone size, a fifth of a cell: still enough to pick a cell under the mouse

	/// <summary>The battlefield to frame.</summary>
	[Property] public BattlefieldView Battlefield { get; set; }

	/// <summary>Blend speed (1/s) when the preset changes.</summary>
	[Property] public float BlendSpeed { get; set; } = 3.5f;

	/// <summary>The preset being framed.</summary>
	public CameraPreset Preset
	{
		get => _preset;
		set
		{
			if ( _preset != value )
			{
				_preset = value;
				_sincePresetChange = 0f;
				Settled = false;
				Arrived = false;
				Orbit.Reset(); // the player's view belongs to one framing
			}
		}
	}

	/// <summary>True once the view has (nearly) arrived at the current preset; false from the moment the preset changes.</summary>
	public bool Settled { get; private set; }

	/// <summary>
	/// True once the view stands still enough to pick a cell with the mouse; false from the moment the framing changes. Unlike
	/// <see cref="Settled"/> it stays true while the player turns or zooms: only the camera's own moves take the aim away.
	/// </summary>
	public bool Arrived { get; private set; }

	/// <summary>True while the player has locked the framing (the director sets it): nothing waits for a camera move then.</summary>
	public bool Locked { get; set; }

	/// <summary>The player's orbit and zoom on top of the preset.</summary>
	public CameraOrbit Orbit { get; } = new();

	/// <summary>Drift and shake, with the reduce-motion switch.</summary>
	public CameraMotion Motion { get; } = new();

	/// <summary>True while a short shot (<see cref="Follow"/>) has the view.</summary>
	public bool IsFollowing => _follow is not null;

	private Func<float, (Vector3 Position, Vector3 LookAt)> _follow;
	private float _followFor;
	private float _followLeadIn;
	private float _followEnd;
	private (Vector3 Position, Rotation Rotation, float Fov) _followFrom;

	/// <summary>
	/// Hands the view to a short shot: it glides in over <paramref name="leadIn"/> seconds, stays with <paramref name="shot"/> (seconds since
	/// the start → position and look-at point) and gives the view back to the preset (the locked one too) after <paramref name="seconds"/>. The player ends it
	/// at any time by skipping, turning, zooming or holding the overview.
	/// </summary>
	public void Follow( Func<float, (Vector3 Position, Vector3 LookAt)> shot, float leadIn, float seconds )
	{
		if ( Camera is not { } cam || OverviewHeld )
		{
			return;
		}

		_follow = shot;
		_followFor = 0f;
		_followLeadIn = leadIn;
		_followEnd = seconds;
		_followFrom = (cam.WorldPosition, cam.WorldRotation, cam.FieldOfView);
	}

	/// <summary>Ends the shot, if there is one; the view eases back to the preset. False if there was none.</summary>
	public bool CancelFollow()
	{
		if ( _follow is null )
		{
			return false;
		}

		_follow = null;
		_sincePresetChange = 0f; // back at the gentle speed
		Settled = false;
		Arrived = false;
		return true;
	}

	private bool UpdateFollow( float dt )
	{
		if ( _follow is null )
		{
			return false;
		}

		_followFor += dt;
		if ( _followFor >= _followEnd || OverviewHeld )
		{
			CancelFollow();
			return false;
		}

		var (at, look) = _follow( _followFor );
		var rotation = Rotation.LookAt( (look - at).Normal, Vector3.Up );
		var k = System.Math.Clamp( _followFor / MathF.Max( 0.01f, _followLeadIn ), 0f, 1f );
		k = k * k * (3f - (2f * k));
		Camera.WorldPosition = Vector3.Lerp( _followFrom.Position, at, k );
		Camera.WorldRotation = Rotation.Slerp( _followFrom.Rotation, rotation, k );
		Camera.FieldOfView = _followFrom.Fov.LerpTo( 55f, k );
		Settled = false;
		Arrived = false;
		return true;
	}

	/// <summary>The rig of the running scene, or null.</summary>
	public static TacticalCamera Current { get; private set; }

	/// <summary>True while the player may steer the view (off while a menu is open).</summary>
	public static bool InputEnabled { get; set; } = true;

	/// <summary>True while holding the overview key may pull the view out (the battle UI sets it: battle phase only).</summary>
	public static bool OverviewKeyEnabled { get; set; }

	/// <summary>True while the player holds the overview view (the key is down and allowed).</summary>
	public bool OverviewHeld { get; private set; }

	/// <summary>Shows the overview as if the player held the key: a hovered order card points at a ship outside the aiming view.</summary>
	public bool Peek { get; set; }

	/// <summary>The framing actually shown: the overview while it is held, else <see cref="Preset"/>.</summary>
	public CameraPreset Shown => OverviewHeld ? CameraPreset.Overview : _preset;

	private CameraPreset _preset = CameraPreset.OwnZone;
	private CameraComponent _camera;
	private Vector2 _pointer; // last frame, and whether the button that turns the view was down
	private bool _turning;
	private bool _snapped;
	private float _sincePresetChange = 10f;

	/// <summary>The camera driven.</summary>
	public CameraComponent Camera => _camera ??= Components.Get<CameraComponent>() ?? Scene.Camera;

	/// <summary>Jumps to the current preset without blending.</summary>
	public void Snap() => _snapped = false;

	/// <summary>An impact shakes the camera (nothing under reduce motion).</summary>
	public void Shake( float amount ) => Motion.Shake( amount );

	/// <summary>Position, look-at point and field of view of a preset, for the layout the battlefield was built with.</summary>
	public (Vector3 Position, Vector3 LookAt, float Fov) Framing( CameraPreset preset )
	{
		var own = Battlefield.OwnZone;
		var enemy = Battlefield.EnemyZone;
		var s = MathF.Max( own.Extent.x, own.Extent.y );
		var stacked = Battlefield.Layout == BattlefieldLayout.Stacked;
		Vector3 Zone( ZoneFrame z ) => z.WorldPosition;
		var mid = (Zone( own ) + Zone( enemy )) * 0.5f;
		return preset switch
		{
			CameraPreset.EnemyZone => (Zone( enemy ) + new Vector3( -1.2f * s, 0, 1.5f * s ), Zone( enemy ) + new Vector3( -0.06f * s, 0, 0 ), 55f),
			CameraPreset.Overview when stacked => (mid + new Vector3( -2.3f * s, 0, 2.5f * s ), mid + new Vector3( -0.05f * s, 0, 0 ), 62f),
			CameraPreset.Overview => (mid + new Vector3( -1.55f * s, 0, 1.55f * s ), mid + new Vector3( -0.1f * s, 0, 0 ), 70f),
			_ => (Zone( own ) + new Vector3( -1.2f * s, 0, 1.5f * s ), Zone( own ) + new Vector3( -0.06f * s, 0, 0 ), 55f),
		};
	}

	protected override void OnStart() => Current = this;

	protected override void OnDestroy()
	{
		OverviewKeyEnabled = false;
		if ( Current == this )
		{
			Current = null;
		}
	}

	protected override void OnUpdate()
	{
		if ( Battlefield?.OwnZone is null || Camera is null )
		{
			return;
		}

		var dt = Time.Delta;
		_sincePresetChange += dt;
		Motion.ReduceMotion = SettingsStore.Current.ReduceMotion;
		Motion.Update( dt );
		HandleInput();
		if ( UpdateFollow( dt ) )
		{
			_snapped = true;
			return;
		}

		// The held overview is shown as it is: the player's orbit belongs to the preset and is back on release.
		var held = OverviewHeld;
		var (pos, look, fov) = Framing( Shown );
		if ( !held )
		{
			look += new Vector3( Orbit.PanX, Orbit.PanY, 0f );
			pos += new Vector3( Orbit.PanX, Orbit.PanY, 0f );
		}

		var yaw = (held ? 0f : Orbit.Yaw) + Motion.DriftYaw( Time.Now );
		var pitch = (held ? 0f : Orbit.Pitch) + Motion.DriftPitch( Time.Now );
		(pos, var rot) = Orbited( pos, look, yaw, pitch, held ? 1f : Orbit.Zoom );

		var speed = _sincePresetChange < 1.2f ? BlendSpeed : FastBlend;
		var k = _snapped ? 1f - MathF.Exp( -speed * dt ) : 1f;
		_snapped = true;

		var (sx, sy, sz) = Motion.ShakeOffset( Time.Now );
		var next = Vector3.Lerp( Camera.WorldPosition, pos, k );
		var left = Vector3.DistanceBetween( next, pos ) / MathF.Max( Battlefield.OwnZone.Extent.x, Battlefield.OwnZone.Extent.y );
		Settled = left < SettleFraction;
		Arrived |= left < ArriveFraction;
		Camera.WorldPosition = next + new Vector3( sx, sy, sz );
		Camera.WorldRotation = Rotation.Slerp( Camera.WorldRotation, rot, k );
		Camera.FieldOfView = Camera.FieldOfView + ((fov - Camera.FieldOfView) * k);
		Camera.ZNear = 20;
		Camera.ZFar = 500000;
	}

	// The preset's view turned about its look-at point: yaw about the vertical axis, pitch about the camera's right axis.
	private static (Vector3 Position, Rotation Rotation) Orbited( Vector3 pos, Vector3 look, float yaw, float pitch, float zoom )
	{
		var offset = pos - look;
		offset = Rotation.FromAxis( Vector3.Up, yaw ) * offset;
		var right = Vector3.Cross( Vector3.Up, offset.Normal ).Normal;
		offset = Rotation.FromAxis( right, pitch ) * offset;
		var position = look + (offset * zoom);
		return (position, Rotation.LookAt( (look - position).Normal, Vector3.Up ));
	}

	private void ZoomToPointer( float notches )
	{
		// From where the view is heading, not where the blend has got to: several notches in a row would drift off the mouse.
		var (pos, look, _) = Framing( _preset );
		var pan = new Vector3( Orbit.PanX, Orbit.PanY, 0f );
		var (from, facing) = Orbited( pos + pan, look + pan, Orbit.Yaw, Orbit.Pitch, Orbit.Zoom );
		var seen = Camera.ScreenPixelToRay( PointerInput.Position );
		var ray = new Ray( from, facing * (Camera.WorldRotation.Inverse * seen.Forward) );
		var target = new Vector2( Orbit.PanX, Orbit.PanY ); // the pointer is above the horizon: zoom to the middle
		if ( ray.Forward.z < -0.0001f )
		{
			var hit = ray.Position + (ray.Forward * ((look.z - ray.Position.z) / ray.Forward.z)) - look;
			target = new Vector2( hit.x, hit.y );
		}

		var reach = Reach( look );
		Orbit.Wheel( notches, target.x, target.y, reach.x, reach.y );
	}

	// The mouse at the edge of the screen moves a zoomed-in view that way, along the sea.
	private void PanAtEdges( float dt )
	{
		if ( Orbit.Zoom >= 1f || IsFollowing || (!Application.IsFocused && PointerInput.Override is null) || PointerInput.SecondaryDown )
		{
			return;
		}

		var mouse = PointerInput.Position;
		var (right, up) = CameraOrbit.EdgePush( mouse.x, mouse.y, Screen.Width, Screen.Height, Screen.Height * EdgeMargin );
		if ( right == 0f && up == 0f )
		{
			return;
		}

		var (pos, look, _) = Framing( _preset );
		var forward = Rotation.FromAxis( Vector3.Up, Orbit.Yaw ) * (look - pos).WithZ( 0f ).Normal;
		var move = ((forward * up) + (Vector3.Cross( forward, Vector3.Up ) * right)) * (Vector3.DistanceBetween( pos, look ) * Orbit.Zoom * EdgeSpeed * dt);
		var reach = Reach( look );
		Orbit.Move( move.x, move.y, reach.x, reach.y );
	}

	// How far the framed zones extend from the look-at point: one zone, or both in the overview.
	private Vector2 Reach( Vector3 look )
	{
		Vector2 Of( ZoneFrame z ) => new(
			MathF.Abs( z.WorldPosition.x - look.x ) + (z.Extent.x * 0.5f),
			MathF.Abs( z.WorldPosition.y - look.y ) + (z.Extent.y * 0.5f) );
		var own = Of( Battlefield.OwnZone );
		var enemy = Of( Battlefield.EnemyZone );
		return _preset switch
		{
			CameraPreset.OwnZone => own,
			CameraPreset.EnemyZone => enemy,
			_ => new Vector2( MathF.Max( own.x, enemy.x ), MathF.Max( own.y, enemy.y ) ),
		};
	}

	private void HandleInput()
	{
		// From the pointer, not Input.MouseDelta: that only moves while the mouse is captured, and here the cursor is always visible.
		var moved = PointerInput.Position - _pointer;
		_pointer = PointerInput.Position;
		var turning = PointerInput.SecondaryDown;
		if ( !_turning )
		{
			moved = Vector2.Zero; // the way to where the button went down doesn't count
		}

		_turning = turning;
		var held = OverviewKeyEnabled && InputEnabled && (Peek || KeyboardNav.OverviewHeld());
		if ( held != OverviewHeld )
		{
			OverviewHeld = held;
			_sincePresetChange = 0f; // blend at the gentle speed both ways
			Settled = false;
			Arrived = false;
		}

		if ( InputEnabled && !OverviewHeld )
		{
			PanAtEdges( Time.Delta ); // over the HUD too: its panels reach into the strip
		}

		if ( !InputEnabled || UiInputState.PointerOverUi || OverviewHeld )
		{
			return;
		}

		if ( turning && moved != Vector2.Zero )
		{
			CancelFollow();
			Orbit.Drag( moved.x, moved.y );
		}

		if ( Input.MouseWheel.y != 0f )
		{
			if ( !CancelFollow() )
			{
				ZoomToPointer( Input.MouseWheel.y );
			}
		}

		if ( Input.Keyboard.Pressed( "home" ) )
		{
			Orbit.Reset();
		}
	}
}

/// <summary>
/// Holds the presentation until the camera has arrived at a preset, so a volley is fired in view: the
/// player's click pulls the camera back to the overview first, then the ship fires. Ends at once if the camera is already
/// there, the player has locked it, or there is no rig; the timeout keeps it from ever holding the match up.
/// </summary>
public sealed class FramingStep : IPresentationStep
{
	private readonly CameraPreset _preset;

	/// <summary>Creates the step for <paramref name="preset"/>.</summary>
	public FramingStep( CameraPreset preset ) => _preset = preset;

	/// <inheritdoc />
	public float Timeout => 2f;

	/// <inheritdoc />
	public bool Update( float dt ) => TacticalCamera.Current is not { } cam || cam.Locked || (cam.Preset == _preset && cam.Settled);

	/// <inheritdoc />
	public void Complete()
	{
	}
}
