#nullable enable

using System;

namespace Schiffe.Presentation;

/// <summary>Camera framings (GDD §9). Each exists for both battlefield layouts.</summary>
public enum CameraPreset
{
	/// <summary>The player's fleet (placement).</summary>
	OwnZone,

	/// <summary>Enemy waters (the player's turn, aiming).</summary>
	EnemyZone,

	/// <summary>Both zones: shots in flight, the opponent's turn, the end of the match.</summary>
	Overview,
}

/// <summary>
/// Which framing a battle shows (GDD §9). Shots are watched in the <see cref="CameraPreset.Overview"/>, so the shell leaves one
/// zone and lands in the other in one view, and the view stays out through the opponent's turn. When the turn is the player's
/// again and the last shots have been shown, it waits <see cref="ReturnDelay"/> so the player sees the hit, then goes back to
/// enemy waters. A framing the player locked (<see cref="ToggleLock"/>) overrides all of that. Engine-free so the rule is unit tested.
/// </summary>
public sealed class TurnCamera
{
	/// <summary>Seconds the overview holds after the last shot is shown before the player's aiming view returns.</summary>
	public const float ReturnDelay = 1f;

	private bool _away;
	private float _settled;

	/// <summary>The framing the player locked, or null while the camera follows the turns. Outlives <see cref="Reset"/>, so a rematch keeps it.</summary>
	public CameraPreset? Locked { get; private set; }

	/// <summary>The framing the player aims in: enemy waters, or the locked one.</summary>
	public CameraPreset AimPreset => Locked ?? CameraPreset.EnemyZone;

	/// <summary>Locks the framing on screen, or lets the camera follow the turns again if one is locked.</summary>
	public void ToggleLock( CameraPreset shown ) => Locked = Locked is null ? shown : null;

	/// <summary>A new battle: the player's first turn starts in the aiming view.</summary>
	public void Reset()
	{
		_away = false;
		_settled = 0f;
	}

	/// <summary>The framing for this frame, <paramref name="dt"/> seconds after the last one.</summary>
	public CameraPreset Update( float dt, bool playerTurn, bool presenting )
	{
		var byTurn = ByTurn( dt, playerTurn, presenting ); // keeps running under a lock, so unlocking joins the turn where it is
		return Locked ?? byTurn;
	}

	private CameraPreset ByTurn( float dt, bool playerTurn, bool presenting )
	{
		if ( presenting || !playerTurn )
		{
			_away = true;
			_settled = 0f;
			return CameraPreset.Overview;
		}

		if ( _away )
		{
			_settled += dt;
			if ( _settled < ReturnDelay )
			{
				return CameraPreset.Overview;
			}

			_away = false;
		}

		return CameraPreset.EnemyZone;
	}
}

/// <summary>
/// The player's limited view change on top of a camera preset (GDD §9): yaw and pitch offsets, a zoom factor and the
/// pan that zooming to the mouse brings, all clamped, so the view never leaves the sea the preset frames. Engine-free so the limits are unit tested.
/// </summary>
public sealed class CameraOrbit
{
	/// <summary>Largest yaw offset either way, in degrees.</summary>
	public const float MaxYaw = 28f;

	/// <summary>Lowest pitch offset (looks flatter), in degrees. The tactical camera never reaches the grazing view (PoC F21).</summary>
	public const float MinPitch = -8f;

	/// <summary>Highest pitch offset (looks steeper), in degrees.</summary>
	public const float MaxPitch = 14f;

	/// <summary>Closest zoom (fraction of the preset's distance): half a ship fills the screen and its flag can be read.</summary>
	public const float MinZoom = 0.065f;

	/// <summary>Farthest zoom.</summary>
	public const float MaxZoom = 1.3f;

	private const float DegreesPerPixelYaw = 0.12f;
	private const float DegreesPerPixelPitch = 0.08f;
	private const float ZoomPerNotch = 0.14f;

	/// <summary>Yaw offset in degrees.</summary>
	public float Yaw { get; private set; }

	/// <summary>Pitch offset in degrees.</summary>
	public float Pitch { get; private set; }

	/// <summary>Zoom factor on the distance to the look-at point (below 1 is closer).</summary>
	public float Zoom { get; private set; } = 1f;

	/// <summary>Shift of the look-at point along world X, from zooming towards the mouse.</summary>
	public float PanX { get; private set; }

	/// <summary>Shift of the look-at point along world Y.</summary>
	public float PanY { get; private set; }

	/// <summary>True while the view is the preset's own.</summary>
	public bool IsDefault => Yaw == 0f && Pitch == 0f && Zoom == 1f && PanX == 0f && PanY == 0f;

	/// <summary>A mouse drag of <paramref name="dx"/> and <paramref name="dy"/> pixels.</summary>
	public void Drag( float dx, float dy )
	{
		Yaw = Math.Clamp( Yaw - (dx * DegreesPerPixelYaw), -MaxYaw, MaxYaw );
		Pitch = Math.Clamp( Pitch + (dy * DegreesPerPixelPitch), MinPitch, MaxPitch );
	}

