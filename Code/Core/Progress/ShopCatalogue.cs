#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Schiffe.Core.Progress;

/// <summary>What a shop item is.</summary>
public enum ShopItemKind
{
	/// <summary>A colour for every ordinary camouflage.</summary>
	Colour,

	/// <summary>A camouflage that comes in every ordinary colour.</summary>
	Camouflage,

	/// <summary>A camouflage with colours of its own.</summary>
	Scheme,

	/// <summary>One more colour of a scheme, sold separately to those who own the scheme.</summary>
	ExtraColour,

	/// <summary>A <see cref="Reward"/>: a title for the lobby.</summary>
	Title,

	/// <summary>A <see cref="Reward"/>: a victory effect.</summary>
	Effect,

	/// <summary>A <see cref="Reward"/>: an emblem for the player's flag.</summary>
	Emblem,
}

/// <summary>Something the shop sells.</summary>
/// <param name="Id">
/// Permanent: the stat behind it is the only proof of a purchase. For a colour or a camouflage it is also the id of that paint.
/// </param>
/// <param name="Kind">What it is.</param>
/// <param name="Price">Today's price in anchors. It can change: a purchase records what was paid.</param>
/// <param name="Ships">Ship classes that can wear it, or null for all.</param>
/// <param name="Parent">For an <see cref="ShopItemKind.ExtraColour"/>: the scheme it belongs to.</param>
/// <param name="Colour">For an <see cref="ShopItemKind.ExtraColour"/>: the id of the colour.</param>
public sealed record ShopItem( string Id, ShopItemKind Kind, int Price, IReadOnlyList<string>? Ships = null, string? Parent = null, string? Colour = null )
{
	/// <summary>True for ship paint, false for a <see cref="Reward"/>.</summary>
	public bool IsPaint => Kind is ShopItemKind.Colour or ShopItemKind.Camouflage or ShopItemKind.Scheme or ShopItemKind.ExtraColour;

	/// <summary>True when a ship class can wear it.</summary>
	public bool Fits( string classId ) => Ships is null || Ships.Contains( classId );
}

/// <summary>
/// What the shop sells, and how a purchase is written to the stats service (ADR-0038): one stat per item whose <b>name</b> carries the
/// price paid, <c>bought.pack_ice.300</c>. Any sum from 1 up means bought, so sending it twice does no harm, and a later price
/// change leaves existing balances alone.
/// </summary>
public static class ShopCatalogue
{
	/// <summary>Prefix of the purchase stats.</summary>
	public const string StatPrefix = "bought.";

