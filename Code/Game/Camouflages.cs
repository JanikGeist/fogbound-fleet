#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Progress;

namespace Schiffe.Game;

/// <summary>A camouflage and the colours it comes in (<see cref="Camouflages.OrdinaryColours"/>, or colours of its own).</summary>
public sealed record Camouflage( string Id, IReadOnlyList<string> Colours )
{
	/// <summary>True when it brings its own colours instead of the ordinary ones.</summary>
	public bool HasOwnColours => !Colours.Contains( Camouflages.StandardColours[0] );

	/// <summary>True when a ship class can wear it.</summary>
	public bool Fits( string classId ) => ShopCatalogue.Find( Id )?.Fits( classId ) ?? true;
}

/// <summary>What one ship class wears: a camouflage in one of its colours.</summary>
public readonly record struct ShipPaint( string Camo, string Colour );

/// <summary>
/// The paint a player gives each ship class (cosmetic data only: Core never reads it, and it is the only thing about a fleet that is
/// shared before the match; whether a peer has bought what it wears can't be checked). A fleet's choices are one compact text (<c>carrier:dazzle:rust,cruiser:patches:steel</c>) that is saved and
/// sent as it is; a class that isn't in it wears <see cref="Default"/>. The paints are <c>Schiffe.Presentation.ShipLivery.ForColour</c>, the
/// patterns <c>Schiffe.Presentation.CamoPattern</c>.
/// </summary>
public static class Camouflages
{
	/// <summary>The free colours, in menu order.</summary>
	public static IReadOnlyList<string> StandardColours { get; } = new[] { "steel", "rust", "forest", "sand" };

	/// <summary>The colours every ordinary camouflage comes in, in menu order: the free ones, then the shop's.</summary>
	public static IReadOnlyList<string> OrdinaryColours { get; } =
		StandardColours.Concat( ShopCatalogue.All.Where( i => i.Kind == ShopItemKind.Colour ).Select( i => i.Id ) ).ToArray();

	/// <summary>All camouflages in menu order: the free ones, then the shop's. One with special colours lists its own here.</summary>
	public static IReadOnlyList<Camouflage> All { get; } = new Camouflage[]
	{
		new( "none", OrdinaryColours ),
		new( "splinter", OrdinaryColours ),
		new( "dazzle", OrdinaryColours ),
		new( "patches", OrdinaryColours ),
		new( "horizon", OrdinaryColours ),
		new( "cliffs", OrdinaryColours ),
		new( "swell", OrdinaryColours ),
		new( "sawtooth", OrdinaryColours ),
		new( "spearhead", OrdinaryColours ),
		new( "pack_ice", new[] { "arctic", "polar_night" } ),
		new( "skerries", new[] { "moss", "autumn" } ),
		new( "night_convoy", new[] { "moonlight" } ),
		new( "regatta", new[] { "harbour_blue" } ),
		new( "fleet_review", new[] { "parade_white" } ),
		new( "phantom_deck", new[] { "sea_green" } ),
		new( "barracuda", new[] { "open_water", "reef" } ),
		new( "jubilee", new[] { "black_and_buff" } ),
		new( "kintsugi", new[] { "indigo_glaze", "celadon" } ),
		new( "woodcut", new[] { "prussian_blue" } ),
		new( "grand_saloon", new[] { "burgundy", "bottle_green" } ),
		new( "koi", new[] { "kohaku", "showa" } ),
		new( "lightship", new[] { "signal_red" } ),
		new( "compass_rose", new[] { "chart_room" } ),
		new( "orca", new[] { "black_and_white" } ),
		new( "manta", new[] { "reef_night" } ),
		new( "tiger", new[] { "bengal", "white_tiger" } ),
		new( "wildfire", new[] { "ember" } ),
		new( "echo_sounder", new[] { "phosphor", "amber_scope" } ),
		new( "frigatebird", new[] { "courtship" } ),
		new( "tartan", new[] { "highland" } ),
		new( "stained_glass", new[] { "rose_window" } ),
	};

	/// <summary>Ship classes in menu order. The place also picks a class's row in the pattern tables (CamoMath, ship_paint.shader), so new ones go to the end.</summary>
	public static IReadOnlyList<string> ShipClasses { get; } = new[] { "carrier", "battleship", "cruiser", "submarine", "destroyer", "battlecruiser", "frigate" };

