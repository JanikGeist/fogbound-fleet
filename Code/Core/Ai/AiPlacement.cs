#nullable enable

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
}
