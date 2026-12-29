using System.Threading.Tasks;
using Editor.Mcp;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Presentation;

namespace Schiffe.Game;

/// <summary>
/// Project MCP tool for the ship art review (M6, <c>tools/ship-renders.sh</c>): replaces the own fleet by a chosen set of ships in
/// the running battle scene, optionally damaged, and frames a free camera on them. Developer tooling only; it never runs in a match.
/// </summary>
[McpToolset( "schiffe_ships", "Fogbound Fleet ship art review: showcase frames" )]
public static class ShipShowcaseTool
{
	/// <summary>
	/// Shows ships in the own zone and puts the camera at <paramref name="camera"/> looking at <paramref name="target"/> (offsets in cells from
	/// the zone centre; z in world units). Needs play mode in scenes/hunting ships in the fog.scene (and <c>review_scene</c> first for a settled sea).
	/// </summary>
	/// <param name="ships">Empty keeps the current fleet (only the camera moves). Otherwise a comma list of <c>class:column:row:hits</c>, horizontal ships (bow to the right), e.g. <c>carrier:1:1:0,battleship:1:3:2</c>.</param>
	/// <param name="livery">nordmark, suedwacht, rust or forest, optionally with a camouflage: +splinter, +dazzle or +patches.</param>
	/// <param name="camera">right,forward,height of the camera: right and forward in cells from the own zone's centre (forward = away from the tactical camera), height in metres.</param>
	/// <param name="target">right,forward,height of the look-at point, same units.</param>
	/// <param name="orbit">Optional "metres,azimuth,elevation" around <paramref name="target"/> instead of <paramref name="camera"/>; target "auto,h" aims at the middle of the ships, h metres up, "damaged" at the most damaged ship afloat.</param>
	/// <param name="damage">Comma list of <c>class:hits</c> that adds that many hits to the ships already shown (review frames only: the grid marks are not touched).</param>
	/// <param name="hideUi">Hides the HUD for the shot.</param>
	/// <param name="hideGrid">Hides the grids, markers and fires so only ships and sea are in the picture.</param>
	/// <param name="fov">Field of view in degrees.</param>
	/// <param name="sink">Class id of a ship to show sunk, or empty.</param>
	[McpTool( "ship_showcase" )]
	public static async Task<object> Showcase( string ships = "", string livery = "nordmark", string camera = "0,-6,12", string target = "0,0,0",
		float fov = 40f, string sink = "", bool hideUi = true, bool hideGrid = true, string orbit = "", string damage = "" )
	{
		var scene = Sandbox.Game.ActiveScene;
		var view = scene?.GetAllComponents<BattlefieldView>().FirstOrDefault();
		if ( !Sandbox.Game.IsPlaying || view?.OwnZone is null )
		{
			throw new Exception( "Not in play mode with a battle. Open scenes/hunting ships in the fog.scene, play_start, then review_scene." );
		}

		foreach ( var extra in damage.Split( ',', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var f = extra.Split( ':' );
			var ship = view.OwnShips.FirstOrDefault( sh => sh.Placement.ClassId.Value == f[0] && !sh.IsSunk );
			for ( var h = 0; ship is not null && h < int.Parse( f[1] ); h++ )
			{
				ship.MarkHit( ship.Placement.Cells[(h * 3 + 1) % ship.Placement.Cells.Count] );
			}
		}

		foreach ( var rig in scene.GetAllComponents<TacticalCamera>() )
		{
			rig.Enabled = false;
		}

		foreach ( var panel in scene.GetAllComponents<ScreenPanel>() )
		{
			panel.Enabled = !hideUi;
		}

		view.OwnLivery = ShipLivery.ById( livery );
		view.OwnPaint = null; // the whole fleet in this livery
		var placements = new List<(ShipPlacement P, int Hits)>();
		foreach ( var part in ships.Split( ',', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var f = part.Split( ':' );
			var cls = f[0];
			var len = cls switch { "carrier" => 5, "battleship" or "battlecruiser" => 4, "destroyer" => 2, _ => 3 };
			placements.Add( (new ShipPlacement( new ShipClassId( cls ), new Coord( int.Parse( f[1] ), int.Parse( f[2] ) ), Orientation.Horizontal, len ), f.Length > 3 ? int.Parse( f[3] ) : 0) );
		}

		if ( placements.Count > 0 )
		{
			view.ShowOwnFleet( placements.Select( p => p.P ).ToList() );
		}

		for ( var i = 0; i < placements.Count; i++ )
		{
			var ship = view.OwnShips[i];
			for ( var h = 0; h < placements[i].Hits; h++ )
			{
				ship.MarkHit( placements[i].P.Cells[(h * 3 + 1) % placements[i].P.Cells.Count] );
			}

			if ( placements[i].P.ClassId.Value == sink )
			{
				ship.SetSunk( instant: true );
			}
		}

		if ( hideGrid )
		{
			foreach ( var c in scene.GetAllComponents<FloatGrid>() )
			{
				c.Destroy(); // clears its bead and label instances
			}

			foreach ( var c in scene.GetAllComponents<FireMarker>() )
			{
				c.GameObject.Enabled = false;
			}

			foreach ( var c in scene.GetAllComponents<BuoyMarker>() )
			{
				c.GameObject.Enabled = false;
			}

			foreach ( var c in scene.GetAllComponents<GridOverlay>() )
			{
				if ( c.Components.Get<WaterOverlay>() is { } overlay )
				{
					overlay.Enabled = false;
				}
			}
		}

		Vector3 Pt( string s )
		{
			var v = s.Split( ',' ).Select( float.Parse ).ToArray();
			var zone = view.OwnZone;
			return zone.WorldPosition + new Vector3( v[1] * view.CellSize, -v[0] * view.CellSize, v[2] * 40f );
		}

		Vector3 at;
		Vector3 from;
		if ( orbit.Length > 0 )
		{
			// orbit = "distance in metres, azimuth, elevation" around the target ("auto" = the middle of the ships): azimuth 0 looks the way the
			// tactical camera does (+X), 180 looks back at it with the sun behind the camera.
			var o = orbit.Split( ',' ).Select( float.Parse ).ToArray();
			var worst = view.OwnShips.Where( sh => !sh.IsSunk ).OrderByDescending( sh => sh.DamagedCells ).FirstOrDefault();
			at = target == "damaged" && worst is not null
				? worst.WorldPosition
				: target.StartsWith( "auto" ) && view.OwnShips.Count > 0
				? view.OwnShips.Aggregate( Vector3.Zero, ( a, sh ) => a + sh.WorldPosition ) / view.OwnShips.Count + new Vector3( 0, 0, float.Parse( target.Split( ',' ).ElementAtOrDefault( 1 ) ?? "0" ) * 40f )
				: Pt( target );
			var el = o[2] * MathF.PI / 180f;
			from = at + (Rotation.FromYaw( o[1] ) * new Vector3( -MathF.Cos( el ), 0, MathF.Sin( el ) ) * o[0] * 40f);
		}
		else
		{
			from = Pt( camera );
			at = Pt( target );
		}

		var cam = scene.Camera;
		cam.WorldPosition = from;
		cam.WorldRotation = Rotation.LookAt( at - from, Vector3.Up );
		cam.FieldOfView = fov;
		await GameTask.DelayRealtimeSeconds( 2.5f );
		return new { Ships = view.OwnShips.Select( s => new { s.Placement.ClassId, s.Triangles, s.DamagedCells } ).ToArray() };
	}
}
