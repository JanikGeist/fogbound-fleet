using System.Globalization;
using Schiffe.Core.Progress;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

/// <summary>The skin shop: what a purchase does to the balance, and who can wear what.</summary>
[TestClass]
public class ShopTests
{
	private static readonly DateTime Now = DateTime.ParseExact( DailyChallenges.FirstDay, "yyyyMMdd", CultureInfo.InvariantCulture ).AddDays( 3 );
	private static readonly string[] Everything = Achievements.All.Select( a => a.Id ).ToArray();
	private static readonly int Earned = Achievements.All.Sum( a => a.Anchors );

	private static ServiceRecord Record( params (string Name, double Sum)[] stats ) =>
		new( Everything, stats.Select( s => new KeyValuePair<string, double>( s.Name, s.Sum ) ) );

	private static Func<string, bool> Owning( params string[] ids ) => ids.Contains;

	[TestMethod]
	public void PurchaseCostsWhatWasPaidNotTodaysPrice()
	{
		var item = ShopCatalogue.Find( "pack_ice" )!;
		var stat = ShopCatalogue.Purchase( item );
		Assert.AreEqual( $"bought.pack_ice.{item.Price}", stat.Key );
		Assert.AreEqual( Earned - item.Price, Record( (stat.Key, stat.Amount) ).Balance( Now ) );
		Assert.AreEqual( Earned - 120, Record( ("bought.pack_ice.120", 1) ).Balance( Now ), "bought when it was cheaper" );
		Assert.IsTrue( Record( ("bought.pack_ice.120", 1) ).Owns( "pack_ice" ) );
		Assert.IsFalse( Record().Owns( "pack_ice" ) );
	}

	[TestMethod]
	public void SendingAPurchaseTwiceCostsNothingExtra()
	{
		Assert.AreEqual( Earned - 300, Record( ("bought.pack_ice.300", 2) ).Balance( Now ) );
		Assert.AreEqual( Earned - 200, Record( ("bought.pack_ice.300", 1), ("bought.pack_ice.200", 1) ).Balance( Now ), "the cheaper of two prices" );
	}

	[TestMethod]
	public void ABalanceNeverFallsBelowZeroAndOwnersKeepTheirSkins()
	{
		var record = Record( ("bought.fleet_review.500", 1), ("bought.regatta.400", 1), ("bought.pack_ice.300", 1), ("bought.some_later_skin.2147483647", 1) );
		Assert.AreEqual( 0, record.Balance( Now ) );
		Assert.IsTrue( record.Owns( "fleet_review" ) && record.Owns( "regatta" ) && record.Owns( "pack_ice" ) );
	}

	[TestMethod]
	public void OtherStatsAndForgedNamesAreNoPurchases()
	{
		foreach ( var name in new[] { "bought.pack_ice", "bought.pack_ice.-300", "bought.pack_ice.300.1", "bought..300", "bought.pack_ice.99999999999", "rebought.pack_ice.300" } )
		{
			var record = Record( (name, 1) );
			Assert.AreEqual( Earned, record.Balance( Now ), name );
			Assert.IsFalse( record.Owns( "pack_ice" ), name );
		}

		foreach ( var sum in new[] { 0, -1, double.NaN } )
		{
			Assert.IsFalse( Record( ("bought.pack_ice.300", sum) ).Owns( "pack_ice" ), $"sum {sum}" );
		}
	}

