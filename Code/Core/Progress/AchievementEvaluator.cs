#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Progress;

/// <summary>The result of evaluating one match: the updated progress and the achievements this match unlocked.</summary>
/// <param name="Progress">The new progress state. A separate instance: the input is never changed.</param>
/// <param name="Unlocked">Ids of the achievements unlocked by this match, in catalogue order. Empty when none.</param>
public sealed record AchievementResult( ProgressState Progress, IReadOnlyList<string> Unlocked );

/// <summary>
/// Applies a finished match to the persistent progress and reports the achievements it unlocked. An unverified online
/// result changes nothing (the result is returned as a copy with nothing unlocked). An offline or verified match adds the
/// wins (total, per map, per rule set) and the ships sunk, then checks every achievement that is not unlocked yet. Throws the errors of
/// <see cref="MatchStats.From"/> for an unfinished or tampered record.
/// </summary>
public static class AchievementEvaluator
{
	/// <summary>Evaluates one match against the progress. The <paramref name="state"/> instance is not changed.</summary>
	public static AchievementResult Evaluate( MatchOutcome outcome, ProgressState state )
	{
		ArgumentNullException.ThrowIfNull( outcome );
		ArgumentNullException.ThrowIfNull( state );

		var next = state.Copy();
		if ( !outcome.Counts )
		{
			return new AchievementResult( next, Array.Empty<string>() );
		}

		var stats = MatchStats.From( outcome.Record );
		next.MatchesPlayed++;
		if ( outcome.LocalWon )
		{
			next.WonMaps.Add( outcome.MapId );
			next.Wins[StatKeys.ModeToken( outcome.Mode )] = next.WinsIn( outcome.Mode ) + 1;
			var rules = outcome.Record.Settings.Rules.Id;
			if ( RuleSetPresets.AllIds.Contains( rules ) )
			{
				next.WonRules.Add( rules );
			}
		}

		next.TotalShipsSunk += stats.Seat( outcome.LocalSeat ).ShipsSunk;

		var context = new AchievementContext( outcome, stats, next );
		var unlocked = new List<string>();
		foreach ( var def in Achievements.All )
		{
			if ( next.UnlockedAchievements.Contains( def.Id ) || !def.Unlocks( context ) )
			{
				continue;
			}

			next.UnlockedAchievements.Add( def.Id );
			unlocked.Add( def.Id );
		}

		return new AchievementResult( next, unlocked );
	}
}
