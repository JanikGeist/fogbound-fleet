#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Match;

namespace Schiffe.Core.Progress;

/// <summary>
/// What one finished match does to the local player's progress and what the game has to send to the s&amp;box services. The game
/// layer only executes it: save <see cref="Progress"/> when <see cref="Persist"/> is true, increment every stat in
/// <see cref="StatsToSubmit"/>, unlock every id in <see cref="AchievementsToUnlock"/>, and show the rest.
/// </summary>
/// <param name="Progress">The progress after this match (a new instance; the input state is never changed).</param>
/// <param name="NewlyUnlocked">Achievements this match unlocked, in catalogue order, for the result screen.</param>
/// <param name="Challenges">What the match did to each of today's challenges. Empty when they are unknown or the match does not count.</param>
/// <param name="Payout">The anchors this match pays once the backend confirms them.</param>
/// <param name="StatsToSubmit">Stat increments for the stats service, finished challenges included. Empty when the match does not count or was automated.</param>
/// <param name="AchievementsToUnlock">
/// Achievements to unlock on the service, in catalogue order. Never taken from the save file: a player could write any id into it.
/// </param>
/// <param name="Persist">True when <see cref="Progress"/> must be saved: a counted match played by the local human.</param>
/// <param name="Counted">True when the result counts (<see cref="MatchOutcome.Counts"/>).</param>
/// <param name="Automated">True when no human played the local seat (smoke runs, network tests): evaluated, never saved or sent.</param>
public sealed record ProgressReport(
	ProgressState Progress,
	IReadOnlyList<string> NewlyUnlocked,
	IReadOnlyList<ChallengeUpdate> Challenges,
	Payout Payout,
	IReadOnlyList<StatIncrement> StatsToSubmit,
	IReadOnlyList<string> AchievementsToUnlock,
	bool Persist,
	bool Counted,
	bool Automated )
{
	/// <summary>
	/// Plans the effects of one finished match on <paramref name="state"/>. An unverified online result changes nothing. An
	/// automated match (no human on the local seat) is evaluated against a copy, so the result screen can show what it would
	/// unlock, but it is neither saved nor sent: test runs must not earn the developer real achievements or skew the stats.
	/// <para>
	/// With <paramref name="confirmed"/>, achievements are judged on what the backend knows, so one whose unlock got lost is earned
	/// and sent again. Without it (no answer from the backend) the file decides what is shown, but only achievements this match
	/// proves on its own are sent.
	/// </para>
	/// Throws the errors of <see cref="StatDelta.From"/> for an unfinished or tampered record.
	/// </summary>
	public static ProgressReport Build( MatchOutcome outcome, ProgressState state, bool automated, ServiceRecord? confirmed = null, DailySet? daily = null )
	{
		ArgumentNullException.ThrowIfNull( outcome );
		ArgumentNullException.ThrowIfNull( state );

		var evaluated = AchievementEvaluator.Evaluate( outcome, confirmed?.ApplyTo( state ) ?? state );
		var delta = StatDelta.From( outcome );
		var submit = outcome.Counts && !automated;
		var challenges = outcome.Counts && daily is not null
			? AdvanceChallenges( outcome, evaluated.Progress, daily, confirmed )
			: Array.Empty<ChallengeUpdate>();
		var payout = new Payout( evaluated.Unlocked, daily?.Day ?? "", challenges.Where( c => c.NewlyDone ).Select( c => c.Slot ).ToArray() );

		var stats = delta.Increments.Concat( payout.Slots.Select( s => DailyChallenges.Completion( payout.Day, s ) ) ).ToArray();
		var unlocks = confirmed is not null ? evaluated.Unlocked : AchievementEvaluator.Evaluate( outcome, new ProgressState() ).Unlocked;

		return new ProgressReport(
			evaluated.Progress,
			evaluated.Unlocked,
			challenges,
			payout,
			submit ? stats : Array.Empty<StatIncrement>(),
			submit ? unlocks : Array.Empty<string>(),
			submit,
			outcome.Counts,
			automated );
	}

	/// <summary>
	/// Plans the effects of finishing the lessons of the tutorial: its achievement and nothing else, because the match itself does not count.
	/// Empty when the player has it already.
	/// </summary>
	public static ProgressReport ForTutorial( ProgressState state, ServiceRecord? confirmed = null )
	{
		ArgumentNullException.ThrowIfNull( state );

		var id = new[] { Achievements.TutorialId };
		var none = Array.Empty<string>();
		var isNew = !(confirmed?.IsUnlocked( Achievements.TutorialId ) ?? state.UnlockedAchievements.Contains( Achievements.TutorialId ));
		var progress = state.Copy();
		progress.UnlockedAchievements.Add( Achievements.TutorialId );
		return new ProgressReport(
			progress,
			isNew ? id : none,
			Array.Empty<ChallengeUpdate>(),
			new Payout( isNew ? id : none, "", Array.Empty<int>() ),
			Array.Empty<StatIncrement>(),
			isNew || confirmed is null ? id : none, // the file alone never holds an unlock back
			Persist: true,
			Counted: false,
			Automated: false );
	}

	private static ChallengeUpdate[] AdvanceChallenges( MatchOutcome outcome, ProgressState progress, DailySet daily, ServiceRecord? confirmed )
	{
		var stats = MatchStats.From( outcome.Record );
		var updates = new ChallengeUpdate[daily.Challenges.Count];
		for ( var slot = 0; slot < updates.Length; slot++ )
		{
			var challenge = daily.Challenges[slot];
			var before = progress.ChallengeCount( daily, slot, confirmed );
			var after = challenge.Advance( before, outcome, stats );
			progress.SetChallengeCount( daily, slot, after );
			updates[slot] = new ChallengeUpdate( slot, challenge, before, after );
		}

		return updates;
	}
}