	[TestMethod]
	public void EveryItemIsAPaintWithNamesAndEveryPaintIsFreeOrSold()
	{
		Assert.AreEqual( ShopCatalogue.All.Count, ShopCatalogue.All.Select( i => i.Id ).Distinct().Count() );
		var names = Directory.GetFiles( Path.Combine( LocalizationParityTests.LocalizationRoot(), "en" ) ).Select( File.ReadAllText ).ToList();
		void Named( string token ) => Assert.IsTrue( names.Any( t => t.Contains( $"\"{token}\"" ) ), token );
		foreach ( var item in ShopCatalogue.All.Where( i => i.IsPaint ) )
		{
			Assert.IsTrue( item.Price > 0 );
			Assert.IsTrue( item.Id.All( ch => char.IsAsciiLetterLower( ch ) || ch == '_' ), item.Id );
			Assert.IsTrue( item.Ships?.All( Camouflages.ShipClasses.Contains ) ?? true, item.Id );
			var ship = item.Ships?[0] ?? "carrier";
			var paint = Camouflages.Dress( ship, Camouflages.Default, item );
			Assert.AreEqual( paint, Camouflages.Fit( ship, paint ), item.Id );
			CollectionAssert.Contains( ShopCatalogue.Needed( paint.Camo, paint.Colour ).ToList(), item );
		}

		foreach ( var camo in Camouflages.All )
		{
			Named( Camouflages.NameToken( camo.Id ) );
			camo.Colours.ToList().ForEach( c => Named( Camouflages.ColourToken( c ) ) );
		}

		var free = Camouflages.All.Where( c => ShopCatalogue.Find( c.Id ) is null ).Select( c => c.Id ).ToList();
		CollectionAssert.AreEqual( new[] { "none", "splinter", "dazzle", "patches" }, free );
	}

	[TestMethod]
	public void SkinsStayOnTheClassesTheyFit()
	{
		Assert.AreEqual( "carrier:phantom_deck:sea_green", Camouflages.Sanitize( "carrier:phantom_deck:sea_green,cruiser:phantom_deck:sea_green" ) );
		Assert.AreEqual( "submarine:barracuda:open_water", Camouflages.Sanitize( "submarine:barracuda:rust,destroyer:barracuda:reef" ) );
		var worn = new ShipPaint( "dazzle", "rust" );
		Assert.AreEqual( worn, Camouflages.Dress( "cruiser", worn, ShopCatalogue.Find( "barracuda" )! ) );
	}

	/// <summary>The skins made for battlecruiser and frigate, with today's prices.</summary>
	[TestMethod]
	[DataRow( "tiger", 450, "battlecruiser" )]
	[DataRow( "tiger_white", 120, "battlecruiser" )]
	[DataRow( "wildfire", 500, "battlecruiser" )]
	[DataRow( "echo_sounder", 450, "frigate" )]
	[DataRow( "echo_sounder_amber", 120, "frigate" )]
	[DataRow( "frigatebird", 500, "frigate" )]
	[DataRow( "tartan", 550, "battlecruiser,frigate" )]
	[DataRow( "stained_glass", 600, "battlecruiser,frigate" )]
	public void SkinsOfTheNewShipsFitOnlyThem( string id, int price, string ships )
	{
		var item = ShopCatalogue.Find( id )!;
		Assert.AreEqual( price, item.Price );
		CollectionAssert.AreEqual( ships.Split( ',' ), Camouflages.ShipClasses.Where( item.Fits ).ToArray() );
	}

	[TestMethod]
	public void TheNewShipsWearWhatEveryShipCanWear()
	{
		// The place in the list is the class's row in the pattern tables, so the order is fixed.
		CollectionAssert.AreEqual( new[] { "carrier", "battleship", "cruiser", "submarine", "destroyer", "battlecruiser", "frigate" }, Camouflages.ShipClasses.ToArray() );
		Assert.AreEqual( "battlecruiser:tiger:white_tiger,frigate:koi:showa", Camouflages.Sanitize( "frigate:koi:showa,battlecruiser:tiger:white_tiger" ) );
		Assert.AreEqual( "", Camouflages.Sanitize( "frigate:tiger:bengal,battlecruiser:spearhead:rust" ) );
		Assert.AreEqual( "battlecruiser:tiger:bengal", Camouflages.OnlyOwned( "battlecruiser:tiger:white_tiger", Owning( "tiger" ) ) );
	}