	/// <summary>Plain steel, what a new fleet wears.</summary>
	public static ShipPaint Default => new( All[0].Id, All[0].Colours[0] );

	/// <summary>Localization token of a camouflage's name.</summary>
	public static string NameToken( string camo ) => $"camo.{camo}";

	/// <summary>Localization token of a colour's name.</summary>
	public static string ColourToken( string colour ) => $"colour.{colour}";

	/// <summary>A camouflage by id, or null.</summary>
	public static Camouflage? Find( string camo ) => All.FirstOrDefault( c => c.Id == camo );

	/// <summary>
	/// A paint that exists and that the class can wear: another camouflage becomes <see cref="Default"/>, a colour it doesn't come in its
	/// first one.
	/// </summary>
	public static ShipPaint Fit( string classId, ShipPaint paint ) => Find( paint.Camo ) is not { } camo || !camo.Fits( classId ) ? Default
		: camo.Colours.Contains( paint.Colour ) ? paint : new ShipPaint( camo.Id, camo.Colours[0] );

	/// <summary><paramref name="worn"/> with a shop item put on. <paramref name="colour"/> picks one of a scheme's own colours (null: the first).</summary>
	public static ShipPaint Dress( string classId, ShipPaint worn, ShopItem item, string? colour = null )
	{
		if ( !item.Fits( classId ) )
		{
			return worn;
		}

		return item.Kind switch
		{
			// A scheme has no room for another colour, so the colour is shown on a plain ship then.
			ShopItemKind.Colour => new ShipPaint( Find( worn.Camo )?.HasOwnColours == false ? worn.Camo : All[0].Id, item.Id ),
			ShopItemKind.ExtraColour => new ShipPaint( item.Parent!, item.Colour! ),
			_ => Fit( classId, new ShipPaint( item.Id, colour ?? worn.Colour ) ),
		};
	}

	/// <summary><paramref name="fleet"/> with everything taken off that the player has not bought: the colour first, then the camouflage.</summary>
	public static string OnlyOwned( string? fleet, Func<string, bool> owns )
	{
		bool Free( ShipPaint p ) => ShopCatalogue.Needed( p.Camo, p.Colour ).All( i => owns( i.Id ) );
		var result = fleet;
		foreach ( var classId in ShipClasses )
		{
			var paint = Of( fleet, classId );
			if ( Free( paint ) )
			{
				continue;
			}

			var otherColour = paint with { Colour = Find( paint.Camo )!.Colours[0] };
			var otherCamo = Fit( classId, paint with { Camo = All[0].Id } );
			result = With( result, classId, Free( otherColour ) ? otherColour : Free( otherCamo ) ? otherCamo : Default );
		}

		return Sanitize( result );
	}

	/// <summary>What <paramref name="fleet"/> gives a class.</summary>
	public static ShipPaint Of( string? fleet, string classId )
	{
		foreach ( var entry in (fleet ?? "").Split( ',' ) )
		{
			var f = entry.Split( ':' );
			if ( f.Length == 3 && f[0].Trim() == classId )
			{
				return Fit( classId, new ShipPaint( f[1].Trim(), f[2].Trim() ) );
			}
		}

		return Default;
	}

	/// <summary><paramref name="fleet"/> with another paint for one class, in canonical form.</summary>
	public static string With( string? fleet, string classId, ShipPaint paint ) =>
		string.Join( ",", ShipClasses.Select( c => (Class: c, Paint: c == classId ? Fit( c, paint ) : Of( fleet, c )) )
			.Where( e => e.Paint != Default ).Select( e => $"{e.Class}:{e.Paint.Camo}:{e.Paint.Colour}" ) );

	/// <summary>Reduces any text (a file, a peer's message) to known classes and paints, in canonical form.</summary>
	public static string Sanitize( string? fleet ) => With( fleet, "", Default );

	/// <summary>The AI fleet's colour: Sand, or if the player has a ship in it the first colour none of the player's ships wears.</summary>
	public static string AiColour( string? playerFleet )
	{
		var worn = ShipClasses.Select( c => Of( playerFleet, c ).Colour ).ToHashSet();
		return StandardColours.Reverse().FirstOrDefault( c => !worn.Contains( c ) ) ?? "sand";
	}
}
