using System.Linq;
using Schiffe.Core.Progress;
using Schiffe.Game;

namespace Schiffe.UI;

/// <summary>Localized texts of the shop.</summary>
public static class ShopTexts
{
	/// <summary>An item's name; an extra colour is called after its scheme too.</summary>
	public static string Name( ShopItem item ) => item.Kind switch
	{
		ShopItemKind.Colour => Loc.T( Camouflages.ColourToken( item.Id ) ),
		ShopItemKind.ExtraColour => $"{Loc.T( Camouflages.NameToken( item.Parent ) )}: {Loc.T( Camouflages.ColourToken( item.Colour ) )}",
		_ when !item.IsPaint => Loc.T( Rewards.Find( item.Id ).NameToken ),
		_ => Loc.T( Camouflages.NameToken( item.Id ) ),
	};

	/// <summary>"All five ships", or "Only for Cruiser and Destroyer".</summary>
	public static string Ships( ShopItem item ) => item.Ships is null
		? Loc.T( "shop.ships.all" )
		: Loc.T( "shop.ships.only", "Ships", string.Join( $" {Loc.T( "shop.and" )} ", item.Ships.Select( Ship ) ) );

	/// <summary>A ship class's name.</summary>
	public static string Ship( string classId ) => Loc.T( $"ship.{classId}.name" );
}
