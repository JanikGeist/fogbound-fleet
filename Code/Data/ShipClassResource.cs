using Schiffe.Core.Fleets;

namespace Schiffe.Data;

/// <summary>A ship class as a data asset (<c>.ship</c>): id, length, localized name and the optional ship prefab.</summary>
[AssetType( Name = "Ship Class", Extension = "ship", Category = "Schiffe", Flags = AssetTypeFlags.NoEmbedding )]
public sealed class ShipClassResource : GameResource
{
	/// <summary>Stable id, e.g. "carrier". Must match the id used in Core.</summary>
	[Property]
	public string Id { get; set; } = "";

	/// <summary>Number of grid cells the ship covers.</summary>
	[Property, Range( 1, 8, false )]
	public int Length { get; set; } = 2;

	/// <summary>Localization token of the display name, e.g. <c>ship.carrier.name</c>.</summary>
	[Property]
	public string NameToken { get; set; } = "";

	/// <summary>Ship prefab. Optional until the ship art exists (M6).</summary>
	[Property]
	public PrefabFile Prefab { get; set; }

	/// <summary>Converts to the engine-free definition used by Core.</summary>
	public ShipClassDef ToCore() => new( Id, Length );
}
