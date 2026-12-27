using System.Threading.Tasks;
using Schiffe.Core.Grid;
using Schiffe.Data;

namespace Schiffe.Presentation;

/// <summary>
/// The islands of one zone (M6, replaces the M3 greybox behind the same entry point): a procedural height field over the map's land
/// cells (<see cref="IslandShape"/>), meshed per material (sand beach, grass, rock, cliff), with vegetation clumps (trees, bushes,
/// palms on the atoll), a shallows-and-surf sheet around the shore (<see cref="ShallowsSheet"/>), a proper lighthouse on the
/// largest island of Archipelago and gulls circling the rocks (<see cref="IslandGulls"/>). Lit by the scene's sun and sky with plain
/// materials, so every time of day and weather grades it. Everything stays inside the land cells' footprint (PoC F6) and low
/// (rock ≤ 0.2 cell, trees ≤ 0.17 more), so the grid and its labels stay readable; only the slim lighthouse stands tall.
/// ADR-0022 records the technique. Presentation only.
/// </summary>
public sealed class IslandField : Component
{
	private const int PerCell = 16; // height-field vertices per cell edge
	private const int PlantStep = PerCell / 8; // plants are scattered on a coarser lattice of 8 per cell

	// The underwater slope is meshed down to here (deep troughs near the shore uncover it; below, the flat sea floor is never seen).
	private const float SeabedCut = -280f;

	private static readonly Color[] Sand = { new( 0.80f, 0.72f, 0.52f ), new( 0.74f, 0.66f, 0.47f ) };
	private static readonly Color[] ReefSand = { new( 0.95f, 0.88f, 0.68f ), new( 0.90f, 0.83f, 0.62f ) };
	private static readonly Color[] Rock = { new( 0.46f, 0.42f, 0.38f ), new( 0.40f, 0.37f, 0.34f ) };
	private static readonly Color[] ReefRock = { new( 0.64f, 0.58f, 0.46f ), new( 0.58f, 0.52f, 0.42f ) };
	private static readonly Color Cliff = new( 0.29f, 0.27f, 0.25f );
	private static readonly Color HighRock = new( 0.56f, 0.53f, 0.49f );
	private static readonly Color[] Heath = { new( 0.43f, 0.41f, 0.25f ), new( 0.38f, 0.35f, 0.22f ) };
	private static readonly Color Seabed = new( 0.42f, 0.44f, 0.36f );
	private static readonly Color[] Grass = { new( 0.27f, 0.40f, 0.17f ), new( 0.21f, 0.34f, 0.14f ) };
	private static readonly Color[] Crown = { new( 0.15f, 0.30f, 0.12f ), new( 0.20f, 0.36f, 0.14f ), new( 0.12f, 0.25f, 0.11f ) };
	private static readonly Color Trunk = new( 0.32f, 0.23f, 0.15f );
	private static readonly Color Frond = new( 0.22f, 0.45f, 0.18f );
	private static readonly Color Scrub = new( 0.28f, 0.50f, 0.15f );
	private static readonly Color[] Jungle = { new( 0.24f, 0.42f, 0.14f ), new( 0.19f, 0.35f, 0.12f ) };
	private static readonly Color[] TropicCrown = { new( 0.16f, 0.38f, 0.12f ), new( 0.22f, 0.44f, 0.13f ), new( 0.13f, 0.32f, 0.12f ) };
	private static readonly Color Leaf = new( 0.30f, 0.56f, 0.17f );
	private static readonly Color[] Snow = { new( 1f, 1f, 1f ), new( 0.93f, 0.97f, 1f ) };
	private static readonly Color[] IceWall = { new( 0.34f, 0.68f, 0.88f ), new( 0.10f, 0.40f, 0.64f ) };
	private static readonly Color IceDeep = new( 0.12f, 0.46f, 0.58f );
	private static readonly Color Thatch = new( 0.66f, 0.54f, 0.32f );

	private ZoneFrame _zone;
	private int _zoneRows;
	private int _zoneColumns;
	private IslandShape _shape;
	private Vector3 _origin;
	private Vector3 _dCol;
	private Vector3 _dRow;
	private float _cs;
	private bool _reef;
	private bool _ice;

	/// <summary>Land cells built.</summary>
	public int LandCells { get; private set; }

	/// <summary>Connected islands found.</summary>
	public int Islands { get; private set; }

	/// <summary>Look of the land cells (rocks, reef or ice), for the surf sound of the map.</summary>
	public IslandStyle Style { get; private set; }

	/// <summary>True if a landmark was placed.</summary>
	public bool HasLandmark { get; private set; }

	/// <summary>Cell the landmark stands on.</summary>
	public Coord? LandmarkCell { get; private set; }

	/// <summary>Highest point of the island art (world units above the water), for the occlusion check.</summary>
	public float MaxHeight { get; private set; }

	/// <summary>Highest point of the rock and vegetation without the lighthouse (world units), for the occlusion check.</summary>
	public float MaxTerrainHeight { get; private set; }

	/// <summary>Terrain triangles meshed.</summary>
	public int Triangles { get; private set; }

	/// <summary>Trees, bushes, palms and grass tufts placed.</summary>
	public int Plants { get; private set; }

	/// <summary>Rocks placed (cliff faces, the foot of the cliffs, summits, scree, beach boulders).</summary>
	public int Rocks { get; private set; }

	/// <summary>Huts, boats and driftwood placed.</summary>
	public int Details { get; private set; }

	/// <summary>Renderers (draw calls) of the terrain, vegetation and lighthouse.</summary>
	public int Renderers { get; private set; }

	/// <summary>Gulls circling (none over the reef).</summary>
	public int GullCount { get; private set; }

	/// <summary>Ground height in the middle of a land cell, in world units above the water.</summary>
	public float HeightAt( Coord cell ) => _shape.Height( cell.X + 0.5f, cell.Y + 0.5f, _cs );

	/// <summary>
	/// Where something built on <paramref name="cell"/> stands (world): in its middle, or beside the lighthouse, toward the rest of the island.
	/// </summary>
	public Vector3 StandAt( Coord cell )
	{
		var col = cell.X + 0.5f;
		var row = cell.Y + 0.5f;
		if ( _towers.Contains( cell ) )
		{
			const float Beside = 0.38f;
			var island = _clusters.First( k => k.Contains( cell ) );
			var (dx, dy) = new[] { (0, 1), (1, 0), (-1, 0), (0, -1) }.OrderByDescending( d => island.Contains( cell.Offset( d.Item1, d.Item2 ) ) ).First();
			col += dx * Beside;
			row += dy * Beside;
		}

		return WorldPosition + ToLocal( col, row, _shape.Height( col, row, _cs ) );
	}

	/// <summary>Takes away the trees, huts and rocks within these places (world centre and radius) and puts back all others.</summary>
	public void Clear( IEnumerable<(Vector3 Centre, float Radius)> clearings )
		=> _props?.Clear( clearings.Select( c => (c.Centre - WorldPosition, c.Radius) ).ToList() );

	/// <summary>Builds the islands of <paramref name="zone"/> under a new child of <paramref name="parent"/>.</summary>
	public static IslandField Build( GameObject parent, ZoneFrame zone, GridShape grid, IslandStyle style, IslandLandmark landmark )
	{
		var field = Create( parent, zone );
		if ( field.Prepare( zone, grid, style, landmark ) )
		{
			field.Finish( field.Compute( grid, landmark ) );
		}

		return field;
	}

	/// <summary>
	/// As <see cref="Build"/>, but the terrain is computed on a worker thread (about 0.3 s), so no frame waits for it: the islands
	/// appear when the task is done. Returns null if the field was destroyed meanwhile.
	/// </summary>
	public static async Task<IslandField> BuildAsync( GameObject parent, ZoneFrame zone, GridShape grid, IslandStyle style, IslandLandmark landmark )
	{
		var field = Create( parent, zone );
		if ( !field.Prepare( zone, grid, style, landmark ) )
		{
			return field;
		}

		var land = await GameTask.RunInThreadAsync( () => field.Compute( grid, landmark ) );
		await GameTask.MainThread();
		if ( !field.IsValid() || !zone.IsValid() )
		{
			return null;
		}

		field.Finish( land );
		return field;
	}

	private static IslandField Create( GameObject parent, ZoneFrame zone )
	{
		var go = new GameObject( true, "Islands" ) { Parent = parent };
		go.WorldPosition = zone.WorldPosition;
		return go.AddComponent<IslandField>();
	}

	/// <summary>What <see cref="Compute"/> hands to <see cref="Finish"/>.</summary>
	private sealed class Land
	{
		public IslandMeshBuilder Mesh { get; } = new();
		public float[] Ground { get; set; }
		public int GroundWidth { get; set; }
		public int GroundHeight { get; set; }
		public Vector3 GroundOrigin { get; set; }
		public Vector3 Lamp { get; set; }
		public Vector3 BeaconLamp { get; set; }
		public byte[] Shallows { get; set; }
	}

	private List<List<Coord>> _clusters;
	private IslandProps _props;

