using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Progress;
using Schiffe.Game;

namespace Schiffe.UI;

/// <summary>What the purchase panel has to say about an item on the ship in view.</summary>
public enum ShopStatus
{
	/// <summary>It can be bought.</summary>
	Available,

	/// <summary>Anchors are missing.</summary>
	TooExpensive,

	/// <summary>The player has to confirm.</summary>
	Asking,

	/// <summary>Bought, but the ship in view doesn't wear it.</summary>
	Owned,

	/// <summary>The ship in view wears it.</summary>
	Worn,

	/// <summary>The balance is unknown, so nothing can be bought.</summary>
	BalanceUnknown,

	/// <summary>The ship in view can't wear it.</summary>
	WrongShip,
}

/// <summary>
/// The Shipyard's shop tab: which item is looked at, on which ship and in which of its colours, and what can be done with it. What was
/// bought is up to <see cref="AnchorLedger"/>, what is worn up to <see cref="Shipyard"/>.
/// </summary>
public sealed class ShopState
{
	private readonly Dictionary<string, string> _colours = new(); // per scheme the colour the player picked

	/// <summary>The ship on show, shared with the Paint tab.</summary>
	public string ShipId { get; private set; } = "battleship";

	/// <summary>The item in the purchase panel (never an extra colour: that is picked within its scheme).</summary>
	public ShopItem Selected { get; private set; } = Items.First();

	/// <summary>The purchase of <see cref="Subject"/>: the question before it and what stands in the way.</summary>
	public PurchaseState Purchase { get; } = new();

	/// <summary>True while the panel asks for confirmation.</summary>
	public bool Asking => Purchase.Asked is not null;

	private static readonly HashSet<ShopItemKind> FoldedKinds = new(); // kept until the game closes, a match in between included

	/// <summary>The paints of the list: by category, the cheapest first.</summary>
	public static IEnumerable<ShopItem> Items => ShopCatalogue.All.Where( i => i.IsPaint && i.Kind != ShopItemKind.ExtraColour ).OrderBy( i => i.Kind ).ThenBy( i => i.Price );

	/// <summary>The items the arrow keys step through: those in open categories, and the selected one.</summary>
	public IEnumerable<ShopItem> Reachable => Items.Where( i => i == Selected || !IsFolded( i.Kind ) );

	/// <summary>True when the player folded a category.</summary>
	public static bool IsFolded( ShopItemKind kind ) => FoldedKinds.Contains( kind );

	/// <summary>Folds or opens a category.</summary>
	public static void ToggleFold( ShopItemKind kind )
	{
		if ( !FoldedKinds.Remove( kind ) )
		{
			FoldedKinds.Add( kind );
		}
	}

	/// <summary>The colours <see cref="Selected"/> brings along; empty for anything but a scheme.</summary>
	public IReadOnlyList<string> Colours => Selected.Kind == ShopItemKind.Scheme ? Camouflages.Find( Selected.Id ).Colours : Array.Empty<string>();

	/// <summary>The colour an item is shown in: the player's pick for a scheme, otherwise null.</summary>
	public string ColourOf( ShopItem item ) => item.Kind != ShopItemKind.Scheme ? null
		: _colours.TryGetValue( item.Id, out var colour ) ? colour : Camouflages.Find( item.Id ).Colours[0];

	/// <summary>The item that sells one of a scheme's colours separately, or null when the colour is included.</summary>
	public static ShopItem ExtraFor( ShopItem scheme, string colour ) =>
		ShopCatalogue.Needed( scheme.Id, colour ).FirstOrDefault( i => i.Kind == ShopItemKind.ExtraColour );

	/// <summary>The separately sold colour in view that the player does not own, or null.</summary>
	public ShopItem MissingExtra => ExtraFor( Selected, ColourOf( Selected ) ) is { } extra && !Shipyard.Owns( extra.Id ) ? extra : null;

	/// <summary>What the panel sells or equips: the selected item, or its extra colour once the item itself is owned.</summary>
	public ShopItem Subject => Shipyard.Owns( Selected.Id ) && MissingExtra is { } extra ? extra : Selected;

	/// <summary>The paint of the ship in view with the selected item put on.</summary>
	public ShipPaint Preview => PreviewOn( ShipId, Selected );

	/// <summary>A class's paint with an item put on.</summary>
	public ShipPaint PreviewOn( string classId, ShopItem item ) => Camouflages.Dress( classId, Camouflages.Of( Shipyard.Paint, classId ), item, ColourOf( item ) );

	/// <summary>The class an item's picture shows: the one in view, or the first that can wear it.</summary>
	public string ModelFor( ShopItem item ) => item.Fits( ShipId ) ? ShipId : item.Ships[0];

	/// <summary>True when a class wears an item (in the colour in view).</summary>
	public bool Wears( string classId, ShopItem item ) => item.Fits( classId ) && Shipyard.Owns( item.Id ) && Camouflages.Of( Shipyard.Paint, classId ) == PreviewOn( classId, item );

	/// <summary>The classes that can wear an item.</summary>
	public static IReadOnlyList<string> ShipsFor( ShopItem item ) => Camouflages.ShipClasses.Where( item.Fits ).ToList();

	/// <summary>The state of an item for the ship in view.</summary>
	public ShopStatus StatusOf( ShopItem item )
	{
		if ( !item.Fits( ShipId ) && (item == Selected || item.Parent == Selected.Id) )
		{
			return ShopStatus.WrongShip;
		}

		if ( Shipyard.Owns( item.Id ) )
		{
			return Wears( ShipId, item ) ? ShopStatus.Worn : ShopStatus.Owned;
		}

		return Purchase.StatusOf( item );
	}

	/// <summary>Everything the shop's panels show, for UI hashes.</summary>
	public int Hash => HashCode.Combine( ShipId, Selected, ColourOf( Selected ), Shipyard.Paint, Purchase.Hash,
		HashCode.Combine( IsFolded( ShopItemKind.Colour ), IsFolded( ShopItemKind.Camouflage ), IsFolded( ShopItemKind.Scheme ) ) );

	/// <summary>Shows another ship.</summary>
	public void SelectShip( string classId )
	{
		ShipId = classId;
		Purchase.Cancel();
	}

	/// <summary>Looks at an item, on the first ship that can wear it if the one in view can't.</summary>
	public void Select( ShopItem item )
	{
		Selected = item;
		Purchase.Cancel();
		ShipId = ModelFor( item );
	}

	/// <summary>Picks one of the selected scheme's colours.</summary>
	public void SelectColour( string colour )
	{
		_colours[Selected.Id] = colour;
		Purchase.Cancel();
	}

	/// <summary>Takes the question back.</summary>
	public void Cancel() => Purchase.Cancel();

	/// <summary>Puts the selected item on the ship in view, or on every ship that can wear it.</summary>
	public void Equip( bool all )
	{
		foreach ( var classId in ShipsFor( Selected ).Where( c => all || c == ShipId ) )
		{
			Shipyard.Paint = Camouflages.With( Shipyard.Paint, classId, PreviewOn( classId, Selected ) );
		}
	}
}
