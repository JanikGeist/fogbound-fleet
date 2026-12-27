using Schiffe.Core.Fleets;
using Schiffe.Core.Rules;
using Schiffe.Core;

namespace Schiffe.Core.Tests;

[TestClass]
public class RuleSetTests
{
	[TestMethod]
	public void ClassicPresetMatchesGdd()
	{
		var r = RuleSetPresets.Classic();
		Assert.IsTrue( r.IsValid );
		Assert.AreEqual( 5, r.ShipCount );
		Assert.AreEqual( 17, r.TotalShipCells );
		CollectionAssert.AreEqual( new[] { 5, 4, 3, 3, 2 }, r.ExpandFleet().Select( d => d.Length ).ToList() );
		Assert.AreEqual( AdjacencyRule.Allowed, r.Adjacency );
		Assert.AreEqual( ShotPolicy.One, r.ShotPolicy );
		Assert.IsFalse( r.ExtraShotOnHit );
		Assert.AreEqual( RevealOnSunk.ClassAndPosition, r.RevealOnSunk );
		Assert.IsNull( r.TurnTimerSeconds );
		Assert.IsNull( r.PlacementTimerSeconds );
	}

	[TestMethod]
	public void GermanPresetMatchesGdd()
	{
		var r = RuleSetPresets.FullFleet();
		Assert.IsTrue( r.IsValid );
		Assert.AreEqual( 10, r.ShipCount );
		Assert.AreEqual( 5 + 8 + 9 + 8, r.TotalShipCells );
		CollectionAssert.AreEqual( new[] { 5, 4, 4, 3, 3, 3, 2, 2, 2, 2 }, r.ExpandFleet().Select( d => d.Length ).ToList() );
		Assert.AreEqual( AdjacencyRule.NoContact, r.Adjacency );
		Assert.AreEqual( ShotPolicy.One, r.ShotPolicy );
		Assert.IsTrue( r.ExtraShotOnHit );
	}

	[TestMethod]
	public void SalvoPresetMatchesGdd()
	{
		var r = RuleSetPresets.Salvo();
		Assert.IsTrue( r.IsValid );
		Assert.AreEqual( 17, r.TotalShipCells );
		Assert.AreEqual( ShotPolicyKind.Salvo, r.ShotPolicy.Kind );
		Assert.IsFalse( r.ExtraShotOnHit );
		Assert.AreEqual( AdjacencyRule.Allowed, r.Adjacency );
	}

	[TestMethod]
	public void PresetsAreIndependentInstances()
	{
		var a = RuleSetPresets.Classic();
		a.Fleet.Clear();
		Assert.AreEqual( 5, RuleSetPresets.Classic().ShipCount );
		Assert.AreEqual( 4, RuleSetPresets.All().Count );
		CollectionAssert.AreEquivalent( RuleSetPresets.AllIds.ToList(), RuleSetPresets.MenuOrder.ToList(), "the setup lists every rule set once" );
		CollectionAssert.AreEqual( RuleSetPresets.AllIds.ToList(), RuleSetPresets.All().Select( r => r.Id ).ToList() );
	}

	[TestMethod]
	public void ValidateFindsEveryProblem()
	{
		var r = new RuleSet();
		CollectionAssert.AreEqual( new[] { RuleSetError.EmptyFleet }, r.Validate().ToList() );

		r = RuleSetPresets.Classic();
		r.Fleet.Add( new FleetEntry( RuleSetPresets.Carrier, 0 ) );
		var errors = r.Validate();
		CollectionAssert.Contains( errors.ToList(), RuleSetError.NonPositiveCount );
		CollectionAssert.Contains( errors.ToList(), RuleSetError.DuplicateClass );

		r = RuleSetPresets.Classic();
		r.ShotPolicy = ShotPolicy.Fixed( 0 );
		CollectionAssert.Contains( r.Validate().ToList(), RuleSetError.InvalidShotCount );

		r = RuleSetPresets.Classic();
		r.TurnTimerSeconds = 0;
		CollectionAssert.Contains( r.Validate().ToList(), RuleSetError.InvalidTimer );
		r.TurnTimerSeconds = 30;
		r.PlacementTimerSeconds = -5;
		CollectionAssert.Contains( r.Validate().ToList(), RuleSetError.InvalidTimer );
		r.PlacementTimerSeconds = 90;
		Assert.IsTrue( r.IsValid );
	}

