using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

/// <summary>
/// The engine-free island shape behind the M6 island art (<see cref="IslandShape"/>): the footprint rule of PoC finding F6
/// (land above the water only inside the land cells), the height limits that keep the grid readable, rounded corners,
/// determinism, clusters and the atoll lagoon test.
/// </summary>
[TestClass]
public class IslandShapeTests
{
	private const float Cell = 1600f;

	private static IslandShape Single( bool reef = false, int seed = 0 )
		=> new( new GridShape( 5, 5, new[] { new Coord( 2, 2 ) } ), reef, seed );

	// Points on a fine lattice over the grid and half a cell around it.
	private static IEnumerable<(float Col, float Row)> Lattice( GridShape grid, float step = 0.05f )
	{
		for ( var row = -0.5f; row <= grid.Height + 0.5f; row += step )
		{
			for ( var col = -0.5f; col <= grid.Width + 0.5f; col += step )
			{
				yield return (col, row);
			}
		}
	}

	// Distance from a point to the nearest land cell's square (0 inside land).
	private static float FootprintDistance( GridShape grid, float col, float row )
	{
		var best = float.MaxValue;
		foreach ( var c in grid.LandCells )
		{
			var dx = MathF.Max( MathF.Max( c.X - col, col - (c.X + 1) ), 0f );
			var dy = MathF.Max( MathF.Max( c.Y - row, row - (c.Y + 1) ), 0f );
			best = MathF.Min( best, MathF.Sqrt( (dx * dx) + (dy * dy) ) );
		}

		return best;
	}

	[TestMethod]
	public void Signed_IsPositiveInsideLand_AndNegativeInWater()
	{
		var shape = Single();
		Assert.IsTrue( shape.Signed( 2.5f, 2.5f ) > 0.2f, "centre of the land cell" );
		Assert.IsTrue( shape.Signed( 0.5f, 0.5f ) < -1f, "two cells away" );
		Assert.IsTrue( shape.Signed( 3.2f, 2.5f ) < 0f, "the neighbouring water cell" );
	}

	[TestMethod]
	public void Signed_IsCappedFarFromLand()
	{
		var shape = new IslandShape( new GridShape( 10, 10, new[] { new Coord( 0, 0 ) } ), reef: false );
		Assert.IsTrue( shape.Signed( 9.5f, 9.5f ) >= -2.5f - IslandShape.CoastInset - 0.06f );
	}

	[TestMethod]
	public void LandStaysInsideItsCells_OnEveryMap()
	{
		// F6: nothing stands above the water more than 0.02 cell outside the land cells, in any style.
		foreach ( var grid in MapPresets.All() )
		{
			foreach ( var (reef, ice) in new[] { (false, false), (true, false), (false, true) } )
			{
				var shape = new IslandShape( grid, reef, (grid.Width * 31) + grid.Height, ice );
				foreach ( var (col, row) in Lattice( grid ) )
				{
					if ( FootprintDistance( grid, col, row ) > 0.02f )
					{
						Assert.IsTrue( shape.Height( col, row, Cell ) < 0f, $"{grid.Width}x{grid.Height} reef={reef} ice={ice}: land at ({col:0.00}, {row:0.00})" );
					}
				}
			}
		}
	}

	[TestMethod]
	public void OpenSea_HasNoLandAboveTheWater()
	{
		var grid = MapPresets.OpenSea;
		var shape = new IslandShape( grid, reef: false );
		Assert.AreEqual( 0, shape.Clusters().Count );
		Assert.IsTrue( Lattice( grid, 0.25f ).All( p => shape.Height( p.Col, p.Row, Cell ) == IslandShape.Floor ) );
	}

	[TestMethod]
	public void CellCentres_AreDryLand()
	{
		foreach ( var grid in MapPresets.All().Where( m => m.LandCount > 0 ) )
		{
			foreach ( var reef in new[] { false, true } )
			{
				var shape = new IslandShape( grid, reef, 7 );
				foreach ( var c in grid.LandCells )
				{
					Assert.IsTrue( shape.Height( c.X + 0.5f, c.Y + 0.5f, Cell ) > 25f, $"{c} reef={reef}" );
				}
			}
		}
	}

	[TestMethod]
	public void Heights_StayLow_AndTheReefIsLowerThanTheRocks()
	{
		// Readability: the rock stays well under half a cell, the reef is lower: a crest that clears a storm swell (130 units), dunes and a knoll per motu.
		var grid = MapPresets.Archipelago;
		var rocks = new IslandShape( grid, reef: false, 11 );
		var reef = new IslandShape( grid, reef: true, 11 );
		var maxRock = Lattice( grid ).Max( p => rocks.Height( p.Col, p.Row, Cell ) );
		var maxReef = Lattice( grid ).Max( p => reef.Height( p.Col, p.Row, Cell ) );
		Assert.IsTrue( maxRock <= Cell * 0.4f, $"rock {maxRock}" );
		Assert.IsTrue( maxRock >= Cell * 0.1f, $"rock {maxRock}: islands should rise above the swell" );
		Assert.IsTrue( maxReef < maxRock, $"reef {maxReef} vs rock {maxRock}" );
		Assert.IsTrue( maxReef <= Cell * 0.26f, $"reef {maxReef}" );
		Assert.IsTrue( maxReef >= 130f, $"reef {maxReef}: should clear the storm swell" );
	}

