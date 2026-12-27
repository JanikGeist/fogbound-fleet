using System.Text.Json;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Tests;

/// <summary>
/// Loads the raw JSON of every shipped data asset (<c>.ship</c>, <c>.rules</c>, <c>.smap</c>, no engine) and checks it:
/// the presets in Core match the assets, the maps are well formed and every map and rule set combination is playable
/// (architecture §5.1, GDD §4.4).
/// </summary>
[TestClass]
public class ContentTests
{
	private static readonly string AssetsRoot = FindAssetsRoot();

	private static string FindAssetsRoot()
	{
		var dir = new DirectoryInfo( AppContext.BaseDirectory );
		while ( dir is not null && !File.Exists( Path.Combine( dir.FullName, "schiffe_versenken.sbproj" ) ) )
		{
			dir = dir.Parent;
		}

		Assert.IsNotNull( dir, "repo root (schiffe_versenken.sbproj) not found" );
		return dir.FullName;
	}

	private static IEnumerable<string> Files( string extension )
		=> Directory.GetFiles( Path.Combine( AssetsRoot, "Assets", "data" ), "*." + extension, SearchOption.AllDirectories ).Order();

	private static JsonElement Read( string path ) => JsonDocument.Parse( File.ReadAllText( path ) ).RootElement.Clone();

	private static ShipClassDef LoadShip( string assetPath )
	{
		var json = Read( Path.Combine( AssetsRoot, "Assets", assetPath ) );
		return new ShipClassDef( json.GetProperty( "Id" ).GetString()!, json.GetProperty( "Length" ).GetInt32() );
	}

	private static RuleSet LoadRules( string file )
	{
		var j = Read( file );
		var rules = new RuleSet
		{
			Id = j.GetProperty( "Id" ).GetString()!,
			Adjacency = Enum.Parse<AdjacencyRule>( j.GetProperty( "Adjacency" ).GetString()! ),
			ExtraShotOnHit = j.GetProperty( "ExtraShotOnHit" ).GetBoolean(),
			RevealOnSunk = Enum.Parse<RevealOnSunk>( j.GetProperty( "RevealOnSunk" ).GetString()! ),
			FleetOrders = j.TryGetProperty( "FleetOrders", out var orders ) && orders.GetBoolean(),
		};

		var kind = Enum.Parse<ShotPolicyKind>( j.GetProperty( "Shots" ).GetString()! );
		rules.ShotPolicy = kind switch
		{
			ShotPolicyKind.Fixed => ShotPolicy.Fixed( j.GetProperty( "FixedShots" ).GetInt32() ),
			ShotPolicyKind.Salvo => ShotPolicy.Salvo,
			_ => ShotPolicy.One,
		};

		var turn = j.GetProperty( "TurnTimerSeconds" ).GetInt32();
		var placement = j.GetProperty( "PlacementTimerSeconds" ).GetInt32();
		rules.TurnTimerSeconds = turn > 0 ? turn : null;
		rules.PlacementTimerSeconds = placement > 0 ? placement : null;
		foreach ( var e in j.GetProperty( "Fleet" ).EnumerateArray() )
		{
			rules.Fleet.Add( new FleetEntry( LoadShip( e.GetProperty( "Ship" ).GetString()! ), e.GetProperty( "Count" ).GetInt32() ) );
		}

		return rules;
	}

	private static (string Id, int Width, int Height, string Mask, GridShape Shape) LoadMap( string file )
	{
		var j = Read( file );
		var w = j.GetProperty( "Width" ).GetInt32();
		var h = j.GetProperty( "Height" ).GetInt32();
		var mask = j.GetProperty( "Land" ).GetString()!;
		return (j.GetProperty( "Id" ).GetString()!, w, h, mask, new GridShape( w, h, LandMask.Parse( w, h, mask ) ));
	}

	private static List<RuleSet> AllRules() => Files( "rules" ).Select( LoadRules ).ToList();

	private static List<(string Id, int Width, int Height, string Mask, GridShape Shape)> AllMaps() => Files( "smap" ).Select( LoadMap ).ToList();

	[TestMethod]
	public void ShipAssets_MatchTheClassesOfTheClassicFleet()
	{
		var ships = Files( "ship" ).Select( f => LoadShip( Path.GetRelativePath( Path.Combine( AssetsRoot, "Assets" ), f ).Replace( '\\', '/' ) ) ).ToList();
		var expected = new[] { RuleSetPresets.Carrier, RuleSetPresets.Battleship, RuleSetPresets.Cruiser, RuleSetPresets.Submarine, RuleSetPresets.Destroyer };
		CollectionAssert.AreEquivalent( expected, ships );
	}

