using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

[TestClass]
public class PlacementTests
{
	private static ShipPlacement P( string origin, Orientation o, int len, string id = "s" )
	{
		Assert.IsTrue( Coord.TryParse( origin, out var c ) );
		return new ShipPlacement( new ShipClassId( id ), c, o, len );
	}

	private static readonly GridShape Open = new( 10, 10 );

	[TestMethod]
	public void CandidateInsideIsOk()
	{
		var r = PlacementValidator.CheckPlacement( Open, AdjacencyRule.Allowed, P( "A1", Orientation.Horizontal, 5 ), new ShipPlacement[0] );
		Assert.IsTrue( r.IsValid );
		Assert.AreEqual( PlacementError.None, r.Reason );
	}

	[TestMethod]
	public void CandidateOutOfBounds()
	{
		var r = PlacementValidator.CheckPlacement( Open, AdjacencyRule.Allowed, P( "H1", Orientation.Horizontal, 5 ), new ShipPlacement[0] );
		Assert.AreEqual( PlacementError.OutOfBounds, r.Reason );
		Assert.AreEqual( new Coord( 10, 0 ), r.Cell );
		r = PlacementValidator.CheckPlacement( Open, AdjacencyRule.Allowed, P( "A8", Orientation.Vertical, 5 ), new ShipPlacement[0] );
		Assert.AreEqual( PlacementError.OutOfBounds, r.Reason );
	}

	[TestMethod]
	public void CandidateOnLand()
	{
		var grid = new GridShape( 5, 5, new[] { new Coord( 2, 0 ) } );
		var r = PlacementValidator.CheckPlacement( grid, AdjacencyRule.Allowed, P( "A1", Orientation.Horizontal, 4 ), new ShipPlacement[0] );
		Assert.AreEqual( PlacementError.OnLand, r.Reason );
		Assert.AreEqual( new Coord( 2, 0 ), r.Cell );
	}

	[TestMethod]
	public void CandidateOverlapsReportsConflictingShip()
	{
		var others = new[] { P( "A5", Orientation.Horizontal, 2 ), P( "C1", Orientation.Vertical, 4 ) };
		var r = PlacementValidator.CheckPlacement( Open, AdjacencyRule.Allowed, P( "A2", Orientation.Horizontal, 4 ), others );
		Assert.AreEqual( PlacementError.Overlaps, r.Reason );
		Assert.AreEqual( 1, r.ConflictShip );
		Assert.AreEqual( new Coord( 2, 1 ), r.Cell );
	}

	[TestMethod]
	public void AdjacencyRulesDifferOnEdgeAndDiagonalContact()
	{
		var other = new[] { P( "C3", Orientation.Horizontal, 2 ) }; // C3,D3
		var edge = P( "C4", Orientation.Horizontal, 2 ); // directly below
		var diagonal = P( "E4", Orientation.Horizontal, 2 ); // touches D3 only diagonally
		var far = P( "F6", Orientation.Horizontal, 2 );

		Assert.IsTrue( PlacementValidator.CheckPlacement( Open, AdjacencyRule.Allowed, edge, other ).IsValid );
		Assert.IsTrue( PlacementValidator.CheckPlacement( Open, AdjacencyRule.Allowed, diagonal, other ).IsValid );

		var r = PlacementValidator.CheckPlacement( Open, AdjacencyRule.NoEdgeContact, edge, other );
		Assert.AreEqual( PlacementError.Touches, r.Reason );
		Assert.AreEqual( 0, r.ConflictShip );
		Assert.IsTrue( PlacementValidator.CheckPlacement( Open, AdjacencyRule.NoEdgeContact, diagonal, other ).IsValid );

		Assert.AreEqual( PlacementError.Touches, PlacementValidator.CheckPlacement( Open, AdjacencyRule.NoContact, edge, other ).Reason );
		Assert.AreEqual( PlacementError.Touches, PlacementValidator.CheckPlacement( Open, AdjacencyRule.NoContact, diagonal, other ).Reason );
		Assert.IsTrue( PlacementValidator.CheckPlacement( Open, AdjacencyRule.NoContact, far, other ).IsValid );
	}

	private static Fleet ClassicFleet()
	{
		return new Fleet( new[]
		{
			P( "A1", Orientation.Horizontal, 5, "carrier" ),
			P( "A2", Orientation.Horizontal, 4, "battleship" ),
			P( "A3", Orientation.Horizontal, 3, "cruiser" ),
			P( "A4", Orientation.Horizontal, 3, "submarine" ),
			P( "A5", Orientation.Horizontal, 2, "destroyer" ),
		} );
	}

	[TestMethod]
	public void ValidFleetPasses()
	{
		Assert.IsTrue( PlacementValidator.ValidateFleet( Open, RuleSetPresets.Classic(), ClassicFleet() ).IsValid );
	}