	[TestMethod]
	public void Icebergs_StandAboveTheSwell_AndLeaveRoomToBuild()
	{
		var grid = MapPresets.DriftIce;
		var shape = new IslandShape( grid, reef: false, (grid.Width * 31) + grid.Height, ice: true );
		foreach ( var c in grid.LandCells )
		{
			Assert.IsTrue( shape.Height( c.X + 0.5f, c.Y + 0.5f, Cell ) is > 35f and < Cell * 0.33f, $"{c}: the middle is where emplacements stand" );
		}

		Assert.IsTrue( Lattice( grid ).Max( p => shape.Height( p.Col, p.Row, Cell ) ) <= Cell * 0.42f, "readability" );
		var floes = shape.Clusters().Where( ( _, k ) => shape.IsFloe( k ) ).ToList();
		Assert.AreEqual( 6, floes.Count, "half of the twelve" );
		Assert.IsTrue( floes.All( f => shape.Height( f[0].X + 0.5f, f[0].Y + 0.5f, Cell ) < Cell * 0.08f ), "flat" );
	}

	[TestMethod]
	public void Motus_RiseToKnolls_OfDifferentHeights()
	{
		// The Atoll's motus are not flat sandbanks: each rises to a knoll, and they differ.
		var grid = MapPresets.Atoll;
		var shape = new IslandShape( grid, reef: true, (grid.Width * 31) + grid.Height );
		var tops = shape.Clusters()
			.Select( island => island.SelectMany( c => Enumerable.Range( 0, 100 ).Select( k => shape.Height( c.X + 0.05f + (k % 10 * 0.1f), c.Y + 0.05f + (k / 10 * 0.1f), Cell ) ) ).Max() )
			.ToList();
		Assert.IsTrue( tops.Min() >= 130f, $"lowest motu {tops.Min()}: should clear the storm swell" );
		Assert.IsTrue( tops.Max() >= Cell * 0.12f, $"highest motu {tops.Max()}" );
		Assert.IsTrue( tops.Max() >= tops.Min() * 1.4f, $"motus {tops.Min()} to {tops.Max()}" );
	}

	[TestMethod]
	public void EachIsland_HasItsOwnHeight_AndASummit()
	{
		// Islands of one map differ (a low skerry beside a high rock), and each rises to a summit instead of a flat plateau.
		var grid = MapPresets.Archipelago;
		var shape = new IslandShape( grid, reef: false, (grid.Width * 31) + grid.Height );
		var tops = new List<float>();
		foreach ( var island in shape.Clusters() )
		{
			var heights = new List<float>();
			foreach ( var c in island )
			{
				for ( var y = 0.05f; y < 1f; y += 0.1f )
				{
					for ( var x = 0.05f; x < 1f; x += 0.1f )
					{
						heights.Add( shape.Height( c.X + x, c.Y + y, Cell ) );
					}
				}
			}

			heights.Sort();
			var top = heights[^1];
			tops.Add( top );
			Assert.IsTrue( top > heights[heights.Count * 3 / 4] * 1.25f, $"island at {island[0]}: top {top} over a flat top" );
		}

		Assert.IsTrue( tops.Max() >= tops.Min() * 1.8f, $"tallest {tops.Max()} vs lowest {tops.Min()}" );
	}

	[TestMethod]
	public void Heights_ScaleWithTheCellSize()
	{
		var shape = new IslandShape( MapPresets.Archipelago, reef: false, 3 );
		var c = MapPresets.Archipelago.LandCells[0];
		Assert.IsTrue( shape.Height( c.X + 0.5f, c.Y + 0.5f, Cell * 2f ) > shape.Height( c.X + 0.5f, c.Y + 0.5f, Cell ) );
	}

	[TestMethod]
	public void ConvexCorners_AreRounded()
	{
		// A lone cell: a point near its corner lies farther outside the coast than a point the same distance in from an edge's middle.
		var shape = Single();
		var nearCorner = shape.Signed( 2.06f, 2.06f );
		var nearEdge = shape.Signed( 2.5f, 2.06f );
		Assert.IsTrue( nearCorner < nearEdge - 0.05f, $"corner {nearCorner} edge {nearEdge}" );
		Assert.IsTrue( nearCorner < 0f, "the very corner of a lone cell is water" );
	}

	[TestMethod]
	public void InnerEdges_OfAStrip_AreNotCoast()
	{
		// Two land cells side by side read as one island: the shared edge is deep inside the land.
		var shape = new IslandShape( new GridShape( 6, 5, new[] { new Coord( 2, 2 ), new Coord( 3, 2 ) } ), reef: false );
		Assert.IsTrue( shape.Signed( 3f, 2.5f ) > 0.15f, "the shared edge is land" );
		Assert.IsTrue( shape.Signed( 3f, 2.5f ) > shape.Signed( 3f, 2.12f ), "deeper than the coast beside it" );
		Assert.IsTrue( shape.Height( 3f, 2.5f, Cell ) > 50f );
	}

