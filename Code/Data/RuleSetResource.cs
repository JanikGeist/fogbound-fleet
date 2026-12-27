using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Rules;

namespace Schiffe.Data;

/// <summary>One line of a fleet composition: a ship class and how many of it each side has.</summary>
public sealed class FleetEntryData
{
	/// <summary>The ship class asset.</summary>
	[Property]
	public ShipClassResource Ship { get; set; }

	/// <summary>Number of ships of this class per side.</summary>
	[Property, Range( 1, 10, false )]
	public int Count { get; set; } = 1;
}

/// <summary>A rule set as a data asset (<c>.rules</c>). Holds every field of the Core <see cref="RuleSet"/> plus a name token.</summary>
[AssetType( Name = "Rule Set", Extension = "rules", Category = "Schiffe", Flags = AssetTypeFlags.NoEmbedding )]
public sealed class RuleSetResource : GameResource
{
	/// <summary>Stable id, e.g. "classic".</summary>
	[Property]
	public string Id { get; set; } = "";

	/// <summary>Localization token of the display name, e.g. <c>rules.classic.name</c>.</summary>
	[Property]
	public string NameToken { get; set; } = "";

	/// <summary>Fleet composition. The order defines the ship numbers.</summary>
	[Property]
	public List<FleetEntryData> Fleet { get; set; } = new();

	/// <summary>Contact rule between ships.</summary>
	[Property]
	public AdjacencyRule Adjacency { get; set; } = AdjacencyRule.Allowed;

	/// <summary>Shots per turn: one, one per surviving ship, or a fixed number.</summary>
	[Property]
	public ShotPolicyKind Shots { get; set; } = ShotPolicyKind.One;

	/// <summary>Number of shots when <see cref="Shots"/> is <c>Fixed</c>.</summary>
	[Property, Range( 1, 10, false )]
	public int FixedShots { get; set; } = 1;

	/// <summary>A hit grants another shot (only with one shot per turn).</summary>
	[Property]
	public bool ExtraShotOnHit { get; set; }

	/// <summary>What a sunk ship reveals to the opponent.</summary>
	[Property]
	public RevealOnSunk RevealOnSunk { get; set; } = RevealOnSunk.ClassAndPosition;

	/// <summary>Every ship can give one special order per match (Fleet Orders; needs the classic fleet, one shot and class and position revealed).</summary>
	[Property]
	public bool FleetOrders { get; set; }

	/// <summary>Both players build emplacements against orders on their islands (needs Fleet Orders; no effect on a map with too few islands).</summary>
	[Property]
	public bool Emplacements { get; set; }

	/// <summary>Seconds per turn, 0 for no limit.</summary>
	[Property, Range( 0, 300, false )]
	public int TurnTimerSeconds { get; set; }

	/// <summary>Seconds for the placement phase, 0 for no limit.</summary>
	[Property, Range( 0, 600, false )]
	public int PlacementTimerSeconds { get; set; }

	/// <summary>Converts to the engine-free rule set used by Core. Entries without a ship asset are skipped (they fail validation if nothing is left).</summary>
	public RuleSet ToCore()
	{
		var rules = new RuleSet
		{
			Id = Id,
			Adjacency = Adjacency,
			ShotPolicy = Shots == ShotPolicyKind.Fixed ? ShotPolicy.Fixed( FixedShots ) : new ShotPolicy( Shots, Shots == ShotPolicyKind.One ? 1 : 0 ),
			ExtraShotOnHit = ExtraShotOnHit,
			RevealOnSunk = RevealOnSunk,
			FleetOrders = FleetOrders,
			Emplacements = Emplacements,
			TurnTimerSeconds = TurnTimerSeconds > 0 ? TurnTimerSeconds : null,
			PlacementTimerSeconds = PlacementTimerSeconds > 0 ? PlacementTimerSeconds : null,
		};

		foreach ( var entry in Fleet )
		{
			if ( entry?.Ship is not null )
			{
				rules.Fleet.Add( new FleetEntry( entry.Ship.ToCore(), entry.Count ) );
			}
		}

		return rules;
	}
}
