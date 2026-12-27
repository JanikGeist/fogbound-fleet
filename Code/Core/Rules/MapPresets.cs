#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Grid;

namespace Schiffe.Core.Rules;

/// <summary>
/// The shipped map layouts as plain grids (GDD §5). The same masks are stored in the `.smap` data assets;
/// a test keeps both in sync. Plain-.NET tests and simulations use these presets, the game loads the assets.
/// </summary>
public static class MapPresets
{
	/// <summary>Ids of all presets, in menu order.</summary>
	public static IReadOnlyList<string> AllIds { get; } = new[] { "open_sea", "archipelago", "atoll", "strait", "drift_ice", "three_brothers" };

	/// <summary>All presets.</summary>
	public static IReadOnlyList<GridShape> All() => new[] { OpenSea, Archipelago, Atoll, Strait, DriftIce, ThreeBrothers };

	/// <summary>10×10, open water.</summary>
	public static GridShape OpenSea => new( 10, 10 );

	/// <summary>Land mask of the Archipelago map (11×11): six small islands of 1 to 3 cells with open lanes between them.</summary>
	public const string ArchipelagoMask =
		"...........\n" +
		".##.....#..\n" +
		".#......##.\n" +
		"...........\n" +
		".....#.....\n" +
		".....##..#.\n" +
		"...........\n" +
		"...........\n" +
		"..##....#..\n" +
		"..#.....#..\n" +
		"...........";

	/// <summary>Land mask of the Atoll map (12×12): a round ring reef with three gaps around a lagoon.</summary>
	public const string AtollMask =
		"............\n" +
		"............\n" +
		"....###.....\n" +
		"...#....#...\n" +
		"..#......#..\n" +
		".........#..\n" +
		"..#......#..\n" +
		"..#......#..\n" +
		"...#....#...\n" +
		".....###....\n" +
		"............\n" +
		"............";

	/// <summary>Land mask of The Strait (12×12): four long islands in two chains with a channel four cells wide between them.</summary>
	public const string StraitMask =
		"............\n" +
		"............\n" +
		".####..##...\n" +
		"....#...##..\n" +
		"............\n" +
		"............\n" +
		"............\n" +
		"............\n" +
		"..##...#....\n" +
		"...##..####.\n" +
		"............\n" +
		"............";

	/// <summary>Land mask of Drift Ice (11×11): twelve single cells of ice. Rows 1, 6 and 11 and columns A, F and K stay open.</summary>
	public const string DriftIceMask =
		"...........\n" +
		"..#....#...\n" +
		".........#.\n" +
		"....#......\n" +
		".#.....#...\n" +
		"...........\n" +
		"...#.....#.\n" +
		"......#....\n" +
		".#.........\n" +
		"....#...#..\n" +
		"...........";

	/// <summary>Land mask of the Three Brothers (11×11): three islands of 3 to 4 cells, as few as emplacements need.</summary>
	public const string ThreeBrothersMask =
		"...........\n" +
		"...........\n" +
		"..##.......\n" +
		"..#........\n" +
		".......##..\n" +
		"........#..\n" +
		"........#..\n" +
		"...........\n" +
		"...##......\n" +
		"....##.....\n" +
		"...........";

	/// <summary>11×11 with six small islands (1 to 3 cells each).</summary>
	public static GridShape Archipelago => new( 11, 11, LandMask.Parse( 11, 11, ArchipelagoMask ) );

	/// <summary>12×12 with a ring reef around a lagoon in the middle, open at three gaps.</summary>
	public static GridShape Atoll => new( 12, 12, LandMask.Parse( 12, 12, AtollMask ) );

	/// <summary>12×12: two chains of long islands along an open channel. Long islands carry wide torpedo nets, but no net closes the whole channel.</summary>
	public static GridShape Strait => new( 12, 12, LandMask.Parse( 12, 12, StraitMask ) );

	/// <summary>11×11 with twelve one-cell icebergs and floes: short torpedo runs, small nets, and many places an emplacement can hide.</summary>
	public static GridShape DriftIce => new( 11, 11, LandMask.Parse( 11, 11, DriftIceMask ) );

	/// <summary>11×11 with exactly three islands: everyone knows where the emplacements are, the question is which is which.</summary>
	public static GridShape ThreeBrothers => new( 11, 11, LandMask.Parse( 11, 11, ThreeBrothersMask ) );

	/// <summary>Looks a preset up by id, or returns null.</summary>
	public static GridShape? ById( string id )
	{
		return id switch
		{
			"open_sea" => OpenSea,
			"archipelago" => Archipelago,
			"atoll" => Atoll,
			"strait" => Strait,
			"drift_ice" => DriftIce,
			"three_brothers" => ThreeBrothers,
			_ => null,
		};
	}
}
