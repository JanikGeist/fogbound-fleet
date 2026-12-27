#nullable enable

using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Util;

namespace Schiffe.Core.Rules;

/// <summary>Result of <see cref="Compatibility.Check"/>.</summary>
public enum CompatibilityResult
{
	/// <summary>The pair is playable.</summary>
	Playable,

	/// <summary>The rule set itself is invalid.</summary>
	InvalidRules,

	/// <summary>The map has less water than the fleet needs.</summary>
	NotEnoughWater,

	/// <summary>No fleet could be placed for at least one of the probe seeds.</summary>
	PlacementFailed,
}

/// <summary>
/// Decides whether a map and a rule set can be played together (GDD §4.4), e.g. a land-heavy map with
/// <see cref="AdjacencyRule.NoContact"/> may leave no room. The menu only offers playable pairs.
/// </summary>
public static class Compatibility
{
	/// <summary>Number of fixed probe seeds tried. The check is deterministic.</summary>
	public const int ProbeSeeds = 25;

	/// <summary>Classifies the pair. Playable means <see cref="RandomPlacer"/> succeeded for every probe seed.</summary>
	public static CompatibilityResult Check( GridShape map, RuleSet rules )
	{
		if ( !rules.IsValid )
		{
			return CompatibilityResult.InvalidRules;
		}

		if ( rules.TotalShipCells > map.WaterCount )
		{
			return CompatibilityResult.NotEnoughWater;
		}

		for ( ulong seed = 1; seed <= ProbeSeeds; seed++ )
		{
			if ( !RandomPlacer.TryPlace( map, rules, new DeterministicRng( seed, 0x5EED ), out var fleet )
				|| !PlacementValidator.ValidateFleet( map, rules, fleet ).IsValid )
			{
				return CompatibilityResult.PlacementFailed;
			}
		}

		return CompatibilityResult.Playable;
	}

	/// <summary>True if the pair is playable.</summary>
	public static bool IsPlayable( GridShape map, RuleSet rules ) => Check( map, rules ) == CompatibilityResult.Playable;
}
