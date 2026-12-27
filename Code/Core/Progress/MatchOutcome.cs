#nullable enable

using System;
using Schiffe.Core.Ai;
using Schiffe.Core.Match;

namespace Schiffe.Core.Progress;

/// <summary>The kind of match a result belongs to. Offline AI results and online results never share stat names.</summary>
public enum MatchMode
{
	/// <summary>Offline match against the Easy AI.</summary>
	VsAiEasy = 0,

	/// <summary>Offline match against the Normal AI.</summary>
	VsAiNormal = 1,

	/// <summary>Offline match against the Hard AI.</summary>
	VsAiHard = 2,

	/// <summary>Online 1v1 match.</summary>
	Online = 3,
}

/// <summary>Helpers that turn game settings into a <see cref="MatchMode"/>.</summary>
public static class MatchModes
{
	/// <summary>The offline mode for an AI difficulty.</summary>
	public static MatchMode VsAi( AiDifficulty difficulty ) => difficulty switch
	{
		AiDifficulty.Easy => MatchMode.VsAiEasy,
		AiDifficulty.Normal => MatchMode.VsAiNormal,
		AiDifficulty.Hard => MatchMode.VsAiHard,
		_ => throw new ArgumentOutOfRangeException( nameof( difficulty ) ),
	};
}

/// <summary>
/// One finished match as the progress layer sees it: the record, the mode, the map, which seat the local player had and
/// whether an online result was verified. Progress only counts a match when <see cref="Counts"/> is true.
/// </summary>
public sealed class MatchOutcome
{
	/// <summary>Creates an outcome. The record must be finished; that is checked when the stats are computed.</summary>
	/// <param name="record">The finished match.</param>
	/// <param name="mode">Offline AI difficulty or online.</param>
	/// <param name="mapId">Stable map id (for example <c>open_sea</c>, from <see cref="Schiffe.Core.Rules.MapPresets.AllIds"/>).</param>
	/// <param name="localSeat">The seat of the local player, 0 or 1.</param>
	/// <param name="verified">Whether the online result was verified by the fairness layer. Ignored for offline matches.</param>
	public MatchOutcome( MatchRecord record, MatchMode mode, string mapId, int localSeat, bool verified, double seconds = 0 )
	{
		Record = record ?? throw new ArgumentNullException( nameof( record ) );
		if ( !Enum.IsDefined( mode ) )
		{
			throw new ArgumentOutOfRangeException( nameof( mode ) );
		}

		if ( string.IsNullOrWhiteSpace( mapId ) )
		{
			throw new ArgumentException( "a map id is required", nameof( mapId ) );
		}

		if ( localSeat is not (0 or 1) )
		{
			throw new ArgumentOutOfRangeException( nameof( localSeat ) );
		}

		Mode = mode;
		MapId = mapId;
		LocalSeat = localSeat;
		Verified = verified;
		Seconds = seconds > 0 ? (int)Math.Min( seconds, MaxSeconds ) : 0;
	}

	/// <summary>The finished match.</summary>
	public MatchRecord Record { get; }

	/// <summary>Offline AI difficulty or online.</summary>
	public MatchMode Mode { get; }

	/// <summary>Stable id of the map played.</summary>
	public string MapId { get; }

	/// <summary>The local player's seat, 0 or 1.</summary>
	public int LocalSeat { get; }

	/// <summary>Whether the online result was verified. Offline results are always verified; this flag is not read for them.</summary>
	public bool Verified { get; }

	/// <summary>True for an online match.</summary>
	public bool IsOnline => Mode == MatchMode.Online;

	/// <summary>
	/// True when the result counts for stats and achievements: every offline result, and an online result only when it was
	/// verified. An unverified online result is recorded by nobody.
	/// </summary>
	public bool Counts => !IsOnline || Verified;

	/// <summary>True when the local player won.</summary>
	public bool LocalWon => Record.Winner == LocalSeat;

	/// <summary>Longest play time that counts, so a match left open overnight does not.</summary>
	public const int MaxSeconds = 3 * 60 * 60;

	/// <summary>How long the match took, from 0 to <see cref="MaxSeconds"/>. 0 when unknown.</summary>
	public int Seconds { get; }
}
