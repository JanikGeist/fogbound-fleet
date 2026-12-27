using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

/// <summary>The engine-free models behind the placement UI and the battle HUD.</summary>
[TestClass]
public class BattleUiModelTests
{
	private static FleetPlacement Empty( AdjacencyRule? adjacency = null )
	{
		var rules = RuleSetPresets.Classic();
		if ( adjacency is { } a )
		{
			rules.Adjacency = a;
		}

		return new FleetPlacement( MapPresets.OpenSea, rules );
	}

	private static int Slot( FleetPlacement p, string classId ) => p.Classes.Select( ( c, i ) => (c, i) ).First( x => x.c.Id.ToString() == classId ).i;

	[TestMethod]
	public void Pickup_FromTray_HoldsTheShipByItsMiddleAndDropsOnTheCursor()
	{
		var p = Empty();
		var cursor = new PlacementCursor( p );
		var slot = 0;
		var length = p.Classes[slot].Length;

		cursor.Pickup( slot, new Coord( 5, 5 ) );
		Assert.IsTrue( cursor.IsHolding );
		Assert.AreEqual( new Coord( 5 - (length / 2), 5 ), cursor.Origin );
		Assert.IsTrue( cursor.Check()!.Value.IsValid );

		Assert.IsTrue( cursor.Drop().IsValid );
		Assert.IsFalse( cursor.IsHolding );
		Assert.IsNotNull( p[slot] );
		Assert.AreEqual( new Coord( 5 - (length / 2), 5 ), p[slot]!.Origin );
	}

	[TestMethod]
	public void InvalidDrop_KeepsHoldingAndReportsTheReason()
	{
		var p = Empty();
		var cursor = new PlacementCursor( p );
		cursor.Pickup( 0, new Coord( 0, 0 ) );
		var r = cursor.Drop();
		Assert.AreEqual( PlacementError.OutOfBounds, r.Reason );
		Assert.IsTrue( cursor.IsHolding );
		Assert.IsNull( p[0] );
		Assert.AreEqual( "battle.place.err.bounds", PlacementMessages.TokenFor( r.Reason ) );
	}

	[TestMethod]
	public void TouchingShip_IsReportedWithThatShipsSlot()
	{
		var p = Empty( AdjacencyRule.NoContact );
		var cursor = new PlacementCursor( p );
		cursor.Pickup( 0, new Coord( 5, 4 ) );
		Assert.IsTrue( cursor.Drop().IsValid );

		cursor.Pickup( 1, new Coord( 5, 5 ) );
		var r = cursor.Check()!.Value;
		Assert.IsFalse( r.IsValid );
		Assert.IsTrue( r.Reason is PlacementError.Touches or PlacementError.Overlaps );
		Assert.AreEqual( 0, r.ConflictShip );
	}

	[TestMethod]
	public void PickingUpAPlacedShip_RemovesItUntilDroppedAndCancelRestoresIt()
	{
		var p = Empty();
		Assert.IsTrue( p.Randomize( new Schiffe.Core.Util.DeterministicRng( 3, 1 ) ) );
		var before = p[2]!;
		var cursor = new PlacementCursor( p );

		var cell = before.Cells[before.Length - 1];
		Assert.AreEqual( 2, cursor.SlotAt( cell ) );
		cursor.Pickup( 2, cell );
		Assert.IsNull( p[2], "a held ship is off the grid" );
		Assert.AreEqual( before.Origin, cursor.Origin, "grabbed by its last cell, it still sits where it was" );

		cursor.Cancel();
		Assert.IsFalse( cursor.IsHolding );
		Assert.AreEqual( before, p[2] );
	}

	[TestMethod]
	public void FocusingAPlacedShip_LeavesItOnTheGridUntilItIsLifted()
	{
		var p = Empty();
		Assert.IsTrue( p.Randomize( new Schiffe.Core.Util.DeterministicRng( 3, 1 ) ) );
		var before = p[2]!;
		var cursor = new PlacementCursor( p );

		Assert.IsTrue( cursor.Focus( 2 ) );
		cursor.PointTo( new Coord( 0, 0 ) );
		Assert.IsFalse( cursor.IsHolding );
		Assert.IsTrue( p.IsComplete, "the fleet stays complete" );
		Assert.AreEqual( before, cursor.Focused );

		cursor.Pickup( 2 );
		Assert.IsNull( cursor.FocusedSlot );
		Assert.AreEqual( before.Origin, cursor.Origin, "lifted from where it lies" );
		cursor.Cancel();
		Assert.AreEqual( before, p[2] );
	}