	/// <summary>
	/// Every item in shop order. Never rename or reuse an id, never remove an item (its owners keep it), and never start selling a
	/// colour that used to come with its scheme.
	/// </summary>
	public static IReadOnlyList<ShopItem> All { get; } = new ShopItem[]
	{
		new( "fogbank", ShopItemKind.Colour, 60 ),
		new( "deep_water", ShopItemKind.Colour, 100 ),
		new( "verdigris", ShopItemKind.Colour, 100 ),
		new( "heather", ShopItemKind.Colour, 100 ),
		new( "horizon", ShopItemKind.Camouflage, 150 ),
		new( "cliffs", ShopItemKind.Camouflage, 150 ),
		new( "swell", ShopItemKind.Camouflage, 200 ),
		new( "sawtooth", ShopItemKind.Camouflage, 200 ),
		new( "spearhead", ShopItemKind.Camouflage, 250, new[] { "cruiser", "destroyer" } ),
		new( "pack_ice", ShopItemKind.Scheme, 300 ),
		new( "skerries", ShopItemKind.Scheme, 300 ),
		new( "night_convoy", ShopItemKind.Scheme, 300 ),
		new( "regatta", ShopItemKind.Scheme, 250 ),
		new( "fleet_review", ShopItemKind.Scheme, 600 ),
		new( "phantom_deck", ShopItemKind.Scheme, 400, new[] { "carrier" } ),
		new( "barracuda", ShopItemKind.Scheme, 300, new[] { "submarine" } ),
		new( "barracuda_reef", ShopItemKind.ExtraColour, 80, new[] { "submarine" }, "barracuda", "reef" ),
		new( "jubilee", ShopItemKind.Scheme, 600 ),
		new( "kintsugi", ShopItemKind.Scheme, 500 ),
		new( "kintsugi_celadon", ShopItemKind.ExtraColour, 120, null, "kintsugi", "celadon" ),
		new( "woodcut", ShopItemKind.Scheme, 600 ),
		new( "grand_saloon", ShopItemKind.Scheme, 600 ),
		new( "grand_saloon_bottle_green", ShopItemKind.ExtraColour, 120, null, "grand_saloon", "bottle_green" ),
		new( "koi", ShopItemKind.Scheme, 550 ),
		new( "koi_showa", ShopItemKind.ExtraColour, 120, null, "koi", "showa" ),
		new( "lightship", ShopItemKind.Scheme, 450 ),
		new( "compass_rose", ShopItemKind.Scheme, 500, new[] { "carrier" } ),
		new( "orca", ShopItemKind.Scheme, 300, new[] { "submarine" } ),
		new( "manta", ShopItemKind.Scheme, 500, new[] { "carrier" } ),
		new( "tiger", ShopItemKind.Scheme, 450, new[] { "battlecruiser" } ),
		new( "tiger_white", ShopItemKind.ExtraColour, 120, new[] { "battlecruiser" }, "tiger", "white_tiger" ),
		new( "wildfire", ShopItemKind.Scheme, 500, new[] { "battlecruiser" } ),
		new( "echo_sounder", ShopItemKind.Scheme, 450, new[] { "frigate" } ),
		new( "echo_sounder_amber", ShopItemKind.ExtraColour, 120, new[] { "frigate" }, "echo_sounder", "amber_scope" ),
		new( "frigatebird", ShopItemKind.Scheme, 500, new[] { "frigate" } ),
		new( "tartan", ShopItemKind.Scheme, 550, new[] { "battlecruiser", "frigate" } ),
		new( "stained_glass", ShopItemKind.Scheme, 600, new[] { "battlecruiser", "frigate" } ),

		new( "title_landlubber", ShopItemKind.Title, 60 ),
		new( "title_fair_weather_sailor", ShopItemKind.Title, 60 ),
		new( "title_ships_cat", ShopItemKind.Title, 100 ),
		new( "effect_signal_flares", ShopItemKind.Effect, 150 ),
		new( "effect_every_gull_in_harbour", ShopItemKind.Effect, 150 ),
		new( "effect_dressed_overall", ShopItemKind.Effect, 150 ),
		new( "effect_victory_salute", ShopItemKind.Effect, 200 ),
		new( "effect_star_shells", ShopItemKind.Effect, 300 ),
		new( "effect_searchlights", ShopItemKind.Effect, 300 ),
		new( "effect_fireboats", ShopItemKind.Effect, 400 ),
		new( "effect_flyover", ShopItemKind.Effect, 450 ),
		new( "effect_fireworks", ShopItemKind.Effect, 500 ),
		new( "emblem_fish", ShopItemKind.Emblem, 60 ),
		new( "emblem_gull", ShopItemKind.Emblem, 60 ),
		new( "emblem_moon", ShopItemKind.Emblem, 60 ),
		new( "emblem_ships_bell", ShopItemKind.Emblem, 60 ),
		new( "emblem_sun", ShopItemKind.Emblem, 80 ),
		new( "emblem_sailing_boat", ShopItemKind.Emblem, 80 ),
		new( "emblem_ships_wheel", ShopItemKind.Emblem, 100 ),
		new( "emblem_whale", ShopItemKind.Emblem, 120 ),
		new( "emblem_crab", ShopItemKind.Emblem, 120 ),
		new( "emblem_divers_helmet", ShopItemKind.Emblem, 200 ),
	};

	/// <summary>An item by id, or null.</summary>
	public static ShopItem? Find( string? id ) => All.FirstOrDefault( i => i.Id == id );

	/// <summary>The items a paint needs; none for a free one.</summary>
	public static IEnumerable<ShopItem> Needed( string camouflage, string colour ) => All.Where( i => i.Kind switch
	{
		ShopItemKind.Colour => i.Id == colour,
		ShopItemKind.ExtraColour => i.Parent == camouflage && i.Colour == colour,
		_ => i.Id == camouflage,
	} );

	/// <summary>The stat increment that records a purchase at today's price.</summary>
	public static StatIncrement Purchase( ShopItem item )
	{
		ArgumentNullException.ThrowIfNull( item );
		return new StatIncrement( $"{StatPrefix}{item.Id}.{item.Price.ToString( CultureInfo.InvariantCulture )}", 1 );
	}

	/// <summary>Reads item and price from a stat name. False for any other stat.</summary>
	public static bool TryGetPurchase( string statName, out string itemId, out int paid )
	{
		(itemId, paid) = ("", 0);
		if ( !statName.StartsWith( StatPrefix, StringComparison.OrdinalIgnoreCase ) )
		{
			return false;
		}

		var parts = statName.Split( '.' );
		if ( parts.Length != 3 || parts[1].Length == 0 || !int.TryParse( parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out paid ) )
		{
			return false;
		}

		itemId = parts[1].ToLowerInvariant();
		return true;
	}
}
