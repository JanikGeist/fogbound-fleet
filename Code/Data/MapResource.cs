using Schiffe.Core.Grid;

namespace Schiffe.Data;

/// <summary>How a map's land cells look (greybox islands, M3).</summary>
public enum IslandStyle
{
	/// <summary>Rocky mounds.</summary>
	Rocks = 0,

	/// <summary>A low sandy reef ring with shallows (Atoll).</summary>
	Reef = 1,

	/// <summary>Icebergs: steep blue walls under snow (Drift Ice). Rain falls as snow there.</summary>
	Ice = 2,
}

/// <summary>A landmark standing on an island (greybox placeholder).</summary>
public enum IslandLandmark
{
	/// <summary>None.</summary>
	None = 0,

	/// <summary>A lighthouse on the largest island.</summary>
	Lighthouse = 1,
}

/// <summary>
/// A map as a data asset (<c>.smap</c>): grid size, land cells, the island prefab and default conditions.
/// Land cells are stored as a text mask (see <see cref="Schiffe.Core.Grid.LandMask"/>) and painted with the grid painter in the editor.
/// </summary>
[AssetType( Name = "Map", Extension = "smap", Category = "Schiffe", Flags = AssetTypeFlags.NoEmbedding )]
public sealed class MapResource : GameResource
{
	/// <summary>Stable id, e.g. "archipelago".</summary>
	[Property]
	public string Id { get; set; } = "";

	/// <summary>Localization token of the display name, e.g. <c>map.archipelago.name</c>.</summary>
	[Property]
	public string NameToken { get; set; } = "";

	/// <summary>Number of columns.</summary>
	[Property, Range( 4, 26, false )]
	public int Width { get; set; } = 10;

	/// <summary>Number of rows.</summary>
	[Property, Range( 4, 26, false )]
	public int Height { get; set; } = 10;

	/// <summary>Land cells, one line per row, <c>#</c> = land, <c>.</c> = water. Edited with the grid painter.</summary>
	[Property, Editor( "schiffe.landgrid" )]
	public string Land { get; set; } = "";

	/// <summary>Prefab with the islands, reefs, shallows and landmarks. Optional: without it the greybox islands are generated from the land mask (M3); real island art replaces them in M6.</summary>
	[Property]
	public PrefabFile IslandPrefab { get; set; }

	/// <summary>Look of the land cells. The greybox islands are generated from the land mask; no prefab needed.</summary>
	[Property]
	public IslandStyle IslandStyle { get; set; } = IslandStyle.Rocks;

	/// <summary>Landmark standing on the largest island.</summary>
	[Property]
	public IslandLandmark Landmark { get; set; } = IslandLandmark.None;

	/// <summary>Default time of day as a preset id (<c>midday</c>, <c>golden_hour</c>, ...), resolved through the catalog.</summary>
	[Property]
	public string DefaultTimeOfDay { get; set; } = "midday";

	/// <summary>Default weather as a preset id (<c>clear</c>, <c>storm</c>, ...), resolved through the catalog.</summary>
	[Property]
	public string DefaultWeather { get; set; } = "clear";

	/// <summary>Converts to the engine-free grid used by Core.</summary>
	public GridShape ToCore() => new( Width, Height, LandMask.Parse( Width, Height, Land ) );
}
