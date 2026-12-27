using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;
using Schiffe.Core.Settings;
using Schiffe.Presentation;

namespace Schiffe.Core.Tests;

[TestClass]
public class FogFieldTests
{
	private static TargetBoard Board( params Coord[] land ) => new( new GridShape( 4, 3, land ), RuleSetPresets.Classic() );

	[TestMethod]
	public void StartsFullyFogged()
	{
		var f = new FogField( 4, 3 );
		Assert.AreEqual( 1f, f.Level( 2, 1 ) );
		Assert.IsTrue( f.IsSettled );
	}

	[TestMethod]
	public void SyncThinsShotCellsAndKeepsLandFogged()
	{
		var board = Board( new Coord( 0, 0 ) );
		board.Apply( new Coord( 1, 1 ), ShotResult.Miss );
		var f = new FogField( 4, 3 );
		f.SyncFrom( board, snap: true );
		Assert.AreEqual( 1f, f.Level( 0, 0 ), "the banks roll over the islands" );
		Assert.AreEqual( FogField.KnownLevel, f.Level( 1, 1 ), "shot cell keeps a thin veil" );
		Assert.AreEqual( 1f, f.Level( 2, 2 ), "unknown cell stays fogged" );
		Assert.IsTrue( f.IsSettled );
	}

	[TestMethod]
	public void SyncWithoutSnapDissolvesInsteadOfJumping()
	{
		var board = Board();
		board.Apply( new Coord( 1, 1 ), ShotResult.Miss );
		var f = new FogField( 4, 3 );
		f.SyncFrom( board, snap: false );
		Assert.AreEqual( 1f, f.Level( 1, 1 ) );
		Assert.IsFalse( f.IsSettled );
	}

	[TestMethod]
	public void HitThinsOnlyItsOwnCellAsItClears()
	{
		var f = new FogField( 5, 5 );
		f.MarkHit( new Coord( 2, 2 ) );
		Assert.AreEqual( 0f, f.Relief( 2, 2 ), "nothing yet: the cell has not started to thin" );
		f.Advance( 0.9f, 0.9f );
		Assert.AreEqual( FogField.ReliefStrength, f.Relief( 2, 2 ), 0.001f, "the hit cell" );
		Assert.AreEqual( 0f, f.Relief( 1, 2 ), "a neighbour that was never shot keeps its fog" );
		Assert.AreEqual( 0f, f.Relief( 3, 3 ), "diagonal neighbour too" );
	}

	[TestMethod]
	public void MissAndUnknownCellsGetNoRelief()
	{
		var board = Board();
		board.Apply( new Coord( 1, 1 ), ShotResult.Miss );
		var f = new FogField( 4, 3 );
		f.SyncFrom( board, snap: true );
		Assert.AreEqual( 0f, f.Relief( 1, 1 ) );
		Assert.AreEqual( 0f, f.Relief( 2, 1 ) );
	}

	[TestMethod]
	public void SyncedHitGivesRelief()
	{
		var board = Board();
		board.Apply( new Coord( 1, 1 ), ShotResult.Hit );
		var f = new FogField( 4, 3 );
		f.SyncFrom( board, snap: true );
		Assert.AreEqual( FogField.ReliefStrength, f.Relief( 1, 1 ), 0.001f );
		Assert.AreEqual( 0f, f.Relief( 2, 1 ) );
	}

	[TestMethod]
	public void ClearedCellDissolvesOverTheGivenTime()
	{
		var f = new FogField( 4, 3 );
		f.ClearCell( new Coord( 1, 1 ) );
		Assert.IsTrue( f.Advance( 0.225f, 0.9f ) );
		Assert.AreEqual( 0.75f, f.Level( 1, 1 ), 0.001f );
		Assert.AreEqual( 1f, f.Level( 0, 0 ), "other cells keep their fog" );
		Assert.IsTrue( f.Advance( 0.3f, 0.9f ) );
		Assert.AreEqual( FogField.KnownLevel, f.Level( 1, 1 ), "a shot thins the fog, it does not lift it" );
		Assert.IsFalse( f.Advance( 0.1f, 0.9f ), "nothing left to animate" );
		Assert.IsTrue( f.IsSettled );
	}

	[TestMethod]
	public void ClearAllDissolvesEveryCell()
	{
		var f = new FogField( 4, 3 );
		f.ClearAll();
		f.Advance( 5f, 0.9f );
		for ( var y = 0; y < 3; y++ )
		{
			for ( var x = 0; x < 4; x++ )
			{
				Assert.AreEqual( 0f, f.Level( x, y ) );
			}
		}
	}

	[TestMethod]
	public void CellsOutsideTheGridReportTheNearestBorderCell()
	{
		var f = new FogField( 4, 3 );
		f.ClearCell( new Coord( 0, 0 ) );
		f.Advance( 5f, 0.9f );
		Assert.AreEqual( FogField.KnownLevel, f.Level( -3, -2 ) );
		Assert.AreEqual( 1f, f.Level( 9, 9 ) );
		f.ClearCell( new Coord( 99, 99 ) ); // ignored, no exception
	}
}

