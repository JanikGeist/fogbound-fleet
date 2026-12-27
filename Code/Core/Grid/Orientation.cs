#nullable enable

namespace Schiffe.Core.Grid;

/// <summary>Direction a ship extends from its origin cell.</summary>
public enum Orientation
{
	/// <summary>Towards increasing X (to the right).</summary>
	Horizontal = 0,

	/// <summary>Towards increasing Y (down the rows).</summary>
	Vertical = 1,
}
