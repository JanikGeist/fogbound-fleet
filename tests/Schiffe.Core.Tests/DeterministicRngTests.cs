using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

[TestClass]
public class DeterministicRngTests
{
	[TestMethod]
	public void MatchesPcg32ReferenceVectors()
	{
		// Official pcg32-demo: pcg32_srandom_r(&rng, 42u, 54u)
		var rng = new DeterministicRng( 42, 54 );
		uint[] expected = { 0xa15c02b7, 0x7b47f409, 0xba1d3330, 0x83d2f293, 0xbfa4784b, 0xcbed606e };
		foreach ( var e in expected )
		{
			Assert.AreEqual( e, rng.NextUInt() );
		}
	}

	[TestMethod]
	public void SameSeedSameSequence()
	{
		var a = new DeterministicRng( 123, 7 );
		var b = new DeterministicRng( 123, 7 );
		for ( var i = 0; i < 100; i++ )
		{
			Assert.AreEqual( a.NextUInt(), b.NextUInt() );
		}
	}

	[TestMethod]
	public void DifferentStreamsDiffer()
	{
		var a = new DeterministicRng( 1, 1 );
		var b = new DeterministicRng( 1, 2 );
		Assert.AreNotEqual( a.NextUInt(), b.NextUInt() );
	}

	[TestMethod]
	public void NextIntStaysInRangeAndCoversAllValues()
	{
		var rng = new DeterministicRng( 5 );
		var seen = new bool[10];
		for ( var i = 0; i < 1000; i++ )
		{
			var v = rng.NextInt( 10 );
			Assert.IsTrue( v >= 0 && v < 10 );
			seen[v] = true;
		}

		Assert.IsTrue( seen.All( s => s ) );
	}

	[TestMethod]
	public void NextIntMinMaxHandlesNegativeRange()
	{
		var rng = new DeterministicRng( 9 );
		for ( var i = 0; i < 1000; i++ )
		{
			var v = rng.NextInt( -5, 5 );
			Assert.IsTrue( v >= -5 && v < 5 );
		}

		Assert.AreEqual( 3, rng.NextInt( 3, 4 ) );
	}

	[TestMethod]
	public void NextIntRejectsInvalidBounds()
	{
		var rng = new DeterministicRng( 1 );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => rng.NextInt( 0 ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => rng.NextInt( 5, 5 ) );
	}

	[TestMethod]
	public void NextIntIsRoughlyUniform()
	{
		var rng = new DeterministicRng( 2024 );
		var counts = new int[6];
		const int n = 60000;
		for ( var i = 0; i < n; i++ )
		{
			counts[rng.NextInt( 6 )]++;
		}

		foreach ( var c in counts )
		{
			Assert.IsTrue( Math.Abs( c - (n / 6) ) < 600, $"bucket count {c}" );
		}
	}

	[TestMethod]
	public void NextDoubleInUnitInterval()
	{
		var rng = new DeterministicRng( 77 );
		double sum = 0;
		for ( var i = 0; i < 10000; i++ )
		{
			var d = rng.NextDouble();
			Assert.IsTrue( d >= 0.0 && d < 1.0 );
			sum += d;
		}

		Assert.IsTrue( Math.Abs( (sum / 10000) - 0.5 ) < 0.02 );
	}

	[TestMethod]
	public void ShuffleIsPermutationAndDeterministic()
	{
		var a = Enumerable.Range( 0, 50 ).ToList();
		var b = Enumerable.Range( 0, 50 ).ToList();
		new DeterministicRng( 3 ).Shuffle( a );
		new DeterministicRng( 3 ).Shuffle( b );
		CollectionAssert.AreEqual( a, b );
		CollectionAssert.AreNotEqual( Enumerable.Range( 0, 50 ).ToList(), a );
		CollectionAssert.AreEquivalent( Enumerable.Range( 0, 50 ).ToList(), a );
	}

	[TestMethod]
	public void ShuffleHandlesTrivialLists()
	{
		var rng = new DeterministicRng( 1 );
		rng.Shuffle( new List<int>() );
		var one = new List<int> { 1 };
		rng.Shuffle( one );
		CollectionAssert.AreEqual( new[] { 1 }, one );
	}

	[TestMethod]
	public void SnapshotRestoreAndCloneContinueSequence()
	{
		var rng = new DeterministicRng( 11, 4 );
		rng.NextUInt();
		var snap = rng.GetState();
		var clone = rng.Clone();
		var restored = DeterministicRng.FromState( snap );
		for ( var i = 0; i < 20; i++ )
		{
			var v = rng.NextUInt();
			Assert.AreEqual( v, clone.NextUInt() );
			Assert.AreEqual( v, restored.NextUInt() );
		}
	}

	[TestMethod]
	[TestCategory( "Simulation" )]
	public void SimulationSmoke_ManyShufflesStayPermutations()
	{
		var rng = new DeterministicRng( 99 );
		for ( var run = 0; run < 2000; run++ )
		{
			var list = Enumerable.Range( 0, 20 ).ToList();
			rng.Shuffle( list );
			CollectionAssert.AreEquivalent( Enumerable.Range( 0, 20 ).ToList(), list );
		}
	}
}
