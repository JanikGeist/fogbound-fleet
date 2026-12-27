namespace Schiffe.Game;

/// <summary>Keyboard reading shared by the placement and battle input.</summary>
public static class KeyboardNav
{
	/// <summary>Key held for the battle overview (<c>Tab</c>; in placement Tab cycles the ships instead).</summary>
	public const string OverviewKey = "tab";

	/// <summary>Key that locks and unlocks the battle camera.</summary>
	public const string CameraLockKey = "l";

	/// <summary>Automation (the editor's <c>run_csharp</c>): holds the overview key while set, like <see cref="PointerInput"/>'s overrides.</summary>
	public static bool SimulateOverviewHeld { get; set; }

	/// <summary>True while the overview key is held down.</summary>
	public static bool OverviewHeld() => SimulateOverviewHeld || Input.Keyboard.Down( OverviewKey );

	/// <summary>Automation (the editor's <c>run_csharp</c>): the next <see cref="ArrowStep"/> returns this step once, like a key press.</summary>
	public static (int Dx, int Dy) SimulateArrow { get; set; }

	private static readonly string[][] ArrowNames =
	{
		new[] { "left", "leftarrow" }, new[] { "right", "rightarrow" }, new[] { "up", "uparrow" }, new[] { "down", "downarrow" },
	};

	private static readonly (int Dx, int Dy)[] ArrowSteps = { (-1, 0), (1, 0), (0, -1), (0, 1) };
	private static readonly bool[] ArrowWasDown = new bool[4];
	private static float _arrowStamp = -1f;
	private static (int Dx, int Dy) _arrowStep;

	/// <summary>
	/// The arrow key pressed this frame as a cell step. Column A is on the camera's left and row 1 is the far row, so
	/// "up" is towards row 1 (−Y) and "right" towards the next letter (+X). The press is detected from the held state
	/// (not <c>Pressed</c>, which the UI can swallow) under both the short and the <c>*arrow</c> key names, once per frame
	/// so every caller sees the same step.
	/// </summary>
	public static (int Dx, int Dy) ArrowStep()
	{
		if ( _arrowStamp == Time.Now )
		{
			return _arrowStep;
		}

		_arrowStamp = Time.Now;
		_arrowStep = SimulateArrow;
		SimulateArrow = (0, 0);
		for ( var i = 0; i < ArrowNames.Length; i++ )
		{
			var down = Input.Keyboard.Down( ArrowNames[i][0] ) || Input.Keyboard.Down( ArrowNames[i][1] );
			if ( down && !ArrowWasDown[i] && _arrowStep == (0, 0) )
			{
				_arrowStep = ArrowSteps[i];
			}

			ArrowWasDown[i] = down;
		}

		return _arrowStep;
	}
}
