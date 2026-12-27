#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Ai;

/// <summary>
/// Chooses where to shoot. By design the only inputs are the public <see cref="TargetBoard"/>, the
/// <see cref="RuleSet"/> and a random source; no type reachable from here leads to the hidden fleet (architecture §4.2).
/// Strategies derive everything from the board, so a strategy rebuilt mid-match (e.g. after a reconnect) behaves the same.
/// </summary>
public interface IAiStrategy
{
	/// <summary>Picks one cell to shoot at.</summary>
	/// <exception cref="System.InvalidOperationException">The board has no cell left to target.</exception>
	Coord ChooseTarget( TargetBoard board, RuleSet rules, DeterministicRng rng );

	/// <summary>
	/// Picks <paramref name="count"/> distinct cells for a salvo, fired without feedback in between. Returns fewer cells
	/// if the board has fewer targetable cells left.
	/// </summary>
	IReadOnlyList<Coord> ChooseSalvo( TargetBoard board, RuleSet rules, DeterministicRng rng, int count );

	/// <summary>
	/// Decides whether to give a fleet order this turn, or null for a normal shot. Only asked while orders are available;
	/// <paramref name="available"/> holds the strengths of the AI's own ships.
	/// </summary>
	FleetOrder? ChooseOrder( TargetBoard board, RuleSet rules, IReadOnlyList<AvailableOrder> available, DeterministicRng rng );
}