	[TestMethod]
	public void RuleSetAssets_EqualTheCorePresets()
	{
		var assets = AllRules();
		CollectionAssert.AreEquivalent( RuleSetPresets.AllIds.ToList(), assets.Select( r => r.Id ).ToList(), "one .rules asset per preset" );
		foreach ( var preset in RuleSetPresets.All() )
		{
			var asset = assets.Single( r => r.Id == preset.Id );
			Assert.IsTrue( asset.IsValid, $"{preset.Id} invalid" );
			CollectionAssert.AreEqual( preset.Fleet, asset.Fleet, $"{preset.Id}: fleet" );
			Assert.AreEqual( preset.Adjacency, asset.Adjacency, $"{preset.Id}: adjacency" );
			Assert.AreEqual( preset.ShotPolicy, asset.ShotPolicy, $"{preset.Id}: shot policy" );
			Assert.AreEqual( preset.ExtraShotOnHit, asset.ExtraShotOnHit, $"{preset.Id}: extra shot" );
			Assert.AreEqual( preset.FleetOrders, asset.FleetOrders, $"{preset.Id}: fleet orders" );
			Assert.AreEqual( preset.RevealOnSunk, asset.RevealOnSunk, $"{preset.Id}: reveal" );
			Assert.AreEqual( preset.TurnTimerSeconds, asset.TurnTimerSeconds, $"{preset.Id}: turn timer" );
			Assert.AreEqual( preset.PlacementTimerSeconds, asset.PlacementTimerSeconds, $"{preset.Id}: placement timer" );
		}
	}

	[TestMethod]
	public void MapAssets_EqualTheCorePresets()
	{
		var assets = AllMaps();
		CollectionAssert.AreEquivalent( MapPresets.AllIds.ToList(), assets.Select( m => m.Id ).ToList(), "one .smap asset per preset" );
		foreach ( var map in assets )
		{
			var preset = MapPresets.ById( map.Id )!;
			Assert.AreEqual( preset.Width, map.Shape.Width, $"{map.Id}: width" );
			Assert.AreEqual( preset.Height, map.Shape.Height, $"{map.Id}: height" );
			CollectionAssert.AreEqual( preset.LandCells.ToList(), map.Shape.LandCells.ToList(), $"{map.Id}: land" );
		}
	}

	[TestMethod]
	public void MapAssets_HaveWellFormedMasks()
	{
		foreach ( var map in AllMaps() )
		{
			Assert.IsTrue( LandMask.IsWellFormed( map.Width, map.Height, map.Mask ), $"{map.Id}: mask must be {map.Width}x{map.Height} of '#' and '.'" );
		}
	}

	[TestMethod]
	public void EveryMapAndRuleSetCombination_IsPlayable()
	{
		var rules = AllRules();
		var maps = AllMaps();
		Assert.IsTrue( rules.Count >= 3 && maps.Count >= 3 );
		foreach ( var map in maps )
		{
			foreach ( var rule in rules )
			{
				Assert.AreEqual( CompatibilityResult.Playable, Compatibility.Check( map.Shape, rule ), $"{map.Id} x {rule.Id}" );
			}
		}
	}

	[TestMethod]
	public void Archipelago_HasFourToSixSmallIslands_AndAtollHasAReefRingWithALagoon()
	{
		var arch = AllMaps().Single( m => m.Id == "archipelago" ).Shape;
		var islands = Islands( arch );
		Assert.IsTrue( islands.Count is >= 4 and <= 6, $"islands: {islands.Count}" );
		Assert.IsTrue( islands.All( i => i is >= 1 and <= 4 ), "each island has 1 to 4 cells" );

		var atoll = AllMaps().Single( m => m.Id == "atoll" ).Shape;
		var centre = new Coord( 6, 5 );
		Assert.IsTrue( atoll.IsWater( centre ), "lagoon centre is water" );
		Assert.IsTrue( atoll.LandCount >= 12, "ring reef" );
		var lagoon = Reach( atoll, centre, c => atoll.IsWater( c ) );
		Assert.IsTrue( lagoon.Count > 20, "lagoon is open water" );
		Assert.IsTrue( lagoon.Any( atoll.IsEdge ), "the reef has gaps: the lagoon is reachable from the open sea" );
	}

