#nullable enable

using System;

namespace Schiffe.Core.Ai;

/// <summary>AI skill level (GDD §7).</summary>
public enum AiDifficulty
{
	/// <summary>Random shots, sometimes probes next to a hit.</summary>
	Easy = 0,

	/// <summary>Parity hunting and line follow-up.</summary>
	Normal = 1,

	/// <summary>Probability density over all consistent placements.</summary>
	Hard = 2,
}

/// <summary>Creates strategies and fleets for the AI seat.</summary>
public static class AiFactory
{
	/// <summary>Creates the strategy for a difficulty. Strategies hold no state, so one instance can be shared.</summary>
	public static IAiStrategy Create( AiDifficulty difficulty ) => difficulty switch
	{
		AiDifficulty.Easy => new EasyAi(),
		AiDifficulty.Normal => new NormalAi(),
		AiDifficulty.Hard => new HardAi(),
		_ => throw new ArgumentOutOfRangeException( nameof( difficulty ) ),
	};
}