	[TestMethod]
	public void Focus_NeedsAPlacedShipAndEndsOnCancel()
	{
		var p = Empty();
		var cursor = new PlacementCursor( p );
		Assert.IsFalse( cursor.Focus( 0 ) );
		Assert.IsNull( cursor.FocusedSlot );

		cursor.Pickup( 0, new Coord( 5, 5 ) );
		Assert.IsTrue( cursor.Drop().IsValid );
		Assert.IsTrue( cursor.Focus( 0 ) );
		cursor.Cancel();
		Assert.IsNull( cursor.FocusedSlot );
		Assert.IsNotNull( p[0] );
	}

	[TestMethod]
	public void Rotate_PivotsAroundTheGrabbedCell()
	{
		var p = Empty();
		var cursor = new PlacementCursor( p );
		var slot = Slot( p, "carrier" );
		var length = p.Classes[slot].Length;
		cursor.Pickup( slot, new Coord( 5, 5 ) );
		cursor.Rotate();
		Assert.AreEqual( Orientation.Vertical, cursor.Orientation );
		Assert.AreEqual( new Coord( 5, 5 - (length / 2) ), cursor.Origin );
		Assert.IsTrue( cursor.Candidate!.Covers( new Coord( 5, 5 ) ) );
	}

	[TestMethod]
	public void KeyboardNudge_StaysOnTheGridAndCycleWraps()
	{
		var p = Empty();
		var cursor = new PlacementCursor( p );
		cursor.Cycle( 1 );
		Assert.AreEqual( 0, cursor.Selected );
		cursor.Cycle( -1 );
		Assert.AreEqual( p.Count - 1, cursor.Selected );
		cursor.Cycle( 1 );
		Assert.AreEqual( 0, cursor.Selected );

		for ( var i = 0; i < 40; i++ )
		{
			cursor.Nudge( -1, -1 );
		}

		Assert.AreEqual( new Coord( 0, 0 ), cursor.Anchor );
	}

	[TestMethod]
	public void CyclingAwayFromAPlacedShip_PutsItBack()
	{
		var p = Empty();
		Assert.IsTrue( p.Randomize( new Schiffe.Core.Util.DeterministicRng( 9, 1 ) ) );
		var first = p[0]!;
		var cursor = new PlacementCursor( p );
		cursor.Cycle( 1 );
		Assert.IsNull( p[0] );
		cursor.Cycle( 1 );
		Assert.AreEqual( first, p[0] );
		Assert.IsNull( p[1] );
	}

	[TestMethod]
	public void TargetAim_JumpsOverShotCellsAndStopsAtTheEdge()
	{
		var board = new TargetBoard( MapPresets.OpenSea, RuleSetPresets.Classic() );
		board.Apply( new Coord( 3, 2 ), ShotResult.Miss );
		board.Apply( new Coord( 4, 2 ), ShotResult.Miss );
		Assert.AreEqual( new Coord( 5, 2 ), TargetAim.Step( board, new Coord( 2, 2 ), 1, 0 ) );
		Assert.AreEqual( new Coord( 0, 0 ), TargetAim.Step( board, new Coord( 0, 0 ), -1, 0 ) );
		Assert.AreEqual( new Coord( 0, 1 ), TargetAim.Step( board, new Coord( 0, 0 ), 0, 1 ) );
	}

	[TestMethod]
	public void BattleFeed_TracksPresentedShotsAndAfloat()
	{
		var feed = new BattleFeed( 5 );
		var cls = new ShipClassId( "cruiser" );
		feed.Add( new ShotResolved( 0, 1, new Coord( 2, 2 ), ShotResult.Miss, 5 ) );
		feed.Add( new ShotResolved( 0, 1, new Coord( 3, 2 ), ShotResult.Sunk( cls ), 4 ) );
		feed.Add( new ShotResolved( 1, 0, new Coord( 0, 0 ), ShotResult.Hit, 5 ) );

		Assert.AreEqual( 3, feed.Entries.Count );
		Assert.AreEqual( 3, feed.Version );
		Assert.AreEqual( 4, feed.Afloat( 1 ) );
		Assert.AreEqual( 5, feed.Afloat( 0 ) );
		CollectionAssert.AreEqual( new[] { cls }, feed.SunkClasses( 1 ).ToArray() );
		Assert.AreEqual( cls, feed.Entries[1].SunkClass );
		Assert.AreEqual( 0, feed.SunkClasses( 0 ).Count );
	}
}