	[TestMethod]
	public void ConditionPresets_AreComplete_AndNamedInEnglishAndGerman()
	{
		// GDD §5.1: three times of day and five weathers, ids equal to the file names (ADR-0011 looks them up by id).
		var times = Files( "tod" ).ToDictionary( f => Read( f ).GetProperty( "Id" ).GetString()!, Read );
		var weathers = Files( "weather" ).ToDictionary( f => Read( f ).GetProperty( "Id" ).GetString()!, Read );
		CollectionAssert.AreEquivalent( new[] { "dawn", "midday", "golden_hour" }, times.Keys.ToArray() );
		CollectionAssert.AreEquivalent( new[] { "clear", "overcast", "rain", "storm" }, weathers.Keys.ToArray() );
		foreach ( var f in Files( "tod" ).Concat( Files( "weather" ) ) )
		{
			Assert.AreEqual( Path.GetFileNameWithoutExtension( f ), Read( f ).GetProperty( "Id" ).GetString() );
		}

		foreach ( var map in Files( "smap" ).Select( Read ) )
		{
			Assert.IsTrue( times.ContainsKey( map.GetProperty( "DefaultTimeOfDay" ).GetString()! ), "map default time of day exists" );
			Assert.IsTrue( weathers.ContainsKey( map.GetProperty( "DefaultWeather" ).GetString()! ), "map default weather exists" );
		}

		// The weather scale gets darker from Clear to Storm; only Storm has lightning. The waves are the same in all of them (ADR-0031).
		float W( string id, string key ) => weathers[id].TryGetProperty( key, out var v ) ? v.GetSingle() : 0f;
		var scale = new[] { "clear", "overcast", "rain", "storm" };
		foreach ( var key in new[] { "WaveHeight", "WaveLength", "WaveWidth", "WaveSteepness", "WaveSpeed", "CrossSea", "SeaWind", "FoamAmount" } )
		{
			Assert.IsTrue( W( "storm", key ) > 0f && scale.All( id => W( id, key ) == W( "storm", key ) ), $"every weather has the Storm's {key}" );
		}

		Assert.IsTrue( scale.Skip( 1 ).Zip( scale.Skip( 2 ) ).All( p => W( p.First, "Gloom" ) < W( p.Second, "Gloom" ) ) );
		Assert.IsTrue( W( "rain", "RainAmount" ) > 0f && W( "storm", "RainAmount" ) > W( "rain", "RainAmount" ) && W( "overcast", "RainAmount" ) == 0f );
		Assert.IsTrue( scale.All( id => (W( id, "LightningPerMinute" ) > 0f) == (id == "storm") ) );

		foreach ( var lang in new[] { "en", "de" } )
		{
			var keys = Read( Path.Combine( AssetsRoot, "Assets", "localization", lang, "menu.json" ) ).EnumerateObject().Select( p => p.Name ).ToHashSet();
			foreach ( var preset in times.Values.Concat( weathers.Values ) )
			{
				var token = preset.GetProperty( "NameToken" ).GetString()!;
				Assert.IsTrue( keys.Contains( token ), $"{lang}/menu.json lacks '{token}'" );
			}
		}
	}

	[TestMethod]
	public void NameTokens_ExistInEnglishAndGerman()
	{
		var tokens = new List<string>();
		foreach ( var ext in new[] { "ship", "rules", "smap" } )
		{
			tokens.AddRange( Files( ext ).Select( f => Read( f ).GetProperty( "NameToken" ).GetString()! ) );
		}

		Assert.AreEqual( 15, tokens.Count, "5 ships + 4 rule sets + 6 maps" );
		tokens.AddRange( Files( "rules" ).Select( f => $"rules.{Read( f ).GetProperty( "Id" ).GetString()}.desc" ) ); // the setup's tooltips
		foreach ( var lang in new[] { "en", "de" } )
		{
			var keys = Read( Path.Combine( LocalizationParityTests.LocalizationRoot(), lang, "data.json" ) ).EnumerateObject().Select( p => p.Name ).ToHashSet();
			foreach ( var token in tokens )
			{
				Assert.IsTrue( keys.Contains( token ), $"{lang}/data.json lacks '{token}'" );
			}
		}
	}

	private static List<int> Islands( GridShape grid )
	{
		var seen = new HashSet<Coord>();
		var sizes = new List<int>();
		foreach ( var c in grid.LandCells )
		{
			if ( seen.Contains( c ) )
			{
				continue;
			}

			var cells = Reach( grid, c, grid.IsLand );
			seen.UnionWith( cells );
			sizes.Add( cells.Count );
		}

		return sizes;
	}

	private static HashSet<Coord> Reach( GridShape grid, Coord start, Func<Coord, bool> include )
	{
		var seen = new HashSet<Coord> { start };
		var queue = new Queue<Coord>();
		queue.Enqueue( start );
		while ( queue.Count > 0 )
		{
			foreach ( var n in grid.Neighbours4( queue.Dequeue() ) )
			{
				if ( include( n ) && seen.Add( n ) )
				{
					queue.Enqueue( n );
				}
			}
		}

		return seen;
	}
}