	[TestMethod]
	public void ExtraShotOnHitRequiresSingleShot()
	{
		var r = RuleSetPresets.Classic();
		r.ExtraShotOnHit = true;
		Assert.IsTrue( r.IsValid );
		r.ShotPolicy = ShotPolicy.Salvo;
		CollectionAssert.AreEqual( new[] { RuleSetError.ExtraShotWithMultiShot }, r.Validate().ToList() );
		r.ShotPolicy = ShotPolicy.Fixed( 2 );
		CollectionAssert.AreEqual( new[] { RuleSetError.ExtraShotWithMultiShot }, r.Validate().ToList() );
	}

	[TestMethod]
	public void ShotPolicyShotsFor()
	{
		Assert.AreEqual( 1, ShotPolicy.One.ShotsFor( 5 ) );
		Assert.AreEqual( 5, ShotPolicy.Salvo.ShotsFor( 5 ) );
		Assert.AreEqual( 2, ShotPolicy.Salvo.ShotsFor( 2 ) );
		Assert.AreEqual( 1, ShotPolicy.Salvo.ShotsFor( 0 ), "never fewer than one shot" );
		Assert.AreEqual( 3, ShotPolicy.Fixed( 3 ).ShotsFor( 5 ) );
		Assert.IsTrue( ShotPolicy.Fixed( 1 ).IsValid );
		Assert.IsFalse( ShotPolicy.Fixed( 0 ).IsValid );
	}

	[TestMethod]
	public void FindClass()
	{
		var r = RuleSetPresets.Classic();
		Assert.AreEqual( 4, r.FindClass( new ShipClassId( "battleship" ) )!.Length );
		Assert.IsNull( r.FindClass( new ShipClassId( "nope" ) ) );
	}

	[TestMethod]
	public void MapPresetsHaveTheDocumentedShape()
	{
		var open = MapPresets.OpenSea;
		Assert.AreEqual( (10, 10, 0), (open.Width, open.Height, open.LandCount) );
		var arch = MapPresets.Archipelago;
		Assert.AreEqual( (11, 11), (arch.Width, arch.Height) );
		Assert.IsTrue( arch.LandCount > 0 );
		Assert.AreEqual( 6, CountIslands( arch ) );
		var atoll = MapPresets.Atoll;
		Assert.AreEqual( (12, 12), (atoll.Width, atoll.Height) );
		Assert.IsTrue( atoll.IsLand( new Grid.Coord( 3, 3 ) ) );
		Assert.IsTrue( atoll.IsWater( new Grid.Coord( 5, 5 ) ), "lagoon" );
		Assert.AreEqual( (4, 12, 3), (CountIslands( MapPresets.Strait ), CountIslands( MapPresets.DriftIce ), CountIslands( MapPresets.ThreeBrothers )) );
		Assert.AreEqual( MapPresets.AllIds.Count, MapPresets.All().Count );
		foreach ( var id in MapPresets.AllIds )
		{
			Assert.IsNotNull( MapPresets.ById( id ) );
		}

		Assert.IsNull( MapPresets.ById( "nope" ) );
	}

	private static int CountIslands( Grid.GridShape g )
	{
		var seen = new HashSet<Grid.Coord>();
		var islands = 0;
		foreach ( var start in g.LandCells )
		{
			if ( !seen.Add( start ) )
			{
				continue;
			}

			islands++;
			var stack = new Stack<Grid.Coord>();
			stack.Push( start );
			while ( stack.Count > 0 )
			{
				foreach ( var n in g.Neighbours4( stack.Pop() ) )
				{
					if ( g.IsLand( n ) && seen.Add( n ) )
					{
						stack.Push( n );
					}
				}
			}
		}

		return islands;
	}
}