	/// <summary>Reads the zone's frame and finds the islands. False if the map has no land (Open Sea).</summary>
	private bool Prepare( ZoneFrame zone, GridShape grid, IslandStyle style, IslandLandmark landmark )
	{
		_zone = zone;
		_zoneRows = zone.Rows;
		_zoneColumns = zone.Columns;
		_cs = zone.CellSize;
		Style = style;
		_reef = style == IslandStyle.Reef;
		_ice = style == IslandStyle.Ice;
		_shape = new IslandShape( grid, _reef, (grid.Width * 31) + grid.Height, _ice );
		var clusters = _clusters = _shape.Clusters();
		Islands = clusters.Count;
		LandCells = clusters.Sum( c => c.Count );
		if ( LandCells == 0 )
		{
			return false; // Open Sea: nothing to build
		}

		var origin = zone.CellCentre( new Coord( 0, 0 ) ) - zone.WorldPosition;
		_dCol = zone.CellCentre( new Coord( 1, 0 ) ) - zone.CellCentre( new Coord( 0, 0 ) );
		_dRow = zone.CellCentre( new Coord( 0, 1 ) ) - zone.CellCentre( new Coord( 0, 0 ) );
		_origin = origin - (_dCol * 0.5f) - (_dRow * 0.5f); // world-local position of cell-space (0, 0)

		if ( landmark == IslandLandmark.Lighthouse )
		{
			LandmarkIsland = clusters.IndexOf( clusters.OrderByDescending( k => k.Count ).First() );
			_towers.Add( clusters[LandmarkIsland].OrderBy( k => k.Y ).ThenBy( k => k.X ).First() ); // no house beside the lighthouse
			if ( _reef && clusters.Count > 1 )
			{
				// Across the lagoon, a harbour light answers the lighthouse: on the motu farthest from it.
				var tower = clusters[LandmarkIsland].OrderBy( k => k.Y ).ThenBy( k => k.X ).First();
				float Far( Coord c ) => ((c.X - tower.X) * (c.X - tower.X)) + ((c.Y - tower.Y) * (c.Y - tower.Y));
				BeaconIsland = Enumerable.Range( 0, clusters.Count ).Where( k => k != LandmarkIsland ).OrderByDescending( k => clusters[k].Max( Far ) ).First();
				BeaconCell = clusters[BeaconIsland].OrderByDescending( Far ).First();
				_towers.Add( BeaconCell.Value );
			}
		}

		return true;
	}

	/// <summary>The slow part: terrain, props and shallows as plain data. Runs on a worker thread, so it must not touch engine objects.</summary>
	private Land Compute( GridShape grid, IslandLandmark landmark )
	{
		var land = new Land();
		var mesh = land.Mesh;
		Terrain( land, grid );
		if ( landmark == IslandLandmark.Lighthouse )
		{
			// On the largest island, at its far edge (smallest row): a slim tower hides the least of the grid behind it.
			var biggest = _clusters.OrderByDescending( k => k.Count ).First();
			var cell = biggest.OrderBy( k => k.Y ).ThenBy( k => k.X ).First();
			land.Lamp = Lighthouse( mesh, cell );
			LandmarkCell = cell;
			HasLandmark = true;
		}

		if ( BeaconCell is { } bc )
		{
			var bcol = bc.X + 0.5f;
			var brow = bc.Y + 0.5f;
			land.BeaconLamp = LighthouseModel.Beacon( mesh, ToLocal( bcol, brow, _shape.Height( bcol, brow, _cs ) ), _cs );
			MaxHeight = MathF.Max( MaxHeight, land.BeaconLamp.z + (_cs * 0.05f) );
		}

		land.Shallows = ShallowsSheet.Pixels( _zoneRows, _zoneColumns, _shape, _reef );
		return land;
	}

	/// <summary>Creates the renderers, textures and effects from the computed land (main thread).</summary>
	private void Finish( Land land )
	{
		// The ocean shader reads the ground under the water for the surf (ShoreFoam).
		GameObject.AddComponent<ShoreFoam>().Setup( land.Ground, land.GroundWidth, land.GroundHeight, land.GroundOrigin, _dCol / PerCell, _dRow / PerCell );
		Renderers = land.Mesh.Build( GameObject, "Land" ).Count;
		Triangles = land.Mesh.TriangleCount;
		_props = land.Mesh.Props;
		if ( HasLandmark )
		{
			LighthouseModel.AddLantern( GameObject, land.Lamp, _cs );
		}

		if ( BeaconCell is not null )
		{
			LighthouseModel.AddLantern( GameObject, land.BeaconLamp, _cs, 0.55f );
		}

		var sheet = GameObject.AddComponent<ShallowsSheet>();
		sheet.Setup( _zone, land.Shallows );

		if ( !_reef )
		{
			var gulls = GameObject.AddComponent<IslandGulls>();
			GullCount = gulls.Setup( this, _clusters, ToLocal, _cs, _ice ? 7 : 4, _ice ? 3 : 2 );
		}
	}

	/// <summary>Local position (relative to the zone centre) of a cell-space point at a height.</summary>
	private Vector3 ToLocal( float col, float row, float z ) => _origin + (_dCol * col) + (_dRow * row) + new Vector3( 0, 0, z );

	private void Terrain( Land land, GridShape grid )
	{
		var mesh = land.Mesh;
		// Vertices cover the grid plus half a cell around it; the underwater slope around the islands is meshed down to SeabedCut,
		// so only the shore ramp is built.
		var x0 = -0.5f;
		var y0 = -0.5f;
		var nx = (int)((grid.Width + 1) * PerCell);
		var ny = (int)((grid.Height + 1) * PerCell);
		var step = 1f / PerCell;
		var z = new float[nx + 1, ny + 1];
		for ( var j = 0; j <= ny; j++ )
		{
			for ( var i = 0; i <= nx; i++ )
			{
				z[i, j] = MathF.Max( SeabedCut, _shape.Height( x0 + (i * step), y0 + (j * step), _cs ) );
			}
		}

		// The sea reads the ground farther out: it calms before it reaches the slope.
		const float Reach = IslandShape.ShelterReach;
		land.GroundWidth = (int)((grid.Width + (2 * Reach)) * PerCell) + 1;
		land.GroundHeight = (int)((grid.Height + (2 * Reach)) * PerCell) + 1;
		land.GroundOrigin = ToLocal( -Reach, -Reach, 0f );
		land.Ground = new float[land.GroundWidth * land.GroundHeight];
		for ( var j = 0; j < land.GroundHeight; j++ )
		{
			for ( var i = 0; i < land.GroundWidth; i++ )
			{
				land.Ground[(j * land.GroundWidth) + i] = _shape.Shelter( (i * step) - Reach, (j * step) - Reach, _cs );
			}
		}

		// Smooth normals from the height field (central differences, in world units).
		var normals = new Vector3[nx + 1, ny + 1];
		var stepWorld = _cs * step;
		for ( var j = 0; j <= ny; j++ )
		{
			for ( var i = 0; i <= nx; i++ )
			{
				var zl = z[Math.Max( i - 1, 0 ), j];
				var zr = z[Math.Min( i + 1, nx ), j];
				var zd = z[i, Math.Max( j - 1, 0 )];
				var zu = z[i, Math.Min( j + 1, ny )];
				var gx = (zr - zl) / (stepWorld * (Math.Min( i + 1, nx ) - Math.Max( i - 1, 0 )));
				var gy = (zu - zd) / (stepWorld * (Math.Min( j + 1, ny ) - Math.Max( j - 1, 0 )));
				// Cell-space axes map to the world through _dCol / _dRow (unit vectors scaled by the cell size): the normal in local space.
				var nCol = _dCol.Normal;
				var nRow = _dRow.Normal;
				normals[i, j] = (Vector3.Up - (nCol * gx) - (nRow * gy)).Normal;
			}
		}

		// Per-vertex ground colour (blended in the mesh) and ambient occlusion from the curvature: hollows and the feet of slopes are
		// darker, ridges lighter.
		var colors = new Color[nx + 1, ny + 1];
		for ( var j = 0; j <= ny; j++ )
		{
			for ( var i = 0; i <= nx; i++ )
			{
				var around = (z[Math.Max( i - 1, 0 ), j] + z[Math.Min( i + 1, nx ), j] + z[i, Math.Max( j - 1, 0 )] + z[i, Math.Min( j + 1, ny )]) / 4f;
				var hollow = Math.Clamp( (around - z[i, j]) / 30f, -1f, 1f );
				var ao = Math.Clamp( 0.9f - (0.35f * hollow), 0.5f, 1f );
				var c = Ground( x0 + (i * step), y0 + (j * step), z[i, j], normals[i, j].z, out _ );
				colors[i, j] = c.WithAlpha( ao );
			}
		}

		Vector3 P( int i, int j ) => ToLocal( x0 + (i * step), y0 + (j * step), z[i, j] );

		for ( var j = 0; j < ny; j++ )
		{
			for ( var i = 0; i < nx; i++ )
			{
				var top = MathF.Max( MathF.Max( z[i, j], z[i + 1, j] ), MathF.Max( z[i, j + 1], z[i + 1, j + 1] ) );
				if ( top <= SeabedCut )
				{
					continue;
				}

				// Split each quad along the diagonal that follows the ground (the one whose ends are closer in height), so ridges and
				// gullies are not cut across.
				if ( MathF.Abs( z[i, j] - z[i + 1, j + 1] ) <= MathF.Abs( z[i + 1, j] - z[i, j + 1] ) )
				{
					Triangle( mesh, i, j, i + 1, j, i + 1, j + 1, P, normals, colors, z );
					Triangle( mesh, i, j, i + 1, j + 1, i, j + 1, P, normals, colors, z );
				}
				else
				{
					Triangle( mesh, i, j, i + 1, j, i, j + 1, P, normals, colors, z );
					Triangle( mesh, i + 1, j, i + 1, j + 1, i, j + 1, P, normals, colors, z );
				}

				MaxTerrainHeight = MathF.Max( MaxTerrainHeight, top );
			}
		}

		MaxHeight = MaxTerrainHeight;
		mesh.Paint = true; // props share the ground's vertex-coloured mesh: one renderer for all of them
		Scatter( mesh, nx, ny, x0, y0, step, z, normals );
		mesh.Paint = false;
	}

