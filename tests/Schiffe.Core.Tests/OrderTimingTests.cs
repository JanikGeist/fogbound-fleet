#nullable enable

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

[TestClass]
public class OrderTimingTests
{
	[TestMethod]
	public void EveryOrderStaysWithinItsBudget()
	{
		foreach ( var kind in FleetOrders.All )
		{
			var cells = OrderPattern.Size( kind, OrderRequirements.LengthOf( kind ), 10 );
			Assert.IsTrue( OrderTiming.Total( kind, cells, CinematicsMode.Full ) <= OrderTiming.Budget( kind ), $"{kind} takes {OrderTiming.Total( kind, cells, CinematicsMode.Full )} s" );
			Assert.IsTrue( OrderTiming.Total( kind, cells, CinematicsMode.Short ) <= OrderTiming.Budget( kind ) * 0.45f + 0.001f, $"{kind} Short" );
			Assert.IsTrue( OrderTiming.Budget( kind ) < OrderTiming.Timeout( kind ), $"{kind} timeout" );
			Assert.AreEqual( 0f, OrderTiming.Total( kind, cells, CinematicsMode.Off ), $"{kind} Off" );
		}
	}

	[TestMethod]
	public void BombsAndTorpedoReachTheCellsInOrder()
	{
		foreach ( var kind in new[] { OrderKind.AirStrike, OrderKind.Torpedo } )
		{
			var times = Enumerable.Range( 0, 10 ).Select( i => OrderTiming.Arrival( kind, i, CinematicsMode.Full ) ).ToList();
			CollectionAssert.AreEqual( times.OrderBy( t => t ).ToList(), times );
			Assert.IsTrue( times[0] > OrderTiming.Launch( kind, CinematicsMode.Full ) );
		}

		Assert.IsTrue( OrderTiming.Arrival( OrderKind.AirStrike, 0, CinematicsMode.Full ) - OrderTiming.BombFall( CinematicsMode.Full ) > 0f, "a bomb is not released before the order" );
	}

	[TestMethod]
	public void LampsStandOnTheOutlineOfTheQuarter()
	{
		var math = new ZoneGridMath( 10, 10, 100f );
		var open = new GridShape( 10, 10 );
		var lamps = FloatGridMath.QuarterLamps( math, open, 1 ); // north-east
		Assert.AreEqual( 20, lamps.Count );
		Assert.AreEqual( 20, lamps.Distinct().Count() );
		Assert.IsTrue( lamps.All( p => p.X is >= 0f and <= 500f && p.Y is <= 0f and >= -500f ) );
		Assert.IsTrue( lamps.All( p => p.X is 0f or 500f || p.Y is 0f or -500f ) );
		var smallest = FloatGridMath.QuarterLamps( math, open, 12 ); // A1–C3
		Assert.AreEqual( 12, smallest.Distinct().Count() );
		Assert.IsTrue( smallest.All( p => p.X is >= 200f and <= 500f && p.Y is >= 200f and <= 500f ) );
	}
}
