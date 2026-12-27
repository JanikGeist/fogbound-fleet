using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

[TestClass]
public class AiStrategyTests
{
	private static readonly ShipClassId Destroyer = new( "destroyer" );

	private static RuleSet Rules( RevealOnSunk reveal = RevealOnSunk.ClassAndPosition, AdjacencyRule adj = AdjacencyRule.Allowed )
	{
		var r = RuleSetPresets.Classic();
		r.RevealOnSunk = reveal;
		r.Adjacency = adj;
		return r;
	}

	private static RuleSet Single( int length, RevealOnSunk reveal = RevealOnSunk.ClassAndPosition, AdjacencyRule adj = AdjacencyRule.Allowed )
	{
		var r = new RuleSet { Id = "t", RevealOnSunk = reveal, Adjacency = adj };
		r.Fleet.Add( new FleetEntry( new ShipClassDef( "s", length ), 1 ) );
		return r;
	}

	private static TargetBoard Board( RuleSet rules, int w = 10, int h = 10, IEnumerable<Coord>? land = null ) => new( new GridShape( w, h, land ), rules );

	private static void Hit( TargetBoard b, params (int x, int y)[] cells )
	{
		foreach ( var (x, y) in cells )
		{
			b.Apply( new Coord( x, y ), ShotResult.Hit );
		}
	}

	private static void Miss( TargetBoard b, params (int x, int y)[] cells )
	{
		foreach ( var (x, y) in cells )
		{
			b.Apply( new Coord( x, y ), ShotResult.Miss );
		}
	}