	/// <summary>
	/// Mouse wheel notches, positive zooms in. The sea point under the mouse, (<paramref name="x"/>, <paramref name="y"/>) from
	/// the preset's look-at point, stays where it is on screen. It counts only up to the framed area's half size
	/// (<paramref name="reachX"/>, <paramref name="reachY"/>). Zooming out eases back to the preset's centre, reached at zoom 1.
	/// </summary>
	public void Wheel( float notches, float x = 0f, float y = 0f, float reachX = 0f, float reachY = 0f )
	{
		var before = Zoom;
		Zoom = Math.Clamp( Zoom * MathF.Pow( 1f - ZoomPerNotch, notches ), MinZoom, MaxZoom );
		PanX = PanTo( PanX, x, reachX, Zoom / before );
		PanY = PanTo( PanY, y, reachY, Zoom / before );
	}

	/// <summary>
	/// Moves the look-at point by (<paramref name="x"/>, <paramref name="y"/>) world units, within the same room as zooming to the
	/// mouse: none at the preset's own view, the whole framed area when zoomed in.
	/// </summary>
	public void Move( float x, float y, float reachX, float reachY )
	{
		PanX = Math.Clamp( PanX + x, -Room( reachX ), Room( reachX ) );
		PanY = Math.Clamp( PanY + y, -Room( reachY ), Room( reachY ) );
	}

	/// <summary>
	/// How hard the mouse pushes against the edges of the screen, -1 to 1 along each axis (right and up positive): 0 away from the
	/// edges, growing over the last <paramref name="margin"/> pixels. Outside the screen it is 0.
	/// </summary>
	public static (float Right, float Up) EdgePush( float x, float y, float width, float height, float margin )
	{
		if ( x < 0f || y < 0f || x > width || y > height || margin <= 0f )
		{
			return (0f, 0f);
		}

		// Full strength a little before the last pixel, which the mouse can't always reach.
		float Near( float gap ) => Math.Clamp( (margin - gap) / (margin * 0.8f), 0f, 1f );
		return (Near( width - x ) - Near( x ), Near( y ) - Near( height - y ));
	}

	private float Room( float reach ) => reach * Math.Clamp( (1f - Zoom) * 1.4f, 0f, 1f );

	// Scaling the view about the target keeps the target in place; the room to pan grows with the zoom
	// and is the whole framed area well before the closest view, so a ship on the border can be reached.
	private float PanTo( float pan, float target, float reach, float ratio )
	{
		target = Math.Clamp( target, -reach, reach );
		var room = Room( reach );
		return Math.Clamp( target + ((pan - target) * ratio), -room, room );
	}

	/// <summary>Back to the preset's view.</summary>
	public void Reset()
	{
		Yaw = 0f;
		Pitch = 0f;
		Zoom = 1f;
		PanX = 0f;
		PanY = 0f;
	}
}

/// <summary>
/// Motion that rides on the camera: the slow orbit drift of the idle view and impact shake. <b>Reduce motion</b> turns
/// both off (GDD §13); the amplitudes here are the only place that rule is applied.
/// </summary>
public sealed class CameraMotion
{
	private const float DriftDegrees = 0.7f;
	private const float DecayPerSecond = 1.8f;
	private const float MaxShakeUnits = 70f;

	private float _trauma;

	/// <summary>True if drift and shake are suppressed.</summary>
	public bool ReduceMotion { get; set; }

	/// <summary>Current shake strength, 0 to 1.</summary>
	public float Trauma => _trauma;

	/// <summary>Slow yaw drift in degrees at <paramref name="time"/> seconds (0 with reduce motion).</summary>
	public float DriftYaw( float time ) => ReduceMotion ? 0f : MathF.Sin( time * 0.21f ) * DriftDegrees;

	/// <summary>Slow pitch drift in degrees (0 with reduce motion).</summary>
	public float DriftPitch( float time ) => ReduceMotion ? 0f : MathF.Sin( (time * 0.17f) + 1.3f ) * (DriftDegrees * 0.5f);

	/// <summary>Adds an impact (0 to 1). Ignored with reduce motion.</summary>
	public void Shake( float amount )
	{
		if ( !ReduceMotion )
		{
			_trauma = Math.Min( 1f, _trauma + Math.Max( 0f, amount ) );
		}
	}

	/// <summary>Lets the shake fade.</summary>
	public void Update( float dt ) => _trauma = Math.Max( 0f, _trauma - (DecayPerSecond * dt) );

	/// <summary>Camera offset in world units for the current shake at <paramref name="time"/> (zero with reduce motion or no trauma).</summary>
	public (float X, float Y, float Z) ShakeOffset( float time )
	{
		if ( ReduceMotion || _trauma <= 0f )
		{
			return (0f, 0f, 0f);
		}

		var k = _trauma * _trauma * MaxShakeUnits;
		return (MathF.Sin( time * 53f ) * k, MathF.Sin( (time * 47f) + 2f ) * k, MathF.Sin( (time * 61f) + 4f ) * k * 0.6f);
	}
}
