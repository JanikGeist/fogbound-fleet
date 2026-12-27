#nullable enable

using Schiffe.Core.Settings;

namespace Schiffe.Presentation;

/// <summary>
/// Where the two zones sit for a battlefield layout (GDD §9). A layout changes <b>only</b> the zone origins (and the
/// camera presets); grids, ships and rules do not know about it. World axes: +X is away from the camera, +Y is to
/// its left, so the own fleet in <see cref="BattlefieldLayout.SideBySide"/> is on the left.
/// </summary>
public static class BattlefieldLayouts
{
	/// <summary>
	/// Zone centres on the water plane for zones of <paramref name="zoneSpan"/> world units (the longer edge) with
	/// <paramref name="gap"/> units of water between them.
	/// </summary>
	public static (float OwnX, float OwnY, float EnemyX, float EnemyY) ZoneCentres( BattlefieldLayout layout, float zoneSpan, float gap )
	{
		var offset = (zoneSpan + gap) * 0.5f;
		return layout == BattlefieldLayout.Stacked
			? (-offset, 0f, offset, 0f)
			: (0f, offset, 0f, -offset);
	}
}