[TestClass]
public class BattlefieldLayoutTests
{
	[TestMethod]
	public void SideBySidePutsTheOwnZoneLeftAndTheEnemyRight()
	{
		var z = BattlefieldLayouts.ZoneCentres( BattlefieldLayout.SideBySide, 16000f, 4800f );
		Assert.AreEqual( 0f, z.OwnX );
		Assert.AreEqual( 10400f, z.OwnY ); // +Y is the camera's left
		Assert.AreEqual( 0f, z.EnemyX );
		Assert.AreEqual( -10400f, z.EnemyY );
	}

	[TestMethod]
	public void StackedPutsTheEnemyZoneBeyondTheOwnOne()
	{
		var z = BattlefieldLayouts.ZoneCentres( BattlefieldLayout.Stacked, 16000f, 4800f );
		Assert.AreEqual( -10400f, z.OwnX );
		Assert.AreEqual( 10400f, z.EnemyX ); // +X points away from the camera
		Assert.AreEqual( 0f, z.OwnY );
		Assert.AreEqual( 0f, z.EnemyY );
	}

	[TestMethod]
	public void BothLayoutsKeepTheSameDistanceBetweenTheZones()
	{
		foreach ( var l in new[] { BattlefieldLayout.SideBySide, BattlefieldLayout.Stacked } )
		{
			var z = BattlefieldLayouts.ZoneCentres( l, 16000f, 4800f );
			var d = MathF.Sqrt( MathF.Pow( z.OwnX - z.EnemyX, 2 ) + MathF.Pow( z.OwnY - z.EnemyY, 2 ) );
			Assert.AreEqual( 20800f, d, 0.01f, l.ToString() );
		}
	}
}

[TestClass]
public class CameraRigTests
{
	[TestMethod]
	public void OrbitStaysWithinItsLimits()
	{
		var o = new CameraOrbit();
		Assert.IsTrue( o.IsDefault );
		o.Drag( -100000f, 100000f );
		Assert.AreEqual( CameraOrbit.MaxYaw, o.Yaw );
		Assert.AreEqual( CameraOrbit.MaxPitch, o.Pitch );
		o.Drag( 200000f, -200000f );
		Assert.AreEqual( -CameraOrbit.MaxYaw, o.Yaw );
		Assert.AreEqual( CameraOrbit.MinPitch, o.Pitch );
	}

	[TestMethod]
	public void ZoomIsLimitedAndWheelUpZoomsIn()
	{
		var o = new CameraOrbit();
		o.Wheel( 1f );
		Assert.IsTrue( o.Zoom < 1f );
		for ( var i = 0; i < 100; i++ )
		{
			o.Wheel( 1f );
		}

		Assert.AreEqual( CameraOrbit.MinZoom, o.Zoom );
		for ( var i = 0; i < 200; i++ )
		{
			o.Wheel( -1f );
		}

		Assert.AreEqual( CameraOrbit.MaxZoom, o.Zoom );
	}

	[TestMethod]
	public void ZoomedInTheViewReachesTheBorderOfTheFramedArea()
	{
		var o = new CameraOrbit();
		for ( var i = 0; i < 100; i++ )
		{
			o.Wheel( 1f, 9f, -8f, 10f, 8f );
		}

		Assert.AreEqual( CameraOrbit.MinZoom, o.Zoom );
		Assert.AreEqual( 9f, o.PanX, 1f );
		Assert.AreEqual( -8f, o.PanY, 1f );
	}

	[TestMethod]
	public void TheViewMovesOnlyWhenZoomedInAndStaysInTheFramedArea()
	{
		var o = new CameraOrbit();
		o.Move( 5f, 5f, 10f, 8f );
		Assert.IsTrue( o.IsDefault, "no room at the preset's own view" );
		o.Wheel( 10f );
		o.Move( 5f, -3f, 10f, 8f );
		Assert.AreEqual( 5f, o.PanX, 0.001f );
		Assert.AreEqual( -3f, o.PanY, 0.001f );
		o.Move( 100f, -100f, 10f, 8f );
		Assert.AreEqual( 10f, o.PanX, 0.001f );
		Assert.AreEqual( -8f, o.PanY, 0.001f );
	}

	[TestMethod]
	public void TheMousePushesOnlyAtTheEdgesOfTheScreen()
	{
		Assert.AreEqual( (0f, 0f), CameraOrbit.EdgePush( 500f, 400f, 1000f, 800f, 20f ) );
		Assert.AreEqual( (1f, 0f), CameraOrbit.EdgePush( 999f, 400f, 1000f, 800f, 20f ) );
		Assert.AreEqual( (-1f, 1f), CameraOrbit.EdgePush( 0f, 0f, 1000f, 800f, 20f ) );
		Assert.AreEqual( (0f, -1f), CameraOrbit.EdgePush( 500f, 800f, 1000f, 800f, 20f ) );
		Assert.AreEqual( (0f, 0f), CameraOrbit.EdgePush( -5f, 400f, 1000f, 800f, 20f ), "outside the window" );
	}

