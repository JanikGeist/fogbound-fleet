#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Ai;

/// <summary>Fleet placement for the AI seat: the shared weighted random placer (no edge-only or one-direction fleets).</summary>
public static class AiPlacement
{
	/// <summary>Places a fleet. False if the rules don't fit the map (see <see cref="RandomPlacer.TryPlace"/>).</summary>
	public static bool TryPlace( GridShape grid, RuleSet rules, DeterministicRng rng, [NotNullWhen( true )] out Fleet? fleet )
		=> RandomPlacer.TryPlace( grid, rules, rng, out fleet );

	/// <summary>Places a fleet of chosen ships.</summary>
	public static bool TryPlace( GridShape grid, RuleSet rules, List<ShipClassDef> ships, DeterministicRng rng, [NotNullWhen( true )] out Fleet? fleet )
		=> RandomPlacer.TryPlace( grid, rules, rng, out fleet, ships: ships );

	/// <summary>The ships an AI takes: Easy keeps the standard fleet, so beginners meet the known ships first; the others take any legal fleet.</summary>
	public static List<ShipClassDef> ChooseShips( RuleSet rules, AiDifficulty difficulty, DeterministicRng rng )
	{
		var fleets = rules.LegalFleets();
		return difficulty == AiDifficulty.Easy || fleets.Count == 1 ? fleets[0] : fleets[rng.NextInt( fleets.Count )];
	}
}
