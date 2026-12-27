using Schiffe.Core.Flags;
using Schiffe.Core.Progress;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

/// <summary>Titles, victory effects, emblems and the players' own flags.</summary>
[TestClass]
public class RewardsTests
{
	[TestMethod]
	public void EveryRewardIsFreeSoldOrEarnedAndNamed()
	{
		Assert.AreEqual( Rewards.All.Count, Rewards.All.Select( r => r.Id ).Distinct().Count() );
		var root = LocalizationParityTests.LocalizationRoot();
		var names = File.ReadAllText( Path.Combine( root, "en", "rewards.json" ) );
		void Named( string token ) => StringAssert.Contains( names, $"\"{token}\"" );
		foreach ( var r in Rewards.All )
		{
			Named( r.NameToken );
			StringAssert.StartsWith( r.Id, r.Kind.ToString().ToLowerInvariant() + "_" );
			Assert.IsTrue( r.Achievement is null || r.Item is null, $"{r.Id} is earned and sold" );
			Assert.IsTrue( r.Achievement is null || Achievements.All.Any( a => a.Id == r.Achievement ), r.Id );
			Assert.IsTrue( r.Item is null || r.Item.Kind.ToString() == r.Kind.ToString(), r.Id );
		}

		Assert.IsTrue( ShopCatalogue.All.Where( i => !i.IsPaint ).All( i => Rewards.Find( i.Id ) is not null && i.Price > 0 ) );
		CollectionAssert.AreEqual( new[] { "emblem_anchor", "emblem_lighthouse", "emblem_waves", "emblem_star" }, Rewards.All.Where( r => r.IsFree ).Select( r => r.Id ).ToList() );
		FlagDesign.Patterns.ToList().ForEach( p => Named( $"flag.pattern.{p.Id}" ) );
		FlagDesign.Colours.ToList().ForEach( c => Named( $"flag.colour.{c.Id}" ) );
	}

	[TestMethod]
	public void ABoughtRewardIsOwnedAndPaid()
	{
		var stat = ShopCatalogue.Purchase( ShopCatalogue.Find( "emblem_whale" )! );
		Assert.AreEqual( "bought.emblem_whale.120", stat.Key );
		Assert.IsTrue( new ServiceRecord( Array.Empty<string>(), new[] { new KeyValuePair<string, double>( stat.Key, 1 ) } ).Owns( "emblem_whale" ) );
	}

	[TestMethod]
	public void AFlagSurvivesTheTripAsText()
	{
		var flag = new FlagDesign { Pattern = "hoist", First = "dusk", Second = "slate", Third = "brass", Emblem = "kraken", EmblemColour = "black", AtHoist = true, Size = 40, Shape = FlagShape.Swallowtail };
		Assert.IsTrue( FlagDesign.TryParse( flag.Encode(), out var read ) );
		Assert.AreEqual( flag, read );
		Assert.IsTrue( FlagDesign.TryParse( FlagDesign.Default.Encode(), out _ ) );
		Assert.IsTrue( FlagDesign.TryParse( FlagDesign.Ai.Encode(), out _ ) );
	}

	[TestMethod]
	public void NoFlagIsAChoiceToo()
	{
		var none = FlagDesign.Default with { Pattern = FlagDesign.NoFlag, Emblem = "kraken" };
		Assert.IsTrue( FlagDesign.TryParse( none.Encode(), out var read ) );
		Assert.IsTrue( read.IsNone );
		Assert.IsFalse( FlagDesign.Default.IsNone );
		Assert.IsNull( none.EmblemReward ); // an emblem that doesn't show needs no unlocking
		Assert.AreEqual( 0, none.ShownColours.Count() );
	}

	[TestMethod]
	public void BadFlagsBecomeTheDefault()
	{
		foreach ( var text in new[] { null, "", "waves", "plaid:navy:mist:red:none:cream:centre:60:rectangle", "waves:mauve:mist:red:none:cream:centre:60:rectangle",
			"waves:navy:mist:red:skull:cream:centre:60:rectangle", "waves:navy:mist:red:none:cream:left:60:rectangle", "waves:navy:mist:red:none:cream:centre:big:rectangle",
			"waves:navy:mist:red:none:cream:centre:60:0", "three_bands:black:white:red:none:cream:centre:60:rectangle" } )
		{
			Assert.IsFalse( FlagDesign.TryParse( text, out var flag ), text );
			Assert.AreEqual( FlagDesign.Default, flag );
		}

		Assert.IsTrue( FlagDesign.TryParse( "waves:navy:mist:red:none:cream:centre:900:rectangle", out var big ) );
		Assert.AreEqual( FlagDesign.MaxSize, big.Size );
	}

	[TestMethod]
	public void RealFlagsAreRefusedWhateverTheEmblem()
	{
		var empire = new FlagDesign { Pattern = "three_bands", First = "black", Second = "cream", Third = "crimson", Emblem = "whale" };
		Assert.IsTrue( RealFlags.IsTooClose( empire ) );
		Assert.IsTrue( RealFlags.IsTooClose( new FlagDesign { Pattern = "disc", First = "red", Second = "white" } ) );
		Assert.IsFalse( RealFlags.IsTooClose( empire with { First = "plum" } ) );
		Assert.IsFalse( RealFlags.IsTooClose( new FlagDesign { Pattern = "two_bands", First = "pine", Second = "coral", Third = "red" } ) );
	}

	[TestMethod]
	public void SomeFlagsAreRealOnlyWithTheirEmblem()
	{
		var starOnRed = new FlagDesign { Pattern = "plain", First = "red", Emblem = "star", EmblemColour = "ochre" };
		Assert.IsTrue( RealFlags.IsTooClose( starOnRed ) );
		Assert.IsFalse( RealFlags.IsTooClose( starOnRed with { Emblem = "whale" } ) );
		Assert.IsFalse( RealFlags.IsTooClose( starOnRed with { First = "plum" } ) );
	}

	[TestMethod]
	public void ASurpriseUsesOwnedEmblemsAndNeverARefusedFlag()
	{
		var rng = new Schiffe.Core.Util.DeterministicRng( 7 );
		var owned = new[] { "anchor", FlagDesign.NoEmblem };
		for ( var i = 0; i < 2000; i++ )
		{
			var flag = FlagDesign.Surprise( rng, owned );
			CollectionAssert.Contains( owned, flag.Emblem );
			Assert.IsTrue( FlagDesign.TryParse( flag.Encode(), out var read ), flag.Encode() );
			Assert.AreEqual( flag, read );
		}

		Assert.AreEqual( FlagDesign.NoEmblem, FlagDesign.Surprise( rng, Array.Empty<string>() ).Emblem );
	}

	[TestMethod]
	public void WhatAPeerWearsIsReducedToKnownValues()
	{
		var sent = new PlayerInfo( "n", "", "title_old_salt", "effect_fireworks", FlagDesign.Ai.Encode() );
		Assert.AreEqual( sent, PlayerInfo.FromJson( sent.ToJson() ) );
		Assert.AreEqual( new PlayerInfo( "n" ), PlayerInfo.FromJson( new PlayerInfo( "n", "", "effect_fireworks", "title_old_salt", "x" ).ToJson() ) );
		Assert.AreEqual( new PlayerInfo( "n" ), PlayerInfo.FromJson( System.Text.Json.Nodes.JsonNode.Parse( "{\"name\":\"n\",\"title\":7}" ) ) );
	}
}
