using System;
using Schiffe.Core.Progress;
using Schiffe.Game;

namespace Schiffe.UI;

/// <summary>
/// Buying one thing with anchors: the question before it, and what stands in the way. Shared by the paint shop (<see cref="ShopState"/>) and
/// the Cabin (<see cref="CabinState"/>); <c>PurchaseDeal</c> and <c>PurchaseAsk</c> draw it. The purchase itself is up to <see cref="AnchorLedger"/>.
/// </summary>
public sealed class PurchaseState
{
	/// <summary>The item the player is asked to confirm, or null.</summary>
	public ShopItem Asked { get; private set; }

	/// <summary>The state of an item the player does not own.</summary>
	public ShopStatus StatusOf( ShopItem item )
	{
		return AnchorLedger.Balance is not { } balance ? ShopStatus.BalanceUnknown
			: balance < item.Price ? ShopStatus.TooExpensive
			: Asked == item ? ShopStatus.Asking
			: ShopStatus.Available;
	}

	/// <summary>Asks for confirmation. False when the item can't be bought now.</summary>
	public bool Ask( ShopItem item )
	{
		Asked = StatusOf( item ) == ShopStatus.Available ? item : null;
		return Asked is not null;
	}

	/// <summary>Takes the question back.</summary>
	public void Cancel() => Asked = null;

	/// <summary>Buys what was asked about. False when it can't be bought any more.</summary>
	public bool Confirm()
	{
		var item = Asked;
		Asked = null;
		return item is not null && AnchorLedger.Buy( item );
	}

	/// <summary>Everything a purchase shows, for UI hashes.</summary>
	public int Hash => HashCode.Combine( Asked, AnchorLedger.Version, AnchorLedger.Balance, Loc.LanguageCode );
}