	[TestMethod]
	public void Signed_IsContinuous()
	{
		// No seams where the land and the water branches meet, at edges and around rounded corners (checked where anything is drawn).
		foreach ( var grid in MapPresets.All().Where( m => m.LandCount > 0 ) )
		{
			var shape = new IslandShape( grid, reef: false, 5 );
			const float step = 0.01f;
			for ( var row = 0.37f; row < grid.Height; row += 1.13f )
			{
				var prev = shape.Signed( -0.5f, row );
				for ( var col = -0.5f + step; col <= grid.Width + 0.5f; col += step )
				{
					var now = shape.Signed( col, row );
					if ( now > -1.8f && prev > -1.8f )
					{
						Assert.IsTrue( MathF.Abs( now - prev ) < 0.05f, $"jump {prev} -> {now} at ({col:0.00}, {row:0.00})" );
					}

					prev = now;
				}
			}
		}
	}

	[TestMethod]
	public void SameSeed_SameShape_OtherSeed_OtherShape()
	{
		var grid = MapPresets.Archipelago;
		var a = new IslandShape( grid, reef: false, 42 );
		var b = new IslandShape( grid, reef: false, 42 );
		var c = new IslandShape( grid, reef: false, 43 );
		var points = Lattice( grid, 0.3f ).ToList();
		Assert.IsTrue( points.All( p => a.Height( p.Col, p.Row, Cell ) == b.Height( p.Col, p.Row, Cell ) ) );
		Assert.IsTrue( points.Any( p => a.Height( p.Col, p.Row, Cell ) != c.Height( p.Col, p.Row, Cell ) ) );
		Assert.AreEqual( 42, a.Seed );
	}

	[TestMethod]
	public void Properties_FollowTheStyle()
	{
		Assert.IsTrue( Single( reef: true ).Reef );
		Assert.IsFalse( Single().Reef );
		Assert.IsTrue( Single( reef: true ).BeachWidth > Single().BeachWidth, "the reef has a wider beach" );
		Assert.AreEqual( 5, Single().Grid.Width );
		Assert.IsFalse( Single().IsLand( -1, 2 ), "outside the grid is water" );
		Assert.IsTrue( Single().IsLand( 2, 2 ) );
	}

	[TestMethod]
	public void Clusters_AreTheFourNeighbourIslands()
	{
		var grid = new GridShape( 5, 4, new[] { new Coord( 0, 0 ), new Coord( 1, 0 ), new Coord( 1, 1 ), new Coord( 3, 2 ), new Coord( 4, 3 ) } );
		var clusters = new IslandShape( grid, reef: false ).Clusters();
		CollectionAssert.AreEqual( new[] { 3, 1, 1 }, clusters.Select( c => c.Count ).ToArray(), "diagonal neighbours are separate islands" );
		Assert.AreEqual( new Coord( 0, 0 ), clusters[0][0], "scan order" );
		Assert.AreEqual( 6, new IslandShape( MapPresets.Archipelago, reef: false ).Clusters().Count, "the Archipelago has six islands" );
	}

	[TestMethod]
	public void Enclosure_FindsTheAtollLagoon()
	{
		var shape = new IslandShape( MapPresets.Atoll, reef: true );
		Assert.IsTrue( shape.Enclosure( 6f, 6f ) >= 0.85f, "lagoon centre" );
		Assert.IsTrue( shape.Enclosure( 0.5f, 11.5f ) <= 0.4f, "open-sea corner" );
		Assert.AreEqual( 0f, new IslandShape( MapPresets.OpenSea, reef: false ).Enclosure( 5f, 5f ) );
	}

	[TestMethod]
	public void Hash01_IsStableAndInRange()
	{
		var values = new List<float>();
		for ( var i = -20; i < 20; i++ )
		{
			for ( var j = -20; j < 20; j++ )
			{
				var v = IslandShape.Hash01( i, j, 3 );
				Assert.IsTrue( v is >= 0f and <= 1f );
				Assert.AreEqual( v, IslandShape.Hash01( i, j, 3 ) );
				values.Add( v );
			}
		}

		Assert.IsTrue( values.Average() is > 0.4f and < 0.6f, "roughly uniform" );
		Assert.AreNotEqual( IslandShape.Hash01( 1, 2, 3 ), IslandShape.Hash01( 1, 2, 4 ), "the salt changes the value" );
	}

	[TestMethod]
	public void Fbm_And_Smooth_StayInRange()
	{
		var shape = Single( seed: 9 );
		for ( var x = -3f; x < 3f; x += 0.17f )
		{
			var v = shape.Fbm( x, x * 0.7f );
			Assert.IsTrue( v is >= 0f and <= 1f );
		}

		Assert.AreEqual( 0f, IslandShape.Smooth( -1f ) );
		Assert.AreEqual( 1f, IslandShape.Smooth( 2f ) );
		Assert.AreEqual( 0.5f, IslandShape.Smooth( 0.5f ), 1e-6f );
	}
}
