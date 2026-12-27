using System;
using System.Globalization;
using System.Linq;
using Schiffe.Core.Progress;
using Schiffe.Game;

namespace Schiffe.UI;

/// <summary>Localized texts for anchors and daily challenges, shared by the menu and the result screen.</summary>
public static class AnchorTexts
{
	/// <summary>The balance, or a dash while the backend has not answered.</summary>
	public static string Balance => AnchorLedger.Balance is { } balance ? Number( balance ) : "–";

	/// <summary>"150 of 2,675 anchors earned", for the achievements screen.</summary>
	public static string Earned => Loc.T( "anchors.earned", ("Earned", AnchorLedger.Confirmed is { } c ? Number( c.AchievementAnchors ) : "–"), ("Total", Number( Achievements.All.Sum( a => a.Anchors ) )) );

	/// <summary>"New in 5 h 12 min".</summary>
	public static string UntilNext
	{
		get
		{
			var left = TimeSpan.FromMinutes( Math.Ceiling( DailyChallenges.UntilNext( DateTime.UtcNow ).TotalMinutes ) );
			return Loc.T( "challenges.new_in", ("Hours", (int)left.TotalHours), ("Minutes", left.Minutes) );
		}
	}

	/// <summary>"1 of 3 done".</summary>
	public static string DoneToday => Loc.T( "challenges.done_count",
		("Count", Enumerable.Range( 0, DailyChallenges.PerDay ).Count( i => AnchorLedger.Count( i ) >= AnchorLedger.Today.Challenges[i].Target )), ("Total", DailyChallenges.PerDay) );

	/// <summary>What a challenge asks for.</summary>
	public static string Challenge( ChallengeDef challenge ) =>
		Loc.T( challenge.TextToken, ("Target", challenge.Target), ("Subject", challenge.SubjectToken is { } token ? Loc.T( token ) : "") );

	/// <summary>"5 of 10", or "Done".</summary>
	public static string Progress( ChallengeDef challenge, int count ) =>
		count >= challenge.Target ? Loc.T( "challenges.done" ) : Loc.T( "challenges.count", ("Count", count), ("Target", challenge.Target) );

	/// <summary>An amount with thousands separators.</summary>
	public static string Number( long value ) => value.ToString( "N0", CultureInfo.InvariantCulture ).Replace( ",", Loc.LanguageCode == "de" ? "." : "," );
}