	[TestMethod]
	public void DressingKeepsWhatFitsTogether()
	{
		var worn = new ShipPaint( "dazzle", "rust" );
		Assert.AreEqual( new ShipPaint( "dazzle", "fogbank" ), Camouflages.Dress( "cruiser", worn, ShopCatalogue.Find( "fogbank" )! ) );
		Assert.AreEqual( new ShipPaint( "swell", "rust" ), Camouflages.Dress( "cruiser", worn, ShopCatalogue.Find( "swell" )! ) );
		Assert.AreEqual( new ShipPaint( "pack_ice", "polar_night" ), Camouflages.Dress( "cruiser", worn, ShopCatalogue.Find( "pack_ice" )!, "polar_night" ) );
		Assert.AreEqual( new ShipPaint( "none", "fogbank" ), Camouflages.Dress( "cruiser", new ShipPaint( "pack_ice", "arctic" ), ShopCatalogue.Find( "fogbank" )! ) );
		Assert.AreEqual( new ShipPaint( "swell", "steel" ), Camouflages.Dress( "cruiser", new ShipPaint( "pack_ice", "arctic" ), ShopCatalogue.Find( "swell" )! ) );
	}

	[TestMethod]
	public void OnlyBoughtPaintIsWorn()
	{
		const string fleet = "carrier:swell:fogbank,battleship:pack_ice:arctic,cruiser:dazzle:heather,submarine:barracuda:reef,destroyer:patches:rust";
		Assert.AreEqual( fleet, Camouflages.OnlyOwned( fleet, _ => true ) );
		Assert.AreEqual( "cruiser:dazzle:steel,destroyer:patches:rust", Camouflages.OnlyOwned( fleet, _ => false ) );
		Assert.AreEqual( "carrier:none:fogbank,cruiser:dazzle:steel,submarine:barracuda:open_water,destroyer:patches:rust",
			Camouflages.OnlyOwned( fleet, Owning( "fogbank", "barracuda" ) ) );
		Assert.AreEqual( "carrier:swell:steel,cruiser:dazzle:steel,destroyer:patches:rust",
			Camouflages.OnlyOwned( fleet, Owning( "swell", "barracuda_reef" ) ), "an extra colour is no use without its scheme" );
	}

	/// <summary>A purchase is the player's at once (ADR-0050): on top of what the backend says, and gone from the list once it says so too.</summary>
	[TestMethod]
	public void APurchaseOnItsWayIsOwnedAndPaid()
	{
		var all = Achievements.All.Select( a => a.Id ).ToList();
		var now = new DateTime( 2026, 12, 27, 12, 0, 0, DateTimeKind.Utc );
		var record = new ServiceRecord( all, new Dictionary<string, double>() );
		var regatta = ShopCatalogue.Find( "regatta" )!;
		Assert.IsTrue( record.CanBuy( regatta, now ) );
		var after = record.With( new[] { regatta } );
		Assert.IsTrue( after.Owns( "regatta" ) );
		Assert.IsFalse( record.Owns( "regatta" ), "the backend's own record stays as it is" );
		Assert.IsFalse( after.CanBuy( regatta, now ) );
		Assert.AreEqual( record.Balance( now ) - regatta.Price, after.Balance( now ) );
		CollectionAssert.AreEqual( new[] { regatta }, record.StillOpen( new[] { "regatta" }, now ).ToArray() );
		Assert.AreEqual( 0, after.StillOpen( new[] { "regatta" }, now ).Count, "arrived" );
		Assert.AreEqual( record.Balance( now ) - 100, new ServiceRecord( all, new Dictionary<string, double> { ["bought.regatta.100"] = 1 } ).With( new[] { regatta } ).Balance( now ), "what was paid stays" );
	}

	[TestMethod]
	public void PurchasesOnTheirWayNeedTheMoneyAndTheScheme()
	{
		var now = new DateTime( 2026, 12, 27, 12, 0, 0, DateTimeKind.Utc );
		var poor = new ServiceRecord( Array.Empty<string>(), new Dictionary<string, double>() );
		Assert.AreEqual( 0, poor.StillOpen( ShopCatalogue.All.Select( i => i.Id ), now ).Count, "a file written by hand buys nothing" );
		var rich = new ServiceRecord( Achievements.All.Select( a => a.Id ), new Dictionary<string, double>() );
		Assert.AreEqual( 0, rich.StillOpen( new[] { "koi_showa", "no_such_item" }, now ).Count, "the scheme is missing" );
		Assert.IsTrue( rich.StillOpen( ShopCatalogue.All.Select( i => i.Id ), now ).Sum( i => i.Price ) <= rich.Balance( now ) );
	}
}