	[TestMethod]
	public void Factory_ReturnsMatchingTypes_AndRejectsUnknown()
	{
		Assert.IsInstanceOfType<EasyAi>( AiFactory.Create( AiDifficulty.Easy ) );
		Assert.IsInstanceOfType<NormalAi>( AiFactory.Create( AiDifficulty.Normal ) );
		Assert.IsInstanceOfType<HardAi>( AiFactory.Create( AiDifficulty.Hard ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => AiFactory.Create( (AiDifficulty)99 ) );
	}

	[TestMethod]
	public void Placement_ProducesValidFleet_AndFailsOnImpossibleRules()
	{
		var rules = RuleSetPresets.Classic();
		Assert.IsTrue( AiPlacement.TryPlace( MapPresets.OpenSea, rules, new DeterministicRng( 3 ), out var fleet ) );
		Assert.IsTrue( PlacementValidator.ValidateFleet( MapPresets.OpenSea, rules, fleet ).IsValid );
		Assert.IsFalse( AiPlacement.TryPlace( new GridShape( 3, 3 ), rules, new DeterministicRng( 3 ), out _ ) );
	}

	[TestMethod]
	[DataRow( AiDifficulty.Easy )]
	[DataRow( AiDifficulty.Normal )]
	[DataRow( AiDifficulty.Hard )]
	public void Strategies_AreDeterministicPerSeed_AndNeverPickShotCells( AiDifficulty d )
	{
		var rules = Rules();
		var b = Board( rules, land: new[] { new Coord( 4, 4 ) } );
		Miss( b, (0, 0), (1, 1) );
		Hit( b, (5, 5) );
		var ai = AiFactory.Create( d );
		var a = ai.ChooseTarget( b, rules, new DeterministicRng( 9 ) );
		Assert.AreEqual( a, ai.ChooseTarget( b, rules, new DeterministicRng( 9 ) ) );
		Assert.IsTrue( b.CanTarget( a ) );
	}

	[TestMethod]
	[DataRow( AiDifficulty.Easy )]
	[DataRow( AiDifficulty.Normal )]
	[DataRow( AiDifficulty.Hard )]
	public void Salvo_ReturnsDistinctTargetableCells_AndClampsToAvailable( AiDifficulty d )
	{
		var rules = RuleSetPresets.Salvo();
		var b = Board( rules, 3, 3 );
		var ai = AiFactory.Create( d );
		var salvo = ai.ChooseSalvo( b, rules, new DeterministicRng( 1 ), 4 );
		Assert.AreEqual( 4, salvo.Distinct().Count() );
		Assert.IsTrue( salvo.All( b.CanTarget ) );
		Assert.AreEqual( 0, ai.ChooseSalvo( b, rules, new DeterministicRng( 1 ), 0 ).Count );
		Assert.AreEqual( 9, ai.ChooseSalvo( b, rules, new DeterministicRng( 1 ), 20 ).Count );
	}

	[TestMethod]
	[DataRow( AiDifficulty.Easy )]
	[DataRow( AiDifficulty.Normal )]
	[DataRow( AiDifficulty.Hard )]
	public void FullBoard_Throws( AiDifficulty d )
	{
		var rules = Single( 1 );
		var b = Board( rules, 2, 1 );
		Miss( b, (0, 0), (1, 0) );
		Assert.ThrowsExactly<InvalidOperationException>( () => AiFactory.Create( d ).ChooseTarget( b, rules, new DeterministicRng( 1 ) ) );
		Assert.AreEqual( 0, AiFactory.Create( d ).ChooseSalvo( b, rules, new DeterministicRng( 1 ), 2 ).Count );
	}

	// Hunting spreads over the board; following a hit would only ever offer the few cells next to it.
	private static void AssertHunting( TargetBoard b, RuleSet rules )
	{
		var seen = new HashSet<Coord>();
		for ( ulong s = 0; s < 200; s++ )
		{
			seen.Add( new NormalAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		Assert.IsTrue( seen.Count > 20, $"only {seen.Count} distinct targets" );
	}

	// --- Easy ---

	[TestMethod]
	public void Easy_ProbesNeighbourAboutHalfTheTime()
	{
		var rules = Rules();
		var b = Board( rules );
		Hit( b, (5, 5) );
		var ai = new EasyAi();
		var near = 0;
		const int n = 400;
		for ( ulong s = 0; s < n; s++ )
		{
			var c = ai.ChooseTarget( b, rules, new DeterministicRng( s ) );
			if ( Math.Abs( c.X - 5 ) + Math.Abs( c.Y - 5 ) == 1 )
			{
				near++;
			}
		}

		Assert.IsTrue( near > n * 0.4 && near < n * 0.65, $"near {near}/{n}" );
	}

	[TestMethod]
	public void Easy_WithoutOpenNeighbour_StillShoots()
	{
		var rules = Rules();
		var b = Board( rules, 2, 1 );
		Hit( b, (0, 0) );
		for ( ulong s = 0; s < 20; s++ )
		{
			Assert.AreEqual( new Coord( 1, 0 ), new EasyAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		// Hit with all neighbours resolved: falls back to the random pick.
		var b2 = Board( rules, 3, 1 );
		Miss( b2, (1, 0) );
		Hit( b2, (0, 0) );
		for ( ulong s = 0; s < 20; s++ )
		{
			Assert.AreEqual( new Coord( 2, 0 ), new EasyAi().ChooseTarget( b2, rules, new DeterministicRng( s ) ) );
		}
	}

	// --- Normal ---

	[TestMethod]
	public void Normal_Hunts_OnParityOfShortestShip()
	{
		var rules = Rules();
		var b = Board( rules );
		for ( ulong s = 0; s < 50; s++ )
		{
			var c = new NormalAi().ChooseTarget( b, rules, new DeterministicRng( s ) );
			Assert.AreEqual( 0, (c.X + c.Y) % 2, "shortest ship is 2" );
		}
	}

	[TestMethod]
	public void Normal_ParityStepGrowsWhenSmallShipsAreSunk()
	{
		var rules = Single( 4 );
		var b = Board( rules );
		var classes = new HashSet<int>();
		for ( ulong s = 0; s < 50; s++ )
		{
			var c = new NormalAi().ChooseTarget( b, rules, new DeterministicRng( s ) );
			classes.Add( (c.X + c.Y) % 4 );
		}

		Assert.AreEqual( 1, classes.Count, "one parity class with step 4 (the fullest one)" );

		// Parity class with the most open cells wins: shoot out class 0 partly.
		var b2 = Board( rules, 4, 4 );
		Miss( b2, (0, 0), (1, 3) );
		var c2 = new NormalAi().ChooseTarget( b2, rules, new DeterministicRng( 1 ) );
		Assert.AreNotEqual( 0, (c2.X + c2.Y) % 4 );
	}

	[TestMethod]
	public void Normal_ProbesAroundLoneHit()
	{
		var rules = Rules();
		var b = Board( rules );
		Hit( b, (5, 5) );
		var seen = new HashSet<Coord>();
		for ( ulong s = 0; s < 100; s++ )
		{
			seen.Add( new NormalAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		CollectionAssert.AreEquivalent( new[] { new Coord( 5, 4 ), new Coord( 6, 5 ), new Coord( 5, 6 ), new Coord( 4, 5 ) }, seen.ToArray() );
	}

	[TestMethod]
	public void Normal_FinishesLineAtBothEnds()
	{
		var rules = Rules();
		var b = Board( rules );
		Hit( b, (3, 5), (4, 5) );
		var seen = new HashSet<Coord>();
		for ( ulong s = 0; s < 100; s++ )
		{
			seen.Add( new NormalAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		CollectionAssert.AreEquivalent( new[] { new Coord( 2, 5 ), new Coord( 5, 5 ) }, seen.ToArray() );

		// One end capped by a miss: only the other end remains.
		Miss( b, (5, 5) );
		Assert.AreEqual( new Coord( 2, 5 ), new NormalAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) ) );
	}

	[TestMethod]
	public void Normal_ReturnsToHuntingAfterSink()
	{
		var rules = Rules();
		var b = Board( rules );
		var ship = new ShipPlacement( Destroyer, new Coord( 3, 5 ), Orientation.Horizontal, 2 );
		Hit( b, (3, 5) );
		b.Apply( new Coord( 4, 5 ), ShotResult.Sunk( Destroyer, ship ) );
		AssertHunting( b, rules );
	}

	[TestMethod]
	public void Normal_ClassOnly_StopsFollowingWhenAllHitsExplained()
	{
		var rules = Rules( RevealOnSunk.ClassOnly );
		var b = Board( rules );
		Hit( b, (3, 5) );
		b.Apply( new Coord( 4, 5 ), ShotResult.Sunk( Destroyer ) );
		Assert.AreEqual( 2, b.Count( CellState.Hit ) );
		AssertHunting( b, rules );

		// One more hit than the sunk length explains: follow it.
		Hit( b, (8, 8) );
		var follow = new NormalAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) );
		Assert.AreEqual( 1, Math.Abs( follow.X - 8 ) + Math.Abs( follow.Y - 8 ) );
	}

	[TestMethod]
	public void Normal_HandlesAdjacentShips_ByExtendingTheLongestRun()
	{
		var rules = Rules();
		var b = Board( rules );

		// Two parallel runs of hits; the longer (3) is extended first.
		Hit( b, (2, 2), (3, 2), (4, 2), (2, 3) );
		var seen = new HashSet<Coord>();
		for ( ulong s = 0; s < 60; s++ )
		{
			seen.Add( new NormalAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		CollectionAssert.AreEquivalent( new[] { new Coord( 1, 2 ), new Coord( 5, 2 ) }, seen.ToArray() );
	}

	[TestMethod]
	public void Normal_Nothing_StillTerminatesOnSolidHitBlock()
	{
		// No reveal: hits stay forever, but the follow-up must run out of candidates and hunt again.
		var rules = Rules( RevealOnSunk.Nothing );
		var b = Board( rules, 3, 1 );
		Hit( b, (0, 0), (1, 0) );
		Assert.AreEqual( new Coord( 2, 0 ), new NormalAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) ) );
		Hit( b, (2, 0) );
		Assert.ThrowsExactly<InvalidOperationException>( () => new NormalAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) ) );
	}

	[TestMethod]
	public void Normal_FollowUpWithNoOpenNeighbour_FallsBackToHunt()
	{
		var rules = Single( 2 );
		var b = Board( rules, 4, 1 );
		Miss( b, (1, 0) );
		Hit( b, (0, 0) );
		var c = new NormalAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) );
		Assert.IsTrue( c.X >= 2 );
	}

	// --- Hard ---

	[TestMethod]
	public void Hard_TargetsTheUniqueCellThatMustHoldTheLastShip()
	{
		// 1x4 strip, ship of length 3, a miss at x=0: only cells 1..3 are possible, 1 and 3... placements: 1-3 only.
		var rules = Single( 3 );
		var b = Board( rules, 4, 1 );
		Miss( b, (0, 0) );
		var seen = new HashSet<Coord>();
		for ( ulong s = 0; s < 30; s++ )
		{
			seen.Add( new HardAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		CollectionAssert.AreEquivalent( new[] { new Coord( 1, 0 ), new Coord( 2, 0 ), new Coord( 3, 0 ) }, seen.ToArray() );

		// With the middle known to be a hit the only completion is x=1 or x=3 ... but 3-ship over x=1..3 is the sole
		// placement, so with x=2 hit the remaining cells are 1 and 3, both certain.
		var b2 = Board( rules, 4, 1 );
		Miss( b2, (0, 0) );
		Hit( b2, (2, 0) );
		Hit( b2, (1, 0) );
		Assert.AreEqual( new Coord( 3, 0 ), new HardAi().ChooseTarget( b2, rules, new DeterministicRng( 4 ) ) );
	}

	[TestMethod]
	public void Hard_IgnoresLandAndMisses_AndPicksMaxDensityCentre()
	{
		var rules = Single( 2 );
		var b = Board( rules, 3, 3 );
		// Centre of an empty 3x3 is covered by the most 2-cell placements (4).
		for ( ulong s = 0; s < 10; s++ )
		{
			Assert.AreEqual( new Coord( 1, 1 ), new HardAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		var d = HardAi.Density( b, rules );
		Assert.AreEqual( 4, d[b.Shape.IndexOf( new Coord( 1, 1 ) )] );
		Assert.AreEqual( 2, d[b.Shape.IndexOf( new Coord( 0, 0 ) )] );
	}

	[TestMethod]
	public void Hard_FinishesHits_AlongTheLine()
	{
		var rules = Single( 4 );
		var b = Board( rules );
		Hit( b, (4, 4), (5, 4) );
		var seen = new HashSet<Coord>();
		for ( ulong s = 0; s < 60; s++ )
		{
			seen.Add( new HardAi().ChooseTarget( b, rules, new DeterministicRng( s ) ) );
		}

		// 4-ship covering both hits: horizontally only; cells 3,4 and 6,4 reachable, 2,4 and 7,4 less likely.
		Assert.IsTrue( seen.IsSubsetOf( new[] { new Coord( 3, 4 ), new Coord( 6, 4 ) } ), string.Join( ",", seen ) );
	}

	[TestMethod]
	public void Hard_ClassAndPosition_AdjacencyExcludesCellsNextToSunk()
	{
		var rules = Single( 2, adj: AdjacencyRule.NoContact );
		rules.Fleet.Add( new FleetEntry( new ShipClassDef( "big", 1 ), 1 ) );
		var b = Board( rules, 5, 1 );
		var big = new ShipPlacement( new ShipClassId( "big" ), new Coord( 0, 0 ), Orientation.Horizontal, 1 );
		b.Apply( new Coord( 0, 0 ), ShotResult.Sunk( new ShipClassId( "big" ), big ) );

		// Remaining ship has length 2; cell (1,0) touches the sunk ship so only (2..4) host it.
		var d = HardAi.Density( b, rules );
		Assert.AreEqual( 0, d[1] );
		Assert.IsTrue( d[2] > 0 && d[3] > 0 && d[4] > 0 );
		Assert.AreNotEqual( new Coord( 1, 0 ), new HardAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) ) );
	}

	[TestMethod]
	public void Hard_EdgeAdjacency_AllowsDiagonalButNotEdgeNeighbours()
	{
		var rules = Single( 1, adj: AdjacencyRule.NoEdgeContact );
		rules.Fleet.Add( new FleetEntry( new ShipClassDef( "big", 1 ), 1 ) );
		var b = Board( rules, 3, 3 );
		var big = new ShipPlacement( new ShipClassId( "big" ), new Coord( 1, 1 ), Orientation.Horizontal, 1 );
		b.Apply( new Coord( 1, 1 ), ShotResult.Sunk( new ShipClassId( "big" ), big ) );
		var d = HardAi.Density( b, rules );
		Assert.AreEqual( 0, d[b.Shape.IndexOf( new Coord( 1, 0 ) )] );
		Assert.IsTrue( d[b.Shape.IndexOf( new Coord( 0, 0 ) )] > 0 );
	}

	[TestMethod]
	public void Hard_ClassOnly_ExplainedHitsBlock_UnexplainedStayOpen()
	{
		var rules = Single( 2, RevealOnSunk.ClassOnly );
		rules.Fleet.Add( new FleetEntry( new ShipClassDef( "x", 2 ), 1 ) );
		var b = Board( rules, 8, 1 );
		Hit( b, (0, 0) );
		b.Apply( new Coord( 1, 0 ), ShotResult.Sunk( new ShipClassId( "s" ) ) );
		var d = HardAi.Density( b, rules );

		// Both hits belong to the sunk ship: they block, nothing is boosted.
		Assert.AreEqual( 0, d[0] );
		Assert.AreEqual( d[3], d[4] );

		// A third hit isn't explained: placements over it get the boost.
		Hit( b, (5, 0) );
		var d2 = HardAi.Density( b, rules );
		Assert.IsTrue( d2[4] > d2[3] * 5, "cells next to the open hit dominate" );
	}

	[TestMethod]
	public void Hard_Nothing_KeepsFullFleetAndTreatsHitsAsOpen()
	{
		var rules = Rules( RevealOnSunk.Nothing );
		var b = Board( rules );
		Hit( b, (4, 4) );
		var c = new HardAi().ChooseTarget( b, rules, new DeterministicRng( 2 ) );
		Assert.AreEqual( 1, Math.Abs( c.X - 4 ) + Math.Abs( c.Y - 4 ) );
	}

	[TestMethod]
	public void Hard_RespectsIslands()
	{
		var rules = Single( 3 );
		var land = new[] { new Coord( 2, 0 ) };
		var b = Board( rules, 5, 1, land );
		var d = HardAi.Density( b, rules );
		Assert.AreEqual( 0, d[2] );

		// Only cells 2..4 can't hold it (land at 2): cells 0,1 too short, so 3 and 4 are impossible too.
		Assert.IsTrue( d.All( x => x == 0 ) );
		var c = new HardAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) );
		Assert.IsTrue( b.CanTarget( c ), "contradictory board falls back to a random legal cell" );
	}

	[TestMethod]
	public void Hard_AllKnownSunk_FallsBackToRandomLegalCell()
	{
		var rules = Single( 1 );
		var b = Board( rules, 3, 1 );
		var s = new ShipPlacement( new ShipClassId( "s" ), new Coord( 0, 0 ), Orientation.Horizontal, 1 );
		b.Apply( new Coord( 0, 0 ), ShotResult.Sunk( new ShipClassId( "s" ), s ) );
		Assert.IsTrue( b.AllKnownSunk );
		Assert.IsTrue( b.CanTarget( new HardAi().ChooseTarget( b, rules, new DeterministicRng( 1 ) ) ) );
	}

	[TestMethod]
	public void RebuiltStrategy_GivesSameDecisionAsLongLivedOne()
	{
		var rules = Rules();
		var b = Board( rules );
		Hit( b, (2, 2) );
		var a = new HardAi();
		a.ChooseTarget( b, rules, new DeterministicRng( 1 ) );
		Assert.AreEqual( a.ChooseTarget( b, rules, new DeterministicRng( 5 ) ), new HardAi().ChooseTarget( b, rules, new DeterministicRng( 5 ) ) );
	}
}