	[TestMethod]
	public void ResetReturnsToThePreset()
	{
		var o = new CameraOrbit();
		o.Drag( 40f, 40f );
		o.Wheel( 3f );
		Assert.IsFalse( o.IsDefault );
		o.Reset();
		Assert.IsTrue( o.IsDefault );
	}

	[TestMethod]
	public void ShotsAreWatchedInTheOverviewUntilThePlayersTurnHasSettled()
	{
		var c = new TurnCamera();
		Assert.AreEqual( CameraPreset.EnemyZone, c.Update( 0.1f, playerTurn: true, presenting: false ) );

		// The player fires: the volley is shown in the overview, and it stays out through the opponent's turn.
		Assert.AreEqual( CameraPreset.Overview, c.Update( 0.1f, playerTurn: false, presenting: true ) );
		Assert.AreEqual( CameraPreset.Overview, c.Update( 5f, playerTurn: false, presenting: false ) );
		Assert.AreEqual( CameraPreset.Overview, c.Update( 0.1f, playerTurn: true, presenting: true ) );

		// The player's turn again, everything shown: the overview holds for the delay, then the aiming view returns.
		Assert.AreEqual( CameraPreset.Overview, c.Update( TurnCamera.ReturnDelay * 0.6f, playerTurn: true, presenting: false ) );
		Assert.AreEqual( CameraPreset.EnemyZone, c.Update( TurnCamera.ReturnDelay * 0.6f, playerTurn: true, presenting: false ) );
		Assert.AreEqual( CameraPreset.EnemyZone, c.Update( 0.1f, playerTurn: true, presenting: false ) );
	}

	[TestMethod]
	public void AnExtraShotAlsoWaitsBeforeReturningAndANewBattleStartsAiming()
	{
		var c = new TurnCamera();
		c.Update( 0.1f, playerTurn: true, presenting: true ); // a hit grants another shot: the turn never left the player
		Assert.AreEqual( CameraPreset.Overview, c.Update( TurnCamera.ReturnDelay * 0.5f, playerTurn: true, presenting: false ) );

		c.Reset();
		Assert.AreEqual( CameraPreset.EnemyZone, c.Update( 0.1f, playerTurn: true, presenting: false ) );
	}

	[TestMethod]
	public void ALockedFramingHoldsThroughTheTurnsAndARematch()
	{
		var c = new TurnCamera();
		Assert.AreEqual( CameraPreset.EnemyZone, c.AimPreset );

		c.ToggleLock( CameraPreset.Overview );
		Assert.AreEqual( CameraPreset.Overview, c.AimPreset, "the player aims in the locked view" );
		Assert.AreEqual( CameraPreset.Overview, c.Update( 5f, playerTurn: true, presenting: false ) );
		c.Reset();
		Assert.AreEqual( CameraPreset.Overview, c.Update( 5f, playerTurn: true, presenting: false ) );

		c.ToggleLock( CameraPreset.Overview );
		Assert.IsNull( c.Locked );
		Assert.AreEqual( CameraPreset.EnemyZone, c.Update( 0.1f, playerTurn: true, presenting: false ) );

		c.ToggleLock( CameraPreset.EnemyZone );
		Assert.AreEqual( CameraPreset.EnemyZone, c.Update( 0.1f, playerTurn: false, presenting: true ) );
	}

	[TestMethod]
	public void UnlockingJoinsTheTurnWhereItIs()
	{
		var c = new TurnCamera();
		c.ToggleLock( CameraPreset.EnemyZone );
		c.Update( 0.1f, playerTurn: false, presenting: true );
		c.ToggleLock( CameraPreset.EnemyZone );
		Assert.AreEqual( CameraPreset.Overview, c.Update( 0.1f, playerTurn: true, presenting: false ), "the last shot is still being held" );
	}

	[TestMethod]
	public void ReduceMotionSilencesDriftAndShake()
	{
		var m = new CameraMotion { ReduceMotion = true };
		m.Shake( 1f );
		Assert.AreEqual( 0f, m.Trauma );
		Assert.AreEqual( 0f, m.DriftYaw( 3.3f ) );
		Assert.AreEqual( 0f, m.DriftPitch( 3.3f ) );
		Assert.AreEqual( (0f, 0f, 0f), m.ShakeOffset( 1.2f ) );
	}

	[TestMethod]
	public void ShakeDecaysAndDriftIsSmall()
	{
		var m = new CameraMotion();
		m.Shake( 0.6f );
		m.Shake( 0.9f );
		Assert.AreEqual( 1f, m.Trauma, "trauma is capped" );
		Assert.AreNotEqual( (0f, 0f, 0f), m.ShakeOffset( 0.37f ) );
		m.Update( 10f );
		Assert.AreEqual( 0f, m.Trauma );
		Assert.AreEqual( (0f, 0f, 0f), m.ShakeOffset( 0.37f ) );
		for ( var t = 0f; t < 60f; t += 0.5f )
		{
			Assert.IsTrue( MathF.Abs( m.DriftYaw( t ) ) <= 1f );
		}
	}
}