	[TestMethod]
	public void FleetContactReportsIndicesOfBothShips()
	{
		var rules = RuleSetPresets.Classic();
		rules.Adjacency = AdjacencyRule.NoEdgeContact;
		var r = PlacementValidator.ValidateFleet( Open, rules, ClassicFleet() );
		Assert.AreEqual( PlacementError.Touches, r.Reason );
		Assert.AreEqual( 0, r.ShipIndex );
		Assert.AreEqual( 1, r.ConflictShip );
	}

	[TestMethod]
	public void FleetUnknownClassAndWrongLength()
	{
		var rules = RuleSetPresets.Classic();
		var unknown = new Fleet( new[] { P( "A1", Orientation.Horizontal, 5, "ufo" ) } );
		var r = PlacementValidator.ValidateFleet( Open, rules, unknown );
		Assert.AreEqual( (PlacementError.UnknownClass, 0), (r.Reason, r.ShipIndex) );

		var wrong = new Fleet( new[] { P( "A1", Orientation.Horizontal, 4, "carrier" ) } );
		r = PlacementValidator.ValidateFleet( Open, rules, wrong );
		Assert.AreEqual( (PlacementError.WrongLength, 0), (r.Reason, r.ShipIndex) );
	}

	[TestMethod]
	public void FleetBoundsAndLandUseFleetIndex()
	{
		var rules = RuleSetPresets.Classic();
		var ships = ClassicFleet().Ships.ToList();
		ships[2] = P( "I4", Orientation.Horizontal, 3, "cruiser" );
		var r = PlacementValidator.ValidateFleet( Open, rules, new Fleet( ships ) );
		Assert.AreEqual( (PlacementError.OutOfBounds, 2), (r.Reason, r.ShipIndex) );
	}

	[TestMethod]
	public void FleetCompositionMismatch()
	{
		var rules = RuleSetPresets.Classic();
		var missing = new Fleet( ClassicFleet().Ships.Take( 4 ) );
		Assert.AreEqual( PlacementError.WrongComposition, PlacementValidator.ValidateFleet( Open, rules, missing ).Reason );

		var ships = ClassicFleet().Ships.ToList();
		ships.Add( P( "A7", Orientation.Horizontal, 2, "destroyer" ) );
		Assert.IsFalse( PlacementValidator.MatchesComposition( rules, new Fleet( ships ) ) );

		ships = ClassicFleet().Ships.ToList();
		ships[4] = P( "A5", Orientation.Horizontal, 3, "cruiser" ); // wrong counts per class
		Assert.IsFalse( PlacementValidator.MatchesComposition( rules, new Fleet( ships ) ) );
		Assert.IsTrue( PlacementValidator.MatchesComposition( rules, ClassicFleet() ) );
	}

	[TestMethod]
	public void RandomPlacerProducesLegalFleets()
	{
		foreach ( var rules in RuleSetPresets.All() )
		{
			for ( ulong seed = 0; seed < 100; seed++ )
			{
				Assert.IsTrue( RandomPlacer.TryPlace( Open, rules, new DeterministicRng( seed ), out var fleet ), $"{rules.Id} seed {seed}" );
				var r = PlacementValidator.ValidateFleet( Open, rules, fleet );
				Assert.IsTrue( r.IsValid, $"{rules.Id} seed {seed}: {r}" );
			}
		}
	}

	[TestMethod]
	public void RandomPlacerKeepsShipNumbersInCompositionOrder()
	{
		var rules = RuleSetPresets.FullFleet();
		Assert.IsTrue( RandomPlacer.TryPlace( Open, rules, new DeterministicRng( 7 ), out var fleet ) );
		CollectionAssert.AreEqual( rules.ExpandFleet().Select( d => d.Id ).ToList(), fleet.Ships.Select( s => s.ClassId ).ToList() );
	}

	[TestMethod]
	public void RandomPlacerIsDeterministic()
	{
		var rules = RuleSetPresets.Classic();
		Assert.IsTrue( RandomPlacer.TryPlace( Open, rules, new DeterministicRng( 99 ), out var a ) );
		Assert.IsTrue( RandomPlacer.TryPlace( Open, rules, new DeterministicRng( 99 ), out var b ) );
		CollectionAssert.AreEqual( a.ToCanonicalBytes(), b.ToCanonicalBytes() );
		Assert.IsTrue( RandomPlacer.TryPlace( Open, rules, new DeterministicRng( 100 ), out var c ) );
		CollectionAssert.AreNotEqual( a.ToCanonicalBytes(), c.ToCanonicalBytes() );
	}

