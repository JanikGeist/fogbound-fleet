using System.Linq;
using Schiffe.Core.Progress;

namespace Schiffe.UI;

/// <summary>Localized texts about rewards.</summary>
public static class RewardTexts
{
	/// <summary>"title Old Salt, emblem Kraken": what an achievement brings, or null for nothing.</summary>
	public static string From( string achievement )
	{
		var names = Rewards.From( achievement ).Select( Named ).ToList();
		return names.Count == 0 ? null : string.Join( ", ", names );
	}

	/// <summary>The same for one line: with two rewards only their names, "Stormproof, Kraken".</summary>
	public static string Short( string achievement ) =>
		Rewards.From( achievement ).Count() > 1 ? string.Join( ", ", Rewards.From( achievement ).Select( r => Loc.T( r.NameToken ) ) ) : From( achievement );

	/// <summary>"title Old Salt".</summary>
	public static string Named( Reward reward ) => Loc.T( $"cabin.named.{reward.Kind.ToString().ToLowerInvariant()}", "Name", Loc.T( reward.NameToken ) );

	/// <summary>Name of the achievement a reward comes with.</summary>
	public static string Achievement( Reward reward ) => Loc.T( Of( reward ).NameToken );

	/// <summary>What the player has to do for a reward.</summary>
	public static string HowTo( Reward reward ) => Loc.T( Of( reward ).DescriptionToken );

	private static AchievementDef Of( Reward reward ) => Achievements.All.First( a => a.Id == reward.Achievement );
}
