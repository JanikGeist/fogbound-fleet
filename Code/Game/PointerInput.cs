namespace Schiffe.Game;

/// <summary>
/// The pointer the scene's mouse handling reads: position and the primary / secondary button edges. It is the real
/// mouse, unless automation (a test, or the editor's <c>run_csharp</c>) drives it with <see cref="Override"/> and the
/// <c>Simulate…</c> calls, which makes one button edge visible to the next reader, so the real input path can be
/// exercised without a physical mouse.
/// </summary>
public static class PointerInput
{
	private static bool _simPrimaryPressed;
	private static bool _simPrimaryReleased;
	private static bool _simSecondaryPressed;
	private static bool _simSecondaryReleased;
	private static bool _simSecondaryDown;

	/// <summary>Screen position that replaces the mouse while set (null = use the mouse).</summary>
	public static Vector2? Override { get; set; }

	/// <summary>The pointer position in screen pixels.</summary>
	public static Vector2 Position => Override ?? Mouse.Position;

	/// <summary>True on the frame the primary (left) button went down.</summary>
	public static bool PrimaryPressed => Input.Pressed( "Attack1" ) | Take( ref _simPrimaryPressed );

	/// <summary>True on the frame the primary (left) button was released.</summary>
	public static bool PrimaryReleased => Input.Released( "Attack1" ) | Take( ref _simPrimaryReleased );

	/// <summary>True on the frame the secondary (right) button went down.</summary>
	public static bool SecondaryPressed => Input.Pressed( "Attack2" ) | Take( ref _simSecondaryPressed );

	/// <summary>True while the secondary (right) button is held.</summary>
	public static bool SecondaryDown => Input.Down( "Attack2" ) || _simSecondaryDown;

	/// <summary>True on the frame the secondary (right) button was released.</summary>
	public static bool SecondaryReleased => Input.Released( "Attack2" ) | Take( ref _simSecondaryReleased );

	/// <summary>Automation: the primary button goes down (seen by the next reader).</summary>
	public static void SimulatePrimaryPress() => _simPrimaryPressed = true;

	/// <summary>Automation: the primary button is released (seen by the next reader).</summary>
	public static void SimulatePrimaryRelease() => _simPrimaryReleased = true;

	/// <summary>Automation: the secondary button goes down (seen by the next reader) and is held until <see cref="SimulateSecondaryRelease"/>.</summary>
	public static void SimulateSecondaryPress() => _simSecondaryPressed = _simSecondaryDown = true;

	/// <summary>Automation: the secondary button is released (seen by the next reader).</summary>
	public static void SimulateSecondaryRelease()
	{
		_simSecondaryDown = false;
		_simSecondaryReleased = true;
	}

	private static bool Take( ref bool flag )
	{
		var v = flag;
		flag = false;
		return v;
	}
}