	[TestMethod]
	public void RandomPlacerAvoidsLandAndObviousPatterns()
	{
		var grid = MapPresets.Archipelago;
		var rules = RuleSetPresets.Classic();
		var edgeHeavy = 0;
		var interiorCells = 0;
		var total = 0;
		for ( ulong seed = 0; seed < 200; seed++ )
		{
			Assert.IsTrue( RandomPlacer.TryPlace( grid, rules, new DeterministicRng( seed ), out var fleet ) );
			Assert.IsTrue( PlacementValidator.ValidateFleet( grid, rules, fleet ).IsValid );
			Assert.IsFalse( fleet.Ships.All( s => s.Orientation == fleet[0].Orientation ), "all one direction" );
			if ( fleet.Ships.All( s => s.Cells.Any( grid.IsEdge ) ) )
			{
				edgeHeavy++;
			}

			foreach ( var s in fleet.Ships )
			{
				foreach ( var c in s.Cells )
				{
					total++;
					interiorCells += grid.IsEdge( c ) ? 0 : 1;
				}
			}
		}

		Assert.AreEqual( 0, edgeHeavy );
		// 11x11 has 40/121 = 33% edge cells; weighting must push the share of ship cells on the rim below that.
		var edgeShare = 1.0 - ((double)interiorCells / total);
		Assert.IsTrue( edgeShare < 0.30, $"edge share {edgeShare:P1}" );
	}

	[TestMethod]
	public void RandomPlacerFailsFastOnImpossibleCombos()
	{
		var rules = RuleSetPresets.Classic();
		var rng = new DeterministicRng( 1 );

		// Not enough water.
		var tiny = new GridShape( 3, 3 );
		Assert.IsFalse( RandomPlacer.TryPlace( tiny, rules, rng, out var f ) );
		Assert.IsNull( f );

		// Enough water in total, but no straight run of 11.
		var land = new List<Coord>();
		for ( var i = 0; i < 10; i++ )
		{
			land.Add( new Coord( 4, i ) );
		}

		var split = new GridShape( 10, 10, land );
		var carrierOnly = new RuleSet { Fleet = { new FleetEntry( RuleSetPresets.Carrier, 1 ) } };
		Assert.IsTrue( RandomPlacer.TryPlace( split, carrierOnly, rng, out _ ) );
		var tooLong = new RuleSet { Fleet = { new FleetEntry( new ShipClassDef( "huge", 11 ), 1 ) } };
		Assert.IsFalse( RandomPlacer.TryPlace( split, tooLong, rng, out _, maxAttempts: 20 ) );

		// Invalid or empty rule sets.
		Assert.IsFalse( RandomPlacer.TryPlace( Open, new RuleSet(), rng, out _ ) );
		var bad = RuleSetPresets.Classic();
		bad.ExtraShotOnHit = true;
		bad.ShotPolicy = ShotPolicy.Salvo;
		Assert.IsFalse( RandomPlacer.TryPlace( Open, bad, rng, out _ ) );
	}

	[TestMethod]
	public void RandomPlacerGivesUpWithinBudgetWhenContactRulesAreTooTight()
	{
		// A 5x5 board has 25 cells, the German fleet needs 30.
		Assert.IsFalse( RandomPlacer.TryPlace( new GridShape( 5, 5 ), RuleSetPresets.FullFleet(), new DeterministicRng( 1 ), out _ ) );
		// 8x8 has room by count (64 >= 30) but NoContact leaves no layout: must return false, not loop.
		Assert.IsFalse( RandomPlacer.TryPlace( new GridShape( 8, 8 ), RuleSetPresets.FullFleet(), new DeterministicRng( 1 ), out _, maxAttempts: 50 ) );
	}

	[TestMethod]
	public void CompatibilityOfPresetsAndEdgeCases()
	{
		foreach ( var map in MapPresets.All() )
		{
			foreach ( var rules in RuleSetPresets.All() )
			{
				Assert.AreEqual( CompatibilityResult.Playable, Compatibility.Check( map, rules ), $"{rules.Id} on {map.Width}x{map.Height} ({map.LandCount} land)" );
				Assert.IsTrue( Compatibility.IsPlayable( map, rules ) );
			}
		}

		Assert.AreEqual( CompatibilityResult.InvalidRules, Compatibility.Check( Open, new RuleSet() ) );
		Assert.AreEqual( CompatibilityResult.NotEnoughWater, Compatibility.Check( new GridShape( 3, 3 ), RuleSetPresets.Classic() ) );
		Assert.IsFalse( Compatibility.IsPlayable( new GridShape( 8, 8 ), RuleSetPresets.FullFleet() ) );
		Assert.AreEqual( CompatibilityResult.PlacementFailed, Compatibility.Check( new GridShape( 8, 8 ), RuleSetPresets.FullFleet() ) );
	}
}
