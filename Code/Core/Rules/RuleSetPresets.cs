#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Fleets;

namespace Schiffe.Core.Rules;

/// <summary>The rule sets shipped at release (GDD §4.3). Each call returns a fresh, independent instance.</summary>
public static class RuleSetPresets
{
	/// <summary>Carrier, length 5.</summary>
	public static ShipClassDef Carrier => new( "carrier", 5 );

	/// <summary>Battleship, length 4.</summary>
	public static ShipClassDef Battleship => new( "battleship", 4 );

	/// <summary>Cruiser, length 3.</summary>
	public static ShipClassDef Cruiser => new( "cruiser", 3 );

	/// <summary>Submarine, length 3.</summary>
	public static ShipClassDef Submarine => new( "submarine", 3 );

	/// <summary>Destroyer, length 2.</summary>
	public static ShipClassDef Destroyer => new( "destroyer", 2 );

	/// <summary>Battlecruiser, length 4. Only in a chosen fleet (<see cref="RuleSet.ChooseShips"/>).</summary>
	public static ShipClassDef Battlecruiser => new( "battlecruiser", 4 );

	/// <summary>Frigate, length 3. Only in a chosen fleet (<see cref="RuleSet.ChooseShips"/>).</summary>
	public static ShipClassDef Frigate => new( "frigate", 3 );

	/// <summary>Every ship class there is, the longest first.</summary>
	public static IReadOnlyList<ShipClassDef> Classes => new[] { Carrier, Battleship, Battlecruiser, Cruiser, Submarine, Frigate, Destroyer };

	/// <summary>Ids of all shipped presets.</summary>
	public static IReadOnlyList<string> AllIds { get; } = new[] { "classic", "full_fleet", "salvo", "fleet_orders" };

	/// <summary>
	/// The same ids in the order the match setup lists them. Apart from <see cref="AllIds"/>, whose order also picks the daily
	/// challenges and sets the columns of the records.
	/// </summary>
	public static IReadOnlyList<string> MenuOrder { get; } = new[] { "classic", "fleet_orders", "salvo", "full_fleet" };

	/// <summary>All shipped presets.</summary>
	public static IReadOnlyList<RuleSet> All() => new[] { Classic(), FullFleet(), Salvo(), FleetOrders() };

	/// <summary>Classic: 5,4,3,3,2 (17 cells), ships may touch, one shot per turn, class and position revealed.</summary>
	public static RuleSet Classic()
	{
		return new RuleSet
		{
			Id = "classic",
			Fleet = ClassicFleet(),
			Adjacency = AdjacencyRule.Allowed,
			ShotPolicy = ShotPolicy.One,
			ExtraShotOnHit = false,
			RevealOnSunk = RevealOnSunk.ClassAndPosition,
		};
	}

	/// <summary>Full Fleet (the German school rules): 1×5, 2×4, 3×3, 4×2, no contact at all, an extra shot after a hit.</summary>
	public static RuleSet FullFleet()
	{
		return new RuleSet
		{
			Id = "full_fleet",
			Fleet = new List<FleetEntry>
			{
				new( Carrier, 1 ),
				new( Battleship, 2 ),
				new( Cruiser, 3 ),
				new( Destroyer, 4 ),
			},
			Adjacency = AdjacencyRule.NoContact,
			ShotPolicy = ShotPolicy.One,
			ExtraShotOnHit = true,
			RevealOnSunk = RevealOnSunk.ClassAndPosition,
		};
	}

	/// <summary>Salvo: Classic fleet, one shot per surviving ship each turn.</summary>
	public static RuleSet Salvo()
	{
		var rules = Classic();
		rules.Id = "salvo";
		rules.ShotPolicy = ShotPolicy.Salvo;
		return rules;
	}

	/// <summary>Fleet Orders: Classic, and every ship can give one special order per match (GDD §4.4).</summary>
	public static RuleSet FleetOrders()
	{
		var rules = Classic();
		rules.Id = "fleet_orders";
		rules.FleetOrders = true;
		rules.Emplacements = true;
		return rules;
	}

	private static List<FleetEntry> ClassicFleet()
	{
		return new List<FleetEntry>
		{
			new( Carrier, 1 ),
			new( Battleship, 1 ),
			new( Cruiser, 1 ),
			new( Submarine, 1 ),
			new( Destroyer, 1 ),
		};
	}
}
