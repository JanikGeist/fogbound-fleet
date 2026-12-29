using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Schiffe.Core.Progress;

namespace Schiffe.Core.Tests;

[TestClass]
public class AccountChangesTests
{
	private static readonly DateTime Now = new( 2026, 12, 28, 12, 0, 0, DateTimeKind.Utc );
	private static readonly ShopItem Item = ShopCatalogue.Find( "pack_ice" )!;
	private static readonly ShopItem Extra = ShopCatalogue.Find( "koi_showa" )!;

	private static ServiceRecord Backend( params (string Key, double Sum)[] stats ) =>
		new( Array.Empty<string>(), stats.ToDictionary( s => s.Key, s => s.Sum ) );

	[TestMethod]
	public void Anchors_CanBeSpentAndTakenBack()
	{
		var rich = AccountChanges.None.AddAnchors( 1000 ).ApplyTo( Backend() );
		Assert.AreEqual( 1000, rich.Balance( Now ) );
		var bought = rich.With( new[] { Item } );
		Assert.AreEqual( 1000 - Item.Price, bought.Balance( Now ) );

		var broke = AccountChanges.None.AddAnchors( -5000 ).ApplyTo( bought );
		Assert.AreEqual( 0, broke.Balance( Now ), "never below zero" );
		Assert.IsTrue( broke.Owns( Item.Id ) );
		Assert.AreEqual( AccountChanges.MaxAnchors, AccountChanges.None.AddAnchors( AccountChanges.MaxAnchors ).AddAnchors( 1000 ).Anchors );
	}

	[TestMethod]
	public void GivenItem_IsOwnedForNothing_AndSurvivesAPurchase()
	{
		var changes = AccountChanges.None.AddAnchors( 500 ).Give( Item );
		var record = changes.ApplyTo( Backend() );
		Assert.IsTrue( record.Owns( Item.Id ) );
		Assert.AreEqual( 500, record.Balance( Now ) );
		Assert.IsFalse( record.CanBuy( Item, Now ) );

		var other = ShopCatalogue.Find( "fogbank" )!;
		var after = record.With( new[] { other } );
		Assert.IsTrue( after.Owns( Item.Id ) && after.Owns( other.Id ) );
		Assert.AreEqual( 500 - other.Price, after.Balance( Now ) );
		Assert.IsTrue( record.WithExtra( 1 ).Owns( Item.Id ) );
	}

	[TestMethod]
	public void GivingWhatWasBought_KeepsThePricePaid()
	{
		var backend = AccountChanges.None.AddAnchors( 1000 ).ApplyTo( Backend( (ShopCatalogue.Purchase( Item ).Key, 1) ) );
		Assert.AreEqual( backend.Balance( Now ), AccountChanges.None.Give( Item ).ApplyTo( backend ).Balance( Now ) );
	}

	[TestMethod]
	public void WithheldItem_IsPaidBack_AndCantBeBoughtAgain()
	{
		var backend = Backend( (ShopCatalogue.Purchase( Item ).Key, 1) );
		var changes = AccountChanges.None.AddAnchors( 1000 ).Withhold( Item );
		var record = changes.ApplyTo( backend );
		Assert.IsFalse( record.Owns( Item.Id ) );
		Assert.AreEqual( 1000, record.Balance( Now ) );
		Assert.IsFalse( record.CanBuy( Item, Now ) );
		Assert.AreEqual( 0, record.StillOpen( new[] { Item.Id }, Now ).Count );
		Assert.IsFalse( record.With( new[] { ShopCatalogue.Find( "fogbank" )! } ).Owns( Item.Id ), "also after another purchase" );
		Assert.IsTrue( changes.Leave( Item ).ApplyTo( backend ).Owns( Item.Id ), "and it comes back" );
	}

	[TestMethod]
	public void ExtraColour_BringsItsScheme()
	{
		var changes = AccountChanges.None.Withhold( ShopCatalogue.Find( Extra.Parent )! ).Give( Extra );
		CollectionAssert.AreEquivalent( new[] { Extra.Parent, Extra.Id }, changes.Given.ToArray() );
		Assert.AreEqual( 0, changes.Withheld.Count );
	}

	[TestMethod]
	public void Achievement_IsUnlockedAndPays()
	{
		var a = Achievements.All[0];
		var changes = AccountChanges.None.Unlock( a.Id, true );
		var record = changes.ApplyTo( Backend() );
		Assert.IsTrue( record.IsUnlocked( a.Id ) );
		Assert.AreEqual( a.Anchors, record.Balance( Now ) );
		Assert.AreEqual( 0, changes.Unlock( a.Id, false ).Achievements.Count );
	}

	[TestMethod]
	public void StatCorrection_IsSentOnce()
	{
		var changes = AccountChanges.None.Correct( MatchMode.Online, "classic", StatKeys.GamesWon, -3, 77 );
		CollectionAssert.AreEqual( new[] { "online.games_won", "online.classic.games_won" }, changes.Stats.Select( s => s.Key ).ToArray() );
		Assert.IsTrue( changes.Stats.All( s => s.Amount == -3 ) );
		Assert.AreEqual( 2, changes.Unsent( Backend() ).Count );
		Assert.AreEqual( 1, changes.Unsent( Backend( (AccountChanges.SentPrefix + changes.Stats[0].Id, 1) ) ).Count );

		Assert.AreEqual( 0, AccountChanges.None.Correct( MatchMode.Online, null, StatKeys.HitStreak, 5, 1 ).Stats.Count, "a best value can't be added to" );
		Assert.AreEqual( 0, AccountChanges.None.Correct( MatchMode.Online, null, StatKeys.Hits, 0, 1 ).Stats.Count );
		Assert.IsFalse( AccountChanges.IsStat( ShopCatalogue.Purchase( Item ).Key ) );
		Assert.IsFalse( AccountChanges.IsStat( DailyChallenges.StatPrefix + "20261228" ) );
	}

	[TestMethod]
	public void Json_RoundTrips_AndDropsWhatIsUnknown()
	{
		var changes = AccountChanges.None.AddAnchors( -40 ).Give( Item ).Withhold( Extra ).Unlock( Achievements.All[1].Id, true )
			.Correct( MatchMode.VsAiHard, null, StatKeys.Hits, 12, 5 );
		var back = AccountChanges.Deserialize( changes.Serialize() )!;
		Assert.AreEqual( changes.Serialize(), back.Serialize() );
		Assert.AreEqual( 12, back.Stats.Single().Amount );

		Assert.IsNull( AccountChanges.Deserialize( "nonsense" ) );
		Assert.IsNull( AccountChanges.Deserialize( null ) );
		Assert.IsNull( AccountChanges.Deserialize( "[]" ) );
		var odd = AccountChanges.Deserialize( """
			{"anchors":99999999999,"given":["no_such_item",3,"koi"],"withheld":["koi"],"achievements":["nope"],
			"stats":[{"id":"1","key":"bought.koi.1","amount":1},{"id":"2","key":"online.hits","amount":0},{"id":"3","key":"online.hits","amount":4},{"id":"3","key":"online.hits","amount":4},5]}
			""" )!;
		Assert.AreEqual( AccountChanges.MaxAnchors, odd.Anchors );
		Assert.AreEqual( 0, odd.Given.Count, "withheld wins" );
		Assert.AreEqual( 0, odd.Achievements.Count );
		Assert.AreEqual( "3", odd.Stats.Single().Id );
	}
}
