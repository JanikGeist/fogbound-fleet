#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace Schiffe.Core.Progress;

/// <summary>What a reward is.</summary>
public enum RewardKind
{
	/// <summary>A line under the player's name in the lobby and on the result screen.</summary>
	Title,

	/// <summary>What happens at sea after a win.</summary>
	Effect,

	/// <summary>A drawing for the player's own flag (<see cref="Flags.FlagDesign"/>).</summary>
	Emblem,
}

/// <summary>Something cosmetic a player can wear besides ship paint. It is bought, comes with an achievement, or is free.</summary>
/// <param name="Id">Permanent, like every shop id: <c>title_old_salt</c>, <c>effect_fireworks</c>, <c>emblem_kraken</c>.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Achievement">Id of the achievement it comes with, or null.</param>
/// <param name="Tone">Title only: the colour of its text, <c>plain</c>, <c>cyan</c>, <c>brass</c> or <c>red</c>.</param>
/// <param name="Ornament">Title only: what stands on both sides of it, <c>none</c>, <c>stars</c> or <c>anchors</c>.</param>
public sealed record Reward( string Id, RewardKind Kind, string? Achievement = null, string Tone = "plain", string Ornament = "none" )
{
	/// <summary>Its entry in the shop, or null when it isn't sold.</summary>
	public ShopItem? Item => ShopCatalogue.Find( Id );

	/// <summary>True when every player has it.</summary>
	public bool IsFree => Achievement is null && Item is null;

	/// <summary>The id without its kind: <c>kraken</c> for <c>emblem_kraken</c>.</summary>
	public string ShortId => Id.Substring( Id.IndexOf( '_' ) + 1 );

	/// <summary>Localization token of the name.</summary>
	public string NameToken => $"reward.{Id}";
}

/// <summary>Every title, victory effect and emblem, in the order they are shown. Prices are in <see cref="ShopCatalogue"/>.</summary>
public static class Rewards
{
	/// <summary>The catalogue. Never rename, reuse or remove an id: players own them.</summary>
	public static IReadOnlyList<Reward> All { get; } = new Reward[]
	{
		new( "title_landlubber", RewardKind.Title ),
		new( "title_fair_weather_sailor", RewardKind.Title ),
		new( "title_ships_cat", RewardKind.Title ),
		new( "title_old_salt", RewardKind.Title, "ten_wins" ),
		new( "title_still_afloat", RewardKind.Title, "close_call" ),
		new( "title_ghost_of_the_fog", RewardKind.Title, "untouched", "cyan" ),
		new( "title_stormproof", RewardKind.Title, "hard_ten", "cyan" ),
		new( "title_lighthouse_keeper", RewardKind.Title, "lighthouse_keeper", "brass" ),
		new( "title_dead_eye", RewardKind.Title, "perfect_admiral", "brass" ),
		new( "title_known_in_every_port", RewardKind.Title, "online_ten", "brass" ),
		new( "title_terror_of_the_deep", RewardKind.Title, "five_hundred_hulls", "red", "anchors" ),
		new( "title_fleet_admiral", RewardKind.Title, "fifty_wins", "brass", "stars" ),

		new( "effect_signal_flares", RewardKind.Effect ),
		new( "effect_every_gull_in_harbour", RewardKind.Effect ),
		new( "effect_dressed_overall", RewardKind.Effect ),
		new( "effect_victory_salute", RewardKind.Effect ),
		new( "effect_star_shells", RewardKind.Effect ),
		new( "effect_searchlights", RewardKind.Effect ),
		new( "effect_fireboats", RewardKind.Effect ),
		new( "effect_flyover", RewardKind.Effect ),
		new( "effect_fireworks", RewardKind.Effect ),

		new( "emblem_anchor", RewardKind.Emblem ),
		new( "emblem_lighthouse", RewardKind.Emblem ),
		new( "emblem_waves", RewardKind.Emblem ),
		new( "emblem_star", RewardKind.Emblem ),
		new( "emblem_fish", RewardKind.Emblem ),
		new( "emblem_gull", RewardKind.Emblem ),
		new( "emblem_moon", RewardKind.Emblem ),
		new( "emblem_ships_bell", RewardKind.Emblem ),
		new( "emblem_sun", RewardKind.Emblem ),
		new( "emblem_sailing_boat", RewardKind.Emblem ),
		new( "emblem_ships_wheel", RewardKind.Emblem ),
		new( "emblem_whale", RewardKind.Emblem ),
		new( "emblem_crab", RewardKind.Emblem ),
		new( "emblem_divers_helmet", RewardKind.Emblem ),
		new( "emblem_torpedo", RewardKind.Emblem, "fleet_orders_win" ),
		new( "emblem_crossed_shells", RewardKind.Emblem, "salvo_win" ),
		new( "emblem_compass_rose", RewardKind.Emblem, "lighthouse_keeper" ),
		new( "emblem_crossed_sabres", RewardKind.Emblem, "online_ten" ),
		new( "emblem_kraken", RewardKind.Emblem, "hard_ten" ),
		new( "emblem_trident", RewardKind.Emblem, "five_hundred_hulls" ),
		new( "emblem_admirals_crown", RewardKind.Emblem, "fifty_wins" ),
	};

	/// <summary>The rewards of one kind.</summary>
	public static IEnumerable<Reward> Of( RewardKind kind ) => All.Where( r => r.Kind == kind );

	/// <summary>The rewards that come with an achievement.</summary>
	public static IEnumerable<Reward> From( string achievement ) => All.Where( r => r.Achievement == achievement );

	/// <summary>A reward by id, or null.</summary>
	public static Reward? Find( string? id ) => All.FirstOrDefault( r => r.Id == id );

	/// <summary>The id if it is a reward of this kind, otherwise the empty string (nothing worn).</summary>
	public static string Sanitize( string? id, RewardKind kind ) => Find( id ) is { } r && r.Kind == kind ? r.Id : "";
}