	private static void Triangle( IslandMeshBuilder mesh, int ia, int ja, int ib, int jb, int ic, int jc, Func<int, int, Vector3> p,
		Vector3[,] normals, Color[,] colors, float[,] z )
	{
		if ( MathF.Max( z[ia, ja], MathF.Max( z[ib, jb], z[ic, jc] ) ) <= SeabedCut )
		{
			return;
		}

		mesh.TerrainTri( p( ia, ja ), p( ib, jb ), p( ic, jc ), normals[ia, ja], normals[ib, jb], normals[ic, jc], colors[ia, ja], colors[ib, jb],
			colors[ic, jc] );
	}

	/// <summary>
	/// The ground colour at a point, blended: wet and dry sand along the shore, grass on gentle slopes in noise patches, rock that
	/// lightens with height, dark cliff on steep faces, a greenish seabed under the water. <paramref name="grass"/> is grass's share.
	/// </summary>
	private Color Ground( float col, float row, float z, float up, out float grass )
	{
		var mix = _shape.Fbm( (col * 5f) + 13f, (row * 5f) + 71f );
		// The beach: near the coast and low (cliffs rise out of it at once, so they stay rock).
		var d = _shape.Signed( col, row );
		var shore = (1f - IslandShape.Smooth( (d - (_shape.BeachWidth * 0.8f)) / 0.06f )) * (1f - IslandShape.Smooth( (z - 52f) / 14f ));
		var wet = (1f - IslandShape.Smooth( (z - 26f) / 16f )) * (1f - IslandShape.Smooth( (d - 0.12f) / 0.08f )); // where the swash reaches
		var under = 1f - IslandShape.Smooth( (z + 45f) / 30f );  // always under water (the sea stays over the seabed, ShoreFoam)
		grass = 0f;
		Color c;
		if ( _ice )
		{
			// Snow on everything flat, bare ice in layers on the walls: paler and bluer bands, deep blue where the sea wets it.
			var layer = _shape.Fbm( (col * 1.3f) + 5f, (z / 28f) + (row * 1.3f) );
			var bare = 1f - IslandShape.Smooth( (up - 0.72f) / 0.2f );
			c = Color.Lerp( Color.Lerp( Snow[0], Snow[1], mix ), Color.Lerp( IceWall[0], IceWall[1], IslandShape.Smooth( (layer - 0.3f) / 0.4f ) ), bare );
			if ( _shape.ClusterAt( (int)MathF.Floor( col ), (int)MathF.Floor( row ) ) is >= 0 and var island && _shape.IsFloe( island ) )
			{
				c = Color.Lerp( c, IceWall[0], 0.8f * IslandShape.Smooth( (_shape.Ridged( (col * 2.2f) + 9f, (row * 2.2f) + 4f ) - 0.8f) / 0.08f ) ); // cracks
			}

			c = Color.Lerp( c, IceWall[1], 0.8f * (1f - IslandShape.Smooth( (z - 22f) / 20f )) );
			return Color.Lerp( c, IceDeep, 0.8f * (1f - IslandShape.Smooth( (z + 60f) / 60f )) );
		}

		if ( _reef )
		{
			// Sand on the shore and the dunes, green growth inland in patches, old coral rock on the steep slopes and the knolls' tops.
			var patch = _shape.Fbm( (col * 3.3f) + 20f, (row * 3.3f) + 60f );
			grass = IslandShape.Smooth( (up - 0.8f) / 0.1f ) * IslandShape.Smooth( (d - 0.1f) / 0.08f ) * IslandShape.Smooth( (z - 50f) / 25f )
				* IslandShape.Smooth( (patch - 0.3f) / 0.12f );
			var coral = MathF.Max( 1f - IslandShape.Smooth( (up - 0.68f) / 0.14f ), 0.75f * IslandShape.Smooth( (z - (_cs * 0.12f)) / (_cs * 0.04f) ) );
			c = Color.Lerp( Color.Lerp( ReefSand[0], ReefSand[1], mix ), Color.Lerp( ReefSand[1], ReefRock[0], 0.5f ), IslandShape.Smooth( (z - 60f) / 40f ) );
			c = Color.Lerp( c, Color.Lerp( Jungle[0], Jungle[1], mix ), grass * (1f - coral) );
			c = Color.Lerp( c, Color.Lerp( ReefRock[0], ReefRock[1], mix ) * 0.85f, coral );
		}
		else
		{
			var high = IslandShape.Smooth( (z - (_cs * 0.12f)) / (_cs * 0.14f) );
			var rock = Color.Lerp( Color.Lerp( Rock[0], Rock[1], mix ), HighRock, high * 0.6f );
			// Flat ground that isn't grass is heath (dry grass and scrub over thin soil); bare rock shows on the slopes and the summits.
			var heath = Color.Lerp( Heath[0], Heath[1], mix );
			rock = Color.Lerp( rock, heath, IslandShape.Smooth( (up - 0.84f) / 0.08f ) * (1f - high) );
			var patch = _shape.Fbm( (col * 3.1f) + 40f, (row * 3.1f) + 11f );
			grass = IslandShape.Smooth( (up - 0.74f) / 0.1f ) * IslandShape.Smooth( (patch - 0.36f + (0.16f * (1f - IslandShape.Smooth( z / (_cs * 0.1f) )))) / 0.1f )
				* (1f - IslandShape.Smooth( (z - (_cs * 0.2f)) / (_cs * 0.06f) )); // bare rock on the high summits
			c = Color.Lerp( rock, Color.Lerp( Grass[0], Grass[1], mix ), grass );
			var cliff = 1f - IslandShape.Smooth( (up - 0.5f) / 0.18f );
			c = Color.Lerp( c, Cliff, cliff );
			grass *= 1f - cliff;
			var sand = Color.Lerp( Sand[0], Sand[1], mix );
			c = Color.Lerp( c, sand, shore * (1f - (cliff * 0.7f)) );
			grass *= 1f - shore;
		}

		c = Color.Lerp( c, c * 0.72f, wet );
		return Color.Lerp( c, Seabed * (_reef ? 1.25f : 1f), under * 0.6f );
	}

	// What lies on the icebergs: blocks broken off the walls on the ledge below, a few on the snow, and the animals.
	private void ScatterIce( IslandMeshBuilder mesh, int nx, int ny, float x0, float y0, float step, float[,] z, Vector3[,] normals )
	{
		var blocks = new List<Vector3>(); // col, row and size, to keep the animals out of them
		for ( var j = 1; j < ny; j++ )
		{
			for ( var i = 1; i < nx; i++ )
			{
				var col = x0 + (i * step);
				var row = y0 + (j * step);
				var d = _shape.Signed( col, row );
				if ( d < 0f )
				{
					continue;
				}

				var roll = IslandShape.Hash01( i, j, 51 );
				var h = IslandShape.Hash01( i, j, 53 );
				var size = d < 0.07f && roll < 0.16f ? 26f + (48f * h) : normals[i, j].z > 0.9f && roll < 0.012f ? 24f + (34f * h) : 0f;
				size = MathF.Min( size, (d + IslandShape.CoastInset - 0.06f) * _cs * 0.9f ); // never past the land cells (F6)
				if ( size >= 10f )
				{
					var at = ToLocal( col, row, z[i, j] - (size * 0.25f) );
					mesh.Rock( Color.Lerp( Snow[1], IceWall[0], h ), at, new Vector3( 1.2f, 0.9f, 0.8f ) * size, h * 360f, (roll * 200f) - 10f, (i * 7919) + j );
					MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + size );
					Rocks++;
					blocks.Add( new Vector3( col, row, size ) );
				}
			}
		}

		// Every other iceberg has a penguin colony, the rest resting gulls. On the floes: polar bears, penguins or nobody, in turn.
		int floes = 0, bergs = 0;
		for ( var k = 0; k < _clusters.Count; k++ )
		{
			var cell = _clusters[k][0];
			var kind = _shape.IsFloe( k ) ? floes++ % 3 : bergs++ % 2 == 0 ? 1 : 3;
			switch ( kind )
			{
				case 0: Colony( cell, k, 1 + (floes / 3 % 2), 0.2f, ( at, s, yaw ) => PolarBear( mesh, at, s, yaw ) ); break;
				case 1: Colony( cell, k, 9 + (k % 6), 0.14f, ( at, s, yaw ) => Penguin( mesh, at, s, yaw ) ); break;
				case 3: Colony( cell, k, 6, 0.22f, ( at, s, yaw ) => RestingGull( mesh, at, s, yaw ) ); break;
			}
		}

		// Animals around a spot beside the middle of a cell, on ground flat enough to stand on.
		void Colony( Coord cell, int key, int count, float spread, Action<Vector3, float, float> animal )
		{
			var angle = IslandShape.Hash01( key, 3, 73 ) * MathF.Tau;
			for ( int n = 0, placed = 0; n < count * 4 && placed < count; n++ )
			{
				var a = IslandShape.Hash01( key, n, 75 ) * MathF.Tau;
				var r = spread * MathF.Sqrt( IslandShape.Hash01( key, n, 76 ) );
				var col = cell.X + 0.5f + (0.12f * MathF.Cos( angle )) + (r * MathF.Cos( a ));
				var row = cell.Y + 0.5f + (0.12f * MathF.Sin( angle )) + (r * MathF.Sin( a ));
				if ( normals[(int)((col - x0) / step), (int)((row - y0) / step)].z > 0.93f && _shape.Signed( col, row ) > 0.12f
					&& !blocks.Any( b => MathF.Sqrt( ((b.x - col) * (b.x - col)) + ((b.y - row) * (b.y - row)) ) * _cs < (b.z * 1.2f) + 90f ) )
				{
					animal( ToLocal( col, row, _shape.Height( col, row, _cs ) ), 0.85f + (0.3f * IslandShape.Hash01( key, n, 77 )), IslandShape.Hash01( key, n, 78 ) * 360f );
					placed++;
					Details++;
				}
			}
		}
	}

	private static void PolarBear( IslandMeshBuilder mesh, Vector3 at, float s, float yaw )
	{
		mesh.Prop( at );
		s *= 1.4f; // a little bigger than life, to be found from above
		var rot = Rotation.FromYaw( yaw );
		var fur = new Color( 0.96f, 0.91f, 0.78f ); // yellower than the snow
		var dark = new Color( 0.08f, 0.07f, 0.07f );
		Vector3 P( float x, float y, float z ) => at + (rot * new Vector3( x, y, z ) * s);
		foreach ( var (x, y) in new[] { (-26f, -10f), (-26f, 10f), (22f, -10f), (22f, 10f) } )
		{
			mesh.Cylinder( fur * 0.92f, P( x, y, -4f ), 7f * s, 30f * s, 9f * s, 6, false );
		}

		mesh.Blob( fur, P( -4f, 0f, 38f ), new Vector3( 42f, 19f, 19f ) * s, 12, 7, yaw );
		mesh.Blob( fur, P( -20f, 0f, 38f ), new Vector3( 25f, 20f, 21f ) * s, 12, 7, yaw ); // the heavy hindquarters
		mesh.Blob( fur, P( 34f, 0f, 43f ), new Vector3( 22f, 11f, 11f ) * s, 10, 6, yaw ); // the long neck
		mesh.Blob( fur, P( 50f, 0f, 47f ), new Vector3( 13f, 9f, 9f ) * s, 10, 6, yaw );
		mesh.Box( fur, P( 59f, 0f, 43f ), new Vector3( 12f, 8f, 7f ) * s, yaw );
		mesh.Box( dark, P( 66f, 0f, 45f ), new Vector3( 3f, 5f, 4f ) * s, yaw );
		foreach ( var side in new[] { -1f, 1f } )
		{
			mesh.Blob( fur * 0.85f, P( 45f, side * 7f, 55f ), new Vector3( 3f, 3f, 3f ) * s, 5, 3 );
			mesh.Box( dark, P( 57f, side * 5f, 49f ), new Vector3( 2f, 2f, 2f ) * s, yaw );
		}
	}

	private static void RestingGull( IslandMeshBuilder mesh, Vector3 at, float s, float yaw )
	{
		mesh.Prop( at );
		var rot = Rotation.FromYaw( yaw );
		var back = new Color( 0.36f, 0.40f, 0.46f );
		Vector3 P( float x, float y, float z ) => at + (rot * new Vector3( x, y, z ) * s);
		mesh.Blob( new Color( 0.95f, 0.95f, 0.93f ), P( 3f, 0f, 11f ), new Vector3( 9f, 9f, 8f ) * s, 7, 4 );
		mesh.Blob( back, P( -4f, 0f, 14f ), new Vector3( 10f, 10f, 7f ) * s, 7, 4 );
		mesh.Flat( back * 0.5f, P( -10f, -5f, 15f ), P( -10f, 5f, 15f ), P( -25f, 0f, 13f ), P( -10f, 0f, 0f ) ); // folded wing tips
		mesh.Blob( new Color( 0.97f, 0.97f, 0.95f ), P( 10f, 0f, 22f ), new Vector3( 5f, 5f, 5f ) * s, 6, 3 );
		mesh.Box( new Color( 0.95f, 0.70f, 0.12f ), P( 17f, 0f, 21f ), new Vector3( 7f, 2f, 2f ) * s, yaw );
	}

	private static void Penguin( IslandMeshBuilder mesh, Vector3 at, float s, float yaw )
	{
		mesh.Prop( at );
		var front = Rotation.FromYaw( yaw ) * Vector3.Forward;
		var black = new Color( 0.07f, 0.08f, 0.11f );
		mesh.Blob( black, at + (Vector3.Up * 19f * s), new Vector3( 10f, 10f, 20f ) * s, 7, 4 );
		mesh.Blob( new Color( 0.92f, 0.92f, 0.90f ), at + (front * 3.5f * s) + (Vector3.Up * 17f * s), new Vector3( 8f, 8f, 15f ) * s, 7, 4 );
		mesh.Blob( black, at + (Vector3.Up * 41f * s), new Vector3( 7f, 7f, 7f ) * s, 6, 3 );
		mesh.Box( new Color( 0.90f, 0.55f, 0.15f ), at + (front * 9f * s) + (Vector3.Up * 40f * s), new Vector3( 8f, 3f, 3f ) * s, yaw );
	}

	private void Scatter( IslandMeshBuilder mesh, int nx, int ny, float x0, float y0, float step, float[,] z, Vector3[,] normals )
	{
		if ( _ice )
		{
			ScatterIce( mesh, nx, ny, x0, y0, step, z, normals );
			return;
		}

		// Spots for houses (flat ground a little inland) and a boat (the beach), one list per island. The houses are planned first,
		// so no tree or rock grows through them.
		var islands = _shape.Clusters().Count;
		var hutSpots = new List<(Vector3 At, float Score, float Col, float Row)>[islands];
		var beachSpots = new List<(Vector3 At, float Col, float Row)>[islands];
		for ( var k = 0; k < islands; k++ )
		{
			hutSpots[k] = new();
			beachSpots[k] = new();
		}

		for ( var j = PlantStep; j < ny - 1; j += PlantStep )
		{
			for ( var i = PlantStep; i < nx - 1; i += PlantStep )
			{
				var col = x0 + (i * step);
				var row = y0 + (j * step);
				var island = _shape.ClusterAt( (int)MathF.Floor( col ), (int)MathF.Floor( row ) );
				var d = _shape.Signed( col, row );
				var up = normals[i, j].z;
				if ( island < 0 || up < 0.94f || _towers.Any( t => MathF.Pow( col - t.X - 0.5f, 2 ) + MathF.Pow( row - t.Y - 0.5f, 2 ) < 0.3f * 0.3f ) )
				{
					continue;
				}

				Ground( col, row, z[i, j], up, out var grass );
				var fits = _reef
					? d > 0.15f && z[i, j] < _cs * 0.13f
					: grass > 0.4f && up > 0.95f && d > 0.15f && d < 0.5f;
				if ( fits )
				{
					hutSpots[island].Add( (ToLocal( col, row, z[i, j] ), IslandShape.Hash01( i, j, 61 ) + up, col, row) );
				}
			}
		}

		var homes = PlanHomes( hutSpots );
		bool NearHome( Vector3 p, float pad ) => homes.Any( h => (h.At - p).WithZ( 0 ).Length < h.Radius + pad );

		// Rocks on the fine lattice: they follow the steep faces and the coast closely.
		for ( var j = 1; j < ny; j++ )
		{
			for ( var i = 1; i < nx; i++ )
			{
				var col = x0 + (i * step);
				var row = y0 + (j * step);
				var island = _shape.ClusterAt( (int)MathF.Floor( col ), (int)MathF.Floor( row ) );
				if ( island < 0 )
				{
					continue;
				}

				var d = _shape.Signed( col, row );
				if ( d < -0.02f )
				{
					continue;
				}

				if ( !NearHome( ToLocal( col, row, z[i, j] ), 40f ) )
				{
					ScatterRock( mesh, i, j, col, row, d, z[i, j], normals[i, j] );
				}

				if ( d > 0.01f && d < 0.06f && normals[i, j].z > 0.9f && z[i, j] > 10f && z[i, j] < 40f )
				{
					beachSpots[island].Add( (ToLocal( col, row, z[i, j] ), col, row) );
				}
			}
		}

		// Plants and beach wood on the coarser lattice.
		for ( var j = PlantStep; j < ny - 1; j += PlantStep )
		{
			for ( var i = PlantStep; i < nx - 1; i += PlantStep )
			{
				var col = x0 + (i * step);
				var row = y0 + (j * step);
				var d = _shape.Signed( col, row );
				var up = normals[i, j].z;
				if ( d < 0.01f )
				{
					continue;
				}

				int pi = i / PlantStep, pj = j / PlantStep;
				var roll = IslandShape.Hash01( pi, pj, 11 );
				var s = 0.8f + (0.45f * IslandShape.Hash01( pi, pj, 17 ));
				var yaw = IslandShape.Hash01( pi, pj, 23 ) * 360f;
				var pos = ToLocal( col, row, z[i, j] );
				if ( NearHome( pos, 30f ) )
				{
					continue;
				}

				if ( d < (_reef ? 0.1f : _shape.BeachWidth + 0.05f) ) // the motus are one cell wide: their palms grow near the shore
				{
					// The beach: driftwood and shells of wrecks the sea left (a few per island).
					if ( up > 0.9f && z[i, j] > 14f && roll > 0.965f )
					{
						Driftwood( mesh, pos, s, yaw );
					}
					else if ( _reef && d > 0.05f && roll < 0.07f )
					{
						Palm( mesh, pos, s, yaw ); // palms leaning out over the beach
					}

					continue;
				}

				if ( up < 0.84f )
				{
					continue;
				}

				Ground( col, row, z[i, j], up, out var grass );
				var onGrass = grass > 0.5f;
				if ( _reef )
				{
					// Motus: palms everywhere, broadleaf trees and big-leaved plants where it is green, beach scrub in patches,
					// tufts of dune grass.
					var scrub = 0.2f * IslandShape.Smooth( (_shape.Fbm( (col * 2.8f) + 31f, (row * 2.8f) + 5f ) - 0.42f) / 0.2f );
					if ( roll < 0.16f )
					{
						Palm( mesh, pos, s * (z[i, j] > _cs * 0.1f ? 0.85f : 1f), yaw );
					}
					else if ( grass > 0.5f && roll < 0.26f )
					{
						Tree( mesh, pos, s * 0.9f, pi, pj, TropicCrown );
					}
					else if ( roll < 0.26f + scrub )
					{
						Bush( mesh, pos, s * 0.8f, pi, pj, Scrub );
					}
					else if ( grass > 0.3f && roll < 0.5f )
					{
						Fern( mesh, pos, s, yaw );
					}
					else if ( roll < 0.62f )
					{
						Tuft( mesh, pos, s, yaw, grass > 0.3f ? Scrub : Color.Lerp( Scrub, ReefSand[1], 0.35f ) );
					}

					continue;
				}

				// Groves: a slow noise decides where the woods are, so trees stand together with open grass between. Pines on the
				// high and steeper ground, broadleaf trees below; grass tufts in the open.
				var density = 0.6f * IslandShape.Smooth( (_shape.Fbm( (col * 2.4f) + 70f, row * 2.4f ) - 0.3f) / 0.22f );
				var highland = IslandShape.Smooth( (z[i, j] - (_cs * 0.1f)) / (_cs * 0.08f) );
				if ( onGrass && roll < density * 0.5f )
				{
					if ( IslandShape.Hash01( pi, pj, 19 ) < 0.25f + (0.6f * highland) + (0.4f * (1f - up)) )
					{
						Pine( mesh, pos, s, pi, pj );
					}
					else
					{
						Tree( mesh, pos, s, pi, pj );
					}
				}
				else if ( onGrass && roll < density )
				{
					Bush( mesh, pos, s, pi, pj );
				}
				else if ( onGrass && roll < density + 0.3f )
				{
					Tuft( mesh, pos, s, yaw, Color.Lerp( Grass[0], Scrub, 0.7f ) * 1.1f );
				}
				else if ( !onGrass && roll > 0.9f )
				{
					Tuft( mesh, pos, s * 0.8f, yaw, Color.Lerp( Grass[1], Rock[0], 0.4f ) );
				}
			}
		}

		Settlements( mesh, homes, beachSpots );
	}

	// A rock at a lattice point, if one belongs there: wedged into cliff faces, piled at the foot of a cliff in the surf, crowning
	// summits, as scree on bare slopes, a boulder now and then on a beach. Rocks never reach outside the land cells (F6).
	private void ScatterRock( IslandMeshBuilder mesh, int i, int j, float col, float row, float d, float z, Vector3 normal )
	{
		var roll = IslandShape.Hash01( i, j, 51 );
		var h = IslandShape.Hash01( i, j, 53 );
		var steep = 1f - normal.z;
		var size = 0f;
		var colour = Rock[0];
		var sink = 0.25f;
		if ( _reef )
		{
			// Coral boulders and beach rock along the motus' shores, old coral breaking out of the knolls' slopes and tops.
			if ( d < 0.06f && roll < 0.035f )
			{
				size = 24f + (30f * h);
				colour = Color.Lerp( ReefRock[1], Cliff, 0.35f );
				sink = 0.35f;
			}
			else if ( steep > 0.22f && z > 40f && roll < 0.08f + (0.6f * (steep - 0.22f)) )
			{
				size = (30f + (45f * h)) * (0.8f + steep);
				colour = Color.Lerp( ReefRock[1], Cliff, 0.15f + (0.25f * h) );
				sink = 0.35f;
			}
			else if ( z > _cs * 0.11f && roll < 0.04f )
			{
				size = 28f + (40f * h);
				colour = Color.Lerp( ReefRock[0], Cliff, 0.2f * h );
				sink = 0.4f;
			}
		}
		else if ( steep > 0.25f && z > 4f && roll < 0.14f + (0.9f * (steep - 0.25f)) )
		{
			size = (48f + (85f * h)) * (0.8f + steep); // cliff faces: the steeper, the bigger and denser; lighter than the face
			colour = Color.Lerp( Rock[1], HighRock, 0.2f + (0.6f * h) );
			sink = 0.3f;
		}
		else if ( d < 0.06f && z > -30f && roll < 0.04f + (0.6f * steep) )
		{
			size = 34f + (60f * h); // the foot of the cliff and rocky points, half in the surf
			colour = Color.Lerp( Rock[0], HighRock, 0.5f * h );
			sink = 0.4f;
		}
		else if ( z > _cs * 0.1f && steep < 0.3f && roll < 0.05f )
		{
			size = 45f + (70f * h); // outcrops on the summits
			colour = Color.Lerp( Rock[0], HighRock, 0.3f + (0.7f * h) );
			sink = 0.35f;
		}
		else if ( steep > 0.12f && z > 60f && roll < 0.03f )
		{
			size = 16f + (22f * h); // scree
			colour = Color.Lerp( Rock[1], HighRock, 0.3f * h );
		}
		else if ( d > 0.01f && d < _shape.BeachWidth && z < 50f && roll > 0.996f )
		{
			size = 26f + (30f * h); // a boulder on the beach
		}
		else if ( z > 15f && d > _shape.BeachWidth + 0.04f && roll < 0.05f && BareRock( col, row, z, normal.z ) )
		{
			size = 30f + (55f * h); // stones breaking through the bare rock, with a smaller one or two beside
			colour = Color.Lerp( Rock[1], HighRock, 0.2f + (0.5f * h) );
			sink = 0.4f;
			for ( var k = 0; k < 1 + (int)(h * 2f); k++ )
			{
				var a = IslandShape.Hash01( i, j + k, 65 ) * MathF.Tau;
				var at = ToLocal( col, row, z ) + (new Vector3( MathF.Cos( a ), MathF.Sin( a ), 0 ) * size * 1.3f) - (Vector3.Up * 6f);
				var r = size * (0.35f + (0.25f * IslandShape.Hash01( i, j + k, 67 )));
				mesh.Rock( colour * 0.95f, at, new Vector3( r * 1.2f, r, r * 0.7f ), a * 57f, 10f, (i * 7919) + j + (k * 31) + 1 );
				Rocks++;
			}
		}

		if ( size <= 0f )
		{
			return;
		}

		// Never past the land cells: the coast lies at least CoastInset - 0.06 cell inside them.
		var margin = (d + IslandShape.CoastInset - 0.06f) * _cs;
		size = MathF.Min( size, margin * 0.9f );
		if ( size < 10f )
		{
			return;
		}

		var outward = new Vector3( normal.x, normal.y, 0f );
		outward = outward.LengthSquared > 1e-4f ? outward.Normal : Vector3.Zero;
		var centre = ToLocal( col, row, z ) + (outward * size * 0.25f) - (Vector3.Up * size * sink);
		var radii = new Vector3( 1.15f + (0.35f * h), 0.85f + (0.3f * IslandShape.Hash01( i, j, 55 )), 0.7f + (0.35f * IslandShape.Hash01( i, j, 57 )) ) * size;
		var yaw = outward.LengthSquared > 0f ? MathF.Atan2( outward.y, outward.x ) * 180f / MathF.PI : h * 360f;
		mesh.Rock( colour, centre, radii, yaw + (IslandShape.Hash01( i, j, 59 ) * 50f), (IslandShape.Hash01( i, j, 63 ) - 0.5f) * 40f, (i * 7919) + j );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, centre.z + (radii.z * 1.2f) );
		Rocks++;
	}

	private bool BareRock( float col, float row, float z, float up )
	{
		Ground( col, row, z, up, out var grass );
		return grass < 0.45f;
	}

	// A hut with a boat drawn up on the nearest beach on a few islands (seeded), and a boat alone on some others.
	// A planned building: where, how much room it takes (radius), which kind and which way it faces.
	private readonly record struct Home( Vector3 At, float Radius, int Kind, float Yaw, int Island );

	private const int FishermansHut = 0, Cottage = 1, StiltHutKind = 2, StrawHutKind = 3, WoodHutKind = 4;

	// Hamlets: most islands get a few buildings on their best flat spots, a little apart. Archipelago: small cottages and now and then
	// the fisherman's hut; Atoll: stilt huts, round straw huts and little plank huts. Never right beside a lighthouse.
	private List<Home> PlanHomes( List<(Vector3 At, float Score, float Col, float Row)>[] spots )
	{
		var homes = new List<Home>();
		for ( var k = 0; k < spots.Length; k++ )
		{
			var luck = IslandShape.Hash01( k, _shape.Seed, 71 );
			if ( spots[k].Count == 0 || (spots[k].Count < 6 && luck > 0.6f) ) // every larger island is lived on, the islets now and then
			{
				continue;
			}

			var most = _reef ? Math.Clamp( 1 + (spots[k].Count / 3), 1, 5 ) : Math.Clamp( 1 + (spots[k].Count / 5), 1, 4 );
			var apart = _reef ? 190f : 260f;
			var placed = 0;
			foreach ( var spot in spots[k].OrderByDescending( p => p.Score ) )
			{
				if ( placed >= most )
				{
					break;
				}

				if ( homes.Any( h => (h.At - spot.At).WithZ( 0 ).Length < apart ) )
				{
					continue;
				}

				var h = IslandShape.Hash01( k, placed, 73 );
				var kind = _reef
					? (h < 0.3f ? StiltHutKind : h < 0.65f ? StrawHutKind : WoodHutKind)
					: (placed == 0 && luck < 0.3f ? FishermansHut : Cottage);
				var radius = kind switch { StiltHutKind => 85f, StrawHutKind => 65f, WoodHutKind => 65f, FishermansHut => 85f, _ => 110f };
				// Along the slope (the long side follows the contour), so the downhill wall stays low.
				var gx = _shape.Height( spot.Col + 0.02f, spot.Row, _cs ) - _shape.Height( spot.Col - 0.02f, spot.Row, _cs );
				var gy = _shape.Height( spot.Col, spot.Row + 0.02f, _cs ) - _shape.Height( spot.Col, spot.Row - 0.02f, _cs );
				var downhill = (_dCol.Normal * gx) + (_dRow.Normal * gy);
				var yaw = (MathF.Atan2( downhill.y, downhill.x ) * 180f / MathF.PI) + 90f + ((IslandShape.Hash01( k, placed, 79 ) - 0.5f) * 30f);
				homes.Add( new Home( spot.At, radius, kind, yaw, k ) );
				placed++;
			}
		}

		return homes;
	}

	private void Settlements( IslandMeshBuilder mesh, List<Home> homes, List<(Vector3 At, float Col, float Row)>[] beaches )
	{
		foreach ( var home in homes )
		{
			var h = IslandShape.Hash01( (int)home.At.x, (int)home.At.y, 83 );
			switch ( home.Kind )
			{
				case FishermansHut: Hut( mesh, home.At, h ); break;
				case Cottage: House( mesh, home.At, home.Yaw, h ); break;
				case StiltHutKind: StiltHut( mesh, home.At, home.Yaw ); break;
				case StrawHutKind: StrawHut( mesh, home.At, home.Yaw, h ); break;
				default: WoodHut( mesh, home.At, home.Yaw, h ); break;
			}
		}

		// A boat drawn up on the beach nearest each hamlet; now and then one on an island nobody lives on.
		for ( var k = 0; k < beaches.Length; k++ )
		{
			var near = homes.Where( q => q.Island == k ).Select( q => (Vector3?)q.At ).FirstOrDefault();
			if ( beaches[k].Count == 0 || (near is null && IslandShape.Hash01( k, _shape.Seed, 71 ) > 0.95f) )
			{
				continue;
			}

			var beach = near is { } n
				? beaches[k].OrderBy( b => (b.At - n).WithZ( 0 ).LengthSquared ).First()
				: beaches[k][(int)(IslandShape.Hash01( k, 5, 75 ) * beaches[k].Count) % beaches[k].Count];
			var seaward = -((_dCol.Normal * (_shape.Signed( beach.Col + 0.05f, beach.Row ) - _shape.Signed( beach.Col - 0.05f, beach.Row )))
				+ (_dRow.Normal * (_shape.Signed( beach.Col, beach.Row + 0.05f ) - _shape.Signed( beach.Col, beach.Row - 0.05f ))));
			var heading = seaward.LengthSquared > 1e-6f ? MathF.Atan2( seaward.y, seaward.x ) * 180f / MathF.PI : 0f;
			if ( _reef )
			{
				Canoe( mesh, beach.At, heading + ((IslandShape.Hash01( k, 7, 77 ) - 0.5f) * 50f) );
			}
			else
			{
				Boat( mesh, beach.At, heading + ((IslandShape.Hash01( k, 7, 77 ) - 0.5f) * 50f) );
			}
		}
	}

	/// <summary>The cells the lighthouse and the harbour light stand on: no house right beside them.</summary>
	private readonly List<Coord> _towers = new();

	/// <summary>The island the landmark stands on (no hut there), or -1.</summary>
	private int LandmarkIsland { get; set; } = -1;

	/// <summary>The island with the harbour light (Atoll, across the lagoon from the lighthouse), or -1.</summary>
	private int BeaconIsland { get; set; } = -1;

	/// <summary>The cell the harbour light stands on (Atoll with a lighthouse).</summary>
	public Coord? BeaconCell { get; private set; }

	private void Hut( IslandMeshBuilder mesh, Vector3 at, float h )
	{
		mesh.Prop( at );
		// A fisherman's hut: whitewashed or tarred walls, a hip roof, a chimney.
		var walls = h < 0.5f ? new Color( 0.86f, 0.83f, 0.76f ) : new Color( 0.36f, 0.27f, 0.20f );
		var roof = h < 0.5f ? new Color( 0.55f, 0.20f, 0.15f ) : new Color( 0.24f, 0.25f, 0.27f );
		mesh.Box( walls, at + (Vector3.Up * 28f), new Vector3( 120f, 84f, 76f ) );
		mesh.Roof( roof, at + (Vector3.Up * 66f), new Vector2( 140f, 104f ), 46f );
		mesh.Box( new Color( 0.45f, 0.42f, 0.40f ), at + new Vector3( 34f, 18f, 98f ), new Vector3( 14f, 14f, 34f ) );
		mesh.Box( new Color( 0.20f, 0.16f, 0.12f ), at + new Vector3( 0f, -42.5f, 24f ), new Vector3( 24f, 2f, 44f ) ); // door
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + 115f );
		Details++;
	}

	private void Boat( IslandMeshBuilder mesh, Vector3 at, float heading )
	{
		mesh.Prop( at );
		// A rowing boat drawn up the beach, bow to the land: hull, gunwale, a thwart.
		var rot = Rotation.FromYaw( heading );
		var hull = new Color( 0.30f, 0.40f, 0.52f );
		var wood = new Color( 0.52f, 0.38f, 0.24f );
		Vector3 P( float x, float y, float zz ) => at + (rot * new Vector3( x, y, zz ));
		var inside = P( 0, 0, 22f );
		// Sides and the pointed bow (towards -x, the land) as flat panels.
		mesh.Quad( hull, P( 50, -22, 26 ), P( -30, -22, 26 ), P( -24, -12, 4 ), P( 46, -14, 4 ), inside );
		mesh.Quad( hull, P( 50, 22, 26 ), P( 46, 14, 4 ), P( -24, 12, 4 ), P( -30, 22, 26 ), inside );
		mesh.Flat( hull, P( -30, -22, 26 ), P( -62, 0, 30 ), P( -24, -12, 4 ), inside );
		mesh.Flat( hull, P( -30, 22, 26 ), P( -24, 12, 4 ), P( -62, 0, 30 ), inside );
		mesh.Flat( hull, P( -24, -12, 4 ), P( -62, 0, 30 ), P( -24, 12, 4 ), inside );
		mesh.Quad( hull, P( 46, -14, 4 ), P( -24, -12, 4 ), P( -24, 12, 4 ), P( 46, 14, 4 ), inside + (Vector3.Up * 40f) );
		mesh.Quad( wood, P( 50, -22, 26 ), P( 46, -14, 4 ), P( 46, 14, 4 ), P( 50, 22, 26 ), inside ); // transom
		mesh.Box( wood, P( 8, 0, 18 ), new Vector3( 10f, 40f, 4f ), heading );
		Details++;
	}

	private void Driftwood( IslandMeshBuilder mesh, Vector3 at, float s, float yaw )
	{
		mesh.Prop( at );
		// A bleached log lying on the sand.
		var wood = new Color( 0.62f, 0.56f, 0.47f );
		mesh.Box( wood, at + (Vector3.Up * 5f), new Vector3( 110f * s, 12f * s, 10f * s ), yaw );
		mesh.Box( wood * 0.9f, at + (Rotation.FromYaw( yaw ) * new Vector3( 40f * s, 10f * s, 6f )), new Vector3( 30f * s, 6f * s, 6f * s ), yaw + 35f );
		Details++;
	}

	private void Tuft( IslandMeshBuilder mesh, Vector3 at, float s, float yaw, Color colour )
	{
		mesh.Prop( at );
		// A tuft of grass: three crossed blades.
		for ( var b = 0; b < 3; b++ )
		{
			var dir = Rotation.FromYaw( yaw + (b * 60f) ) * Vector3.Forward;
			var side = Vector3.Cross( dir, Vector3.Up ).Normal * 18f * s;
			var tip = at + (Vector3.Up * 52f * s) + (dir * 14f * s);
			mesh.Flat( colour * (0.9f + (0.1f * b)), at - side, at + side, tip, at + (dir * 30f) - (Vector3.Up * 10f) );
		}

		Plants++;
	}

	private void Pine( IslandMeshBuilder mesh, Vector3 at, float s, int i, int j )
	{
		mesh.Prop( at );
		// A conifer: a trunk and three stacked cones, darker than the broadleaf crowns.
		var green = Color.Lerp( Crown[2], new Color( 0.10f, 0.22f, 0.14f ), IslandShape.Hash01( i, j, 33 ) );
		mesh.Cylinder( Trunk, at - (Vector3.Up * 10f), 7f * s, 50f * s, 5f * s, 6, false );
		mesh.Cone( green, at + (Vector3.Up * 30f * s), 46f * s, 80f * s, 7 );
		mesh.Cone( green * 1.08f, at + (Vector3.Up * 72f * s), 36f * s, 70f * s, 7 );
		mesh.Cone( green * 1.16f, at + (Vector3.Up * 110f * s), 24f * s, 66f * s, 7 );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + (176f * s) );
		MaxHeight = MathF.Max( MaxHeight, MaxTerrainHeight );
		Plants++;
	}

	private void Tree( IslandMeshBuilder mesh, Vector3 at, float s, int i, int j, Color[] palette = null )
	{
		mesh.Prop( at );
		palette ??= Crown;
		var crown = palette[(int)(IslandShape.Hash01( i, j, 29 ) * palette.Length) % palette.Length];
		mesh.Cylinder( Trunk, at - (Vector3.Up * 10f), 8f * s, 80f * s, 6f * s, 6, false );
		mesh.Blob( crown, at + (Vector3.Up * 78f * s), new Vector3( 52f, 52f, 46f ) * s, 8, 4 );
		mesh.Blob( crown * 1.15f, at + (Vector3.Up * 122f * s), new Vector3( 36f, 36f, 36f ) * s, 7, 3 );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + (160f * s) );
		MaxHeight = MathF.Max( MaxHeight, MaxTerrainHeight );
		Plants++;
	}

	private void Bush( IslandMeshBuilder mesh, Vector3 at, float s, int i, int j, Color? tint = null )
	{
		mesh.Prop( at );
		var crown = tint ?? Crown[(int)(IslandShape.Hash01( i, j, 31 ) * Crown.Length) % Crown.Length];
		mesh.Blob( crown, at + (Vector3.Up * 14f), new Vector3( 42f, 42f, 28f ) * s, 7, 3 );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + (42f * s) );
		Plants++;
	}

	private void Fern( IslandMeshBuilder mesh, Vector3 at, float s, float yaw )
	{
		mesh.Prop( at );
		// Big leaves arching up and out of the ground (banana, taro): five long blades.
		var leaf = Leaf * (0.85f + (0.3f * IslandShape.Hash01( (int)at.x, (int)at.y, 81 )));
		for ( var f = 0; f < 5; f++ )
		{
			var dir = Rotation.FromYaw( yaw + (f * 72f) + (f * 11f) ) * Vector3.Forward;
			var side = Vector3.Cross( dir, Vector3.Up ).Normal * 16f * s;
			var mid = at + (dir * 26f * s) + (Vector3.Up * 58f * s);
			var tip = at + (dir * 70f * s) + (Vector3.Up * 34f * s);
			mesh.Flat( leaf, at, mid + side, tip, at + (Vector3.Up * 120f * s) );
			mesh.Flat( leaf * 0.9f, at, tip, mid - side, at + (Vector3.Up * 120f * s) );
		}

		Plants++;
	}

	private void StiltHut( IslandMeshBuilder mesh, Vector3 at, float yaw )
	{
		mesh.Prop( at );
		// A hut of bamboo and palm thatch on short stilts, its steep roof overhanging.
		var rot = Rotation.FromYaw( yaw );
		var wood = new Color( 0.45f, 0.33f, 0.21f );
		var bamboo = new Color( 0.74f, 0.63f, 0.42f );
		foreach ( var (x, y) in new[] { (-55f, -40f), (55f, -40f), (-55f, 40f), (55f, 40f) } )
		{
			mesh.Cylinder( wood, at + (rot * new Vector3( x, y, -10f )), 5f, 42f, 5f, 5, false );
		}

		mesh.Box( wood, at + (Vector3.Up * 32f), new Vector3( 130f, 100f, 8f ), yaw );
		mesh.Box( bamboo, at + (Vector3.Up * 58f), new Vector3( 110f, 82f, 46f ), yaw );
		mesh.Box( new Color( 0.18f, 0.13f, 0.09f ), at + (rot * new Vector3( 0f, -41.5f, 54f )), new Vector3( 26f, 2f, 34f ), yaw ); // door
		RoofAt( mesh, Thatch, at + (Vector3.Up * 80f), new Vector2( 160f, 128f ), 72f, rot );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + 160f );
		Details++;
	}

	// A hip roof turned by rot (IslandMeshBuilder.Roof is axis-aligned): four sloping faces up to a ridge.
	private static void RoofAt( IslandMeshBuilder mesh, Color c, Vector3 at, Vector2 size, float height, Rotation rot )
	{
		Vector3 P( float x, float y, float z ) => at + (rot * new Vector3( x, y, z ));
		float hx = size.x * 0.5f, hy = size.y * 0.5f, ridge = hx * 0.45f;
		var inside = at + (Vector3.Up * height * 0.3f);
		mesh.Quad( c, P( -hx, -hy, 0 ), P( hx, -hy, 0 ), P( ridge, 0, height ), P( -ridge, 0, height ), inside );
		mesh.Quad( c, P( hx, hy, 0 ), P( -hx, hy, 0 ), P( -ridge, 0, height ), P( ridge, 0, height ), inside );
		mesh.Flat( c * 0.92f, P( hx, -hy, 0 ), P( hx, hy, 0 ), P( ridge, 0, height ), inside );
		mesh.Flat( c * 0.92f, P( -hx, hy, 0 ), P( -hx, -hy, 0 ), P( -ridge, 0, height ), inside );
	}

	private void House( IslandMeshBuilder mesh, Vector3 at, float yaw, float h )
	{
		mesh.Prop( at );
		// A small cottage: whitewashed, ochre or grey-blue walls (now and then tarred boards), a gabled roof of red tile, slate or
		// old thatch, a chimney, a door and two windows on the long side.
		Color[] walls = { new( 0.88f, 0.85f, 0.78f ), new( 0.80f, 0.67f, 0.46f ), new( 0.68f, 0.73f, 0.76f ), new( 0.38f, 0.29f, 0.21f ) };
		Color[] roofs = { new( 0.58f, 0.22f, 0.16f ), new( 0.26f, 0.27f, 0.30f ), new( 0.55f, 0.46f, 0.30f ) };
		var wall = walls[(int)(h * 4f) % 4];
		var roof = roofs[(int)(IslandShape.Hash01( (int)(h * 1000f), 3, 85 ) * 3f) % 3];
		var dark = new Color( 0.16f, 0.14f, 0.13f );
		var rot = Rotation.FromYaw( yaw );
		var length = 150f + (40f * h);
		var width = 100f + (20f * IslandShape.Hash01( (int)(h * 1000f), 5, 87 ));
		var height = 70f + (16f * h);
		Vector3 P( float x, float y, float z ) => at + (rot * new Vector3( x, y, z ));
		mesh.Box( wall, P( 0, 0, (height * 0.5f) - 16f ), new Vector3( length, width, height + 32f ), yaw ); // sunk into a slope
		GableAt( mesh, roof, wall, P( 0, 0, height ), new Vector2( length + 18f, width + 24f ), 52f, rot );
		mesh.Box( new Color( 0.48f, 0.44f, 0.41f ), P( (length * 0.32f), width * 0.18f, height + 40f ), new Vector3( 18f, 18f, 50f ), yaw ); // chimney
		mesh.Box( dark, P( -length * 0.1f, -(width * 0.5f) - 1f, 18f ), new Vector3( 26f, 2f, 46f ), yaw ); // door
		mesh.Box( dark * 1.5f, P( length * 0.22f, -(width * 0.5f) - 1f, 36f ), new Vector3( 22f, 2f, 20f ), yaw ); // windows
		mesh.Box( dark * 1.5f, P( -length * 0.34f, -(width * 0.5f) - 1f, 36f ), new Vector3( 22f, 2f, 20f ), yaw );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + height + 90f );
		Details++;
	}

	private void StrawHut( IslandMeshBuilder mesh, Vector3 at, float yaw, float h )
	{
		mesh.Prop( at );
		// A round hut of woven walls under a tall cone of straw.
		var wall = Color.Lerp( new Color( 0.70f, 0.60f, 0.40f ), new Color( 0.58f, 0.46f, 0.30f ), h );
		var radius = 40f + (10f * h);
		mesh.Cylinder( wall, at - (Vector3.Up * 14f), radius, 54f, radius, 9, false );
		mesh.Cone( Thatch * (0.92f + (0.15f * h)), at + (Vector3.Up * 36f), radius + 20f, 70f + (14f * h), 9 );
		var door = Rotation.FromYaw( yaw ) * Vector3.Forward;
		mesh.Box( new Color( 0.17f, 0.12f, 0.08f ), at + (door * (radius + 1f)) + (Vector3.Up * 14f), new Vector3( 2f, 22f, 32f ), yaw );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + 130f );
		Details++;
	}

	private void WoodHut( IslandMeshBuilder mesh, Vector3 at, float yaw, float h )
	{
		mesh.Prop( at );
		// A little hut of weathered planks, its gable roof of boards or palm thatch.
		var wood = Color.Lerp( new Color( 0.50f, 0.37f, 0.23f ), new Color( 0.40f, 0.30f, 0.20f ), h );
		var roof = h < 0.5f ? Thatch : new Color( 0.34f, 0.26f, 0.18f );
		var rot = Rotation.FromYaw( yaw );
		Vector3 P( float x, float y, float z ) => at + (rot * new Vector3( x, y, z ));
		mesh.Box( wood, P( 0, 0, 14f ), new Vector3( 90f, 68f, 76f ), yaw );
		for ( var k = -1; k <= 1; k++ )
		{
			mesh.Box( wood * 0.82f, P( k * 30f, -35f, 14f ), new Vector3( 3f, 2f, 76f ), yaw ); // plank seams
		}

		mesh.Box( new Color( 0.17f, 0.12f, 0.08f ), P( 22f, -35f, 10f ), new Vector3( 20f, 2f, 36f ), yaw ); // door
		GableAt( mesh, roof, wood, P( 0, 0, 52f ), new Vector2( 108f, 92f ), 40f, rot );
		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, at.z + 100f );
		Details++;
	}

	// A gabled roof turned by rot: two slopes meeting at a ridge along x, and the wall's colour in the gable ends.
	private static void GableAt( IslandMeshBuilder mesh, Color roof, Color wall, Vector3 at, Vector2 size, float height, Rotation rot )
	{
		Vector3 P( float x, float y, float z ) => at + (rot * new Vector3( x, y, z ));
		float hx = size.x * 0.5f, hy = size.y * 0.5f;
		var inside = at + (Vector3.Up * height * 0.3f);
		mesh.Quad( roof, P( -hx, -hy, 0 ), P( hx, -hy, 0 ), P( hx, 0, height ), P( -hx, 0, height ), inside );
		mesh.Quad( roof, P( hx, hy, 0 ), P( -hx, hy, 0 ), P( -hx, 0, height ), P( hx, 0, height ), inside );
		float gx = hx - 9f, gy = hy - 12f;
		mesh.Flat( wall, P( gx, -gy, 0 ), P( gx, gy, 0 ), P( gx, 0, height * gy / hy ), inside );
		mesh.Flat( wall, P( -gx, gy, 0 ), P( -gx, -gy, 0 ), P( -gx, 0, height * gy / hy ), inside );
		mesh.Quad( wall, P( -gx, -gy, 0 ), P( gx, -gy, 0 ), P( gx, gy, 0 ), P( -gx, gy, 0 ), inside + (Vector3.Up * 200f) ); // ceiling
	}

	private void Canoe( IslandMeshBuilder mesh, Vector3 at, float heading )
	{
		mesh.Prop( at );
		// An outrigger canoe pulled up the beach: a slim dugout with pointed ends, two booms and a float on one side.
		var rot = Rotation.FromYaw( heading );
		var hull = new Color( 0.36f, 0.24f, 0.15f );
		var light = new Color( 0.62f, 0.50f, 0.33f );
		Vector3 P( float x, float y, float zz ) => at + (rot * new Vector3( x, y, zz ));
		mesh.Box( hull, P( 0, 0, 8f ), new Vector3( 120f, 20f, 16f ), heading );
		var inside = P( 0, 0, 0 );
		foreach ( var e in new[] { 1f, -1f } )
		{
			mesh.Flat( hull, P( 60f * e, -10f, 16f ), P( 92f * e, 0f, 22f ), P( 60f * e, 10f, 16f ), inside );
			mesh.Flat( hull, P( 60f * e, -10f, 0f ), P( 92f * e, 0f, 22f ), P( 60f * e, -10f, 16f ), inside );
			mesh.Flat( hull, P( 60f * e, 10f, 0f ), P( 60f * e, 10f, 16f ), P( 92f * e, 0f, 22f ), inside );
			mesh.Box( light, P( 28f * e, 30f, 18f ), new Vector3( 6f, 64f, 4f ), heading ); // booms
		}

		mesh.Box( light, P( 0, 58f, 5f ), new Vector3( 96f, 9f, 9f ), heading ); // float
		Details++;
	}

	private void Palm( IslandMeshBuilder mesh, Vector3 at, float s, float yaw )
	{
		mesh.Prop( at );
		// A leaning trunk of three segments and a crown of drooping fronds.
		var lean = Rotation.FromYaw( yaw ) * Vector3.Forward;
		var p = at - (Vector3.Up * 6f);
		for ( var k = 0; k < 3; k++ )
		{
			var next = p + (Vector3.Up * 62f * s) + (lean * 16f * s);
			var seg = (next - p);
			mesh.Cylinder( Trunk, p, 7f * s * (1f - (0.15f * k)), seg.z, 5.5f * s * (1f - (0.15f * k)), 6, false );
			p = p + new Vector3( seg.x, seg.y, 0 ) + (Vector3.Up * seg.z * 0.98f);
		}

		for ( var f = 0; f < 6; f++ )
		{
			var dir = Rotation.FromYaw( yaw + (f * 60f) ) * Vector3.Forward;
			var side = Vector3.Cross( dir, Vector3.Up ).Normal * 14f * s;
			var tip = p + (dir * 120f * s) - (Vector3.Up * 42f * s);
			var mid = p + (dir * 55f * s) + (Vector3.Up * 14f * s);
			mesh.Flat( Frond, p, mid + side, tip, p + (Vector3.Up * 40f * s) );
			mesh.Flat( Frond, p, tip, mid - side, p + (Vector3.Up * 40f * s) );
		}

		MaxTerrainHeight = MathF.Max( MaxTerrainHeight, p.z + (20f * s) );
		MaxHeight = MathF.Max( MaxHeight, MaxTerrainHeight );
		Plants++;
	}

	/// <summary>Builds the lighthouse on <paramref name="cell"/> and returns the lamp position (local).</summary>
	private Vector3 Lighthouse( IslandMeshBuilder mesh, Coord cell )
	{
		var col = cell.X + 0.5f;
		var row = cell.Y + 0.5f;
		var ground = _shape.Height( col, row, _cs );
		var at = ToLocal( col, row, ground );
		var lamp = LighthouseModel.Build( mesh, at, _cs, _dCol.Normal, _dRow.Normal );
		MaxHeight = MathF.Max( MaxHeight, lamp.z + (_cs * 0.06f) );
		return lamp;
	}
}
