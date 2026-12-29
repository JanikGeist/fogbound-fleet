namespace Schiffe.Presentation;

/// <summary>The meshes of one ship class, built once and shared by every ship of that class.</summary>
internal sealed class ShipModelSet
{
	/// <summary>Class id (battleship, carrier, ...).</summary>
	public string Id { get; init; } = "";

	/// <summary>Length in cells.</summary>
	public int Cells { get; init; }

	/// <summary>Hull length in world units.</summary>
	public float Length { get; init; }

	/// <summary>Beam in world units (the float and the foam use it).</summary>
	public float Beam { get; init; }

	/// <summary>Half-beam of the hull side at local x and height z (model units, waterline at z = 0): the hull foam's waterline.</summary>
	public Func<float, float, float> SideY { get; init; } = ( _, _ ) => 100f;

	/// <summary>Height of the deck edge (the hull's sheer, where a sea would come aboard) at local x, model units: the float keeps the water below it.</summary>
	public Func<float, float> Freeboard { get; init; } = _ => 150f;

	/// <summary>One model per part group (tinted by the livery).</summary>
	public Dictionary<ShipPart, Model> Parts { get; init; } = new();

	/// <summary>Damage geometry per cell slot (stern to bow): the <see cref="ShipPart.Scorch"/> and <see cref="ShipPart.Breach"/> models.</summary>
	public Dictionary<ShipPart, Model>[] Damage { get; init; } = System.Array.Empty<Dictionary<ShipPart, Model>>();

	/// <summary>Muzzle positions of the forward guns (ship space), the first is the forward-most.</summary>
	public Vector3[] Muzzles { get; init; } = System.Array.Empty<Vector3>();

	/// <summary>Triangles drawn (both windings counted once).</summary>
	public int Triangles { get; init; }

	/// <summary>Linear factor on the livery's tints, which matches a modelled ship's baked paint to the procedural ships (<see cref="ShipAssets"/>).</summary>
	public float TintGain { get; init; } = 1f;
}

/// <summary>
/// The seven ship classes as procedural meshes (ADR-0020): hull with flare and sheer, superstructure, funnels, turrets with barrels, masts
/// and deck details, 1930s–40s steel-navy look, no insignia. Local space: +X bow, +Y port, +Z up, waterline z = 0; hull length 86 % of
/// the cells (room for foam), 40 m cells. Built lazily, once per class.
/// </summary>
internal static class ShipModels
{
	/// <summary>Cell edge in world units the proportions are built for (the 40 m grid cell).</summary>
	public const float CellSize = 1600f;

	private const float HullShare = 0.86f;
	private static readonly Dictionary<string, ShipModelSet> Cache = new();

	/// <summary>The class a ship is drawn as: by id, falling back to the cell count.</summary>
	public static string ClassOf( string id, int length )
	{
		switch ( id )
		{
			case "carrier":
			case "battleship":
			case "battlecruiser":
			case "cruiser":
			case "frigate":
			case "submarine":
			case "destroyer":
				return id;
		}

		return length switch { >= 5 => "carrier", 4 => "battleship", 3 => "cruiser", _ => "destroyer" };
	}

	/// <summary>The (cached) meshes of a class.</summary>
	public static ShipModelSet Get( string classId )
	{
		if ( !Cache.TryGetValue( classId, out var set ) )
		{
			Cache[classId] = set = Build( classId );
		}

		return set;
	}

	/// <summary>Drops the cache (hot reload, material change).</summary>
	public static void Reset() => Cache.Clear();

	private sealed class Design
	{
		public int Cells;
		public float L;
		public float Beam;
		public Func<float, float> DeckZ = _ => 100f;
		public Func<float, float> DeckHalf = _ => 100f;
		public Func<float, float, float> SideY = ( _, _ ) => 100f;
		public Func<float, float> Freeboard;
		public float HullTop = 150f;

		/// <summary>The hull form (null for the submarine's revolved hull).</summary>
		public ShipHull Hull;

		/// <summary>Adapts the design to the modelled ship where its shape differs (the submarine's casing).</summary>
		public Action<Design> Modelled;

		/// <summary>Breaches in the hull side stay within this distance of midships (a modelled stern and stem curve away from a flat patch).</summary>
		public float SideDamageReach = float.MaxValue;

		/// <summary>How far the breach stands off the hull side, to clear plating that stands proud (the armour belt).</summary>
		public float SideDamageLift;
		public readonly List<Vector3> Muzzles = new();
	}

	private static ShipModelSet Build( string id )
	{
		if ( ShipAssets.Load( id ) is { } modelled )
		{
			return BuildModelled( id, modelled );
		}

		var b = new ShipMeshBuilder();
		var d = DesignOf( id, b );
		var damage = DamageModels( id, d );
		var muzzles = d.Muzzles.OrderByDescending( m => m.x ).ToArray();
		return new ShipModelSet
		{
			Id = id,
			Cells = d.Cells,
			Length = d.L,
			Beam = d.Beam,
			SideY = d.SideY,
			Freeboard = d.Freeboard ?? (_ => d.HullTop),
			Parts = b.BuildModels(),
			Damage = damage,
			Muzzles = muzzles,
			Triangles = b.TriangleCount,
		};
	}

	private static Design DesignOf( string id, ShipMeshBuilder b ) => id switch
	{
		"carrier" => Carrier( b ),
		"battleship" => Battleship( b ),
		"battlecruiser" => Battlecruiser( b ),
		"cruiser" => Cruiser( b ),
		"frigate" => Frigate( b ),
		"submarine" => Submarine( b ),
		_ => Destroyer( b ),
	};

	/// <summary>
	/// A ship modelled in Blender: its part models come from the assets; the hull form, deck and damage are those of the procedural design
	/// (its mesh is thrown away), refined to the modelled hull's rounder ends.
	/// </summary>
	private static ShipModelSet BuildModelled( string id, Dictionary<ShipPart, Model> parts )
	{
		var d = DesignOf( id, new ShipMeshBuilder() );
		if ( d.Hull is { } h )
		{
			var top = id == "carrier" ? 150f : float.MaxValue; // above it the hangar wall carries on straight up
			d.SideY = ( x, z ) => h.ModelledSideY( x, MathF.Min( z, top ) );
			d.SideDamageReach = d.L * 0.39f;
		}

		d.Modelled?.Invoke( d );
		d.SideDamageLift = ShipAssets.SideLift( id );
		return new ShipModelSet
		{
			Id = id,
			Cells = d.Cells,
			Length = d.L,
			Beam = d.Beam,
			SideY = d.SideY,
			Freeboard = d.Freeboard ?? (_ => d.HullTop),
			Parts = parts,
			Damage = DamageModels( id, d ),
			Muzzles = ShipAssets.Muzzles( id ),
			Triangles = parts.Values.Sum( m => m.GetIndices().Length / 3 ),
			TintGain = ShipAssets.TintGain,
		};
	}

	private static Dictionary<ShipPart, Model>[] DamageModels( string id, Design d )
	{
		var damage = new Dictionary<ShipPart, Model>[d.Cells];
		for ( var k = 0; k < d.Cells; k++ )
		{
			var db = new ShipMeshBuilder();
			Damage( db, d, k, new Random( (id.GetHashCode() * 31) + k ) );
			damage[k] = db.BuildModels();
		}

		return damage;
	}

	// ------------------------------------------------------------------ shared pieces

	private static ShipHull Hull( int cells, float beamRatio, float freeboard, float draft, float bowRise, float flare, float transom = 0.72f, float bowStart = 0.52f )
		=> new()
		{
			L = cells * CellSize * HullShare,
			B = cells * CellSize * HullShare / beamRatio,
			Freeboard = freeboard,
			Draft = draft,
			BowRise = bowRise,
			BowFlare = flare,
			Transom = transom,
			BowStart = bowStart,
		};

	private static Design DesignOf( ShipHull h, int cells ) => new()
	{
		Cells = cells,
		Hull = h,
		L = h.L,
		Beam = h.B,
		DeckZ = h.DeckZ,
		DeckHalf = h.DeckHalf,
		SideY = h.SideY,
		Freeboard = h.DeckZ,
		HullTop = h.Freeboard,
	};

	/// <summary>Stacked, stepped deckhouse with a window band per tier. Returns the top height.</summary>
	private static float Tower( ShipMeshBuilder b, float x, float y, float z0, float len, float wid, params float[] tiers )
	{
		var z = z0;
		for ( var k = 0; k < tiers.Length; k++ )
		{
			var l = len * (1f - (0.15f * k));
			var w = wid * (1f - (0.13f * k));
			var h = tiers[k];
			var cx = x - (len * 0.035f * k);
			b.Box( ShipPart.Superstructure, new Vector3( cx, y, z + (h * 0.5f) ), new Vector3( l, w, h ) );
			if ( k < tiers.Length - 1 || tiers.Length == 1 )
			{
				var wz = z + (h * 0.58f);
				b.Box( ShipPart.Window, new Vector3( cx + (l * 0.5f), y, wz ), new Vector3( 4, w * 0.84f, h * 0.26f ) );
				b.Box( ShipPart.Window, new Vector3( cx, y + (w * 0.5f), wz ), new Vector3( l * 0.82f, 4, h * 0.26f ) );
				b.Box( ShipPart.Window, new Vector3( cx, y - (w * 0.5f), wz ), new Vector3( l * 0.82f, 4, h * 0.26f ) );
			}

			// A thin roof overhang gives each tier a shadow line.
			b.Box( ShipPart.Superstructure, new Vector3( cx + (l * 0.03f), y, z + h + 3 ), new Vector3( l * 1.06f, w * 1.08f, 6 ) );
			z += h + 6;
		}

		return z;
	}

	private static void Mast( ShipMeshBuilder b, float x, float y, float z0, float h, float lean = 0f )
	{
		var top = new Vector3( x - (h * lean), y, z0 + h );
		b.Frustum( ShipPart.Funnel, new Vector3( x, y, z0 ), top, 8f, 3.5f, 6, false );
		b.Box( ShipPart.Funnel, new Vector3( x - (h * lean * 0.62f), y, z0 + (h * 0.62f) ), new Vector3( 8, 200, 5 ) );
		b.Box( ShipPart.Funnel, new Vector3( x - (h * lean * 0.82f), y, z0 + (h * 0.82f) ), new Vector3( 6, 110, 4 ) );
		b.Frustum( ShipPart.Superstructure, new Vector3( x - (h * lean * 0.7f), y, z0 + (h * 0.7f) ), new Vector3( x - (h * lean * 0.7f), y, z0 + (h * 0.7f) + 22 ), 22f, 26f, 8 );
		b.Frustum( ShipPart.Funnel, top, top + new Vector3( 0, 0, 55 ), 2.5f, 1f, 5, false );
	}

	private static void Tripod( ShipMeshBuilder b, float x, float z0, float h, float spread )
	{
		var apex = new Vector3( x - (spread * 0.1f), 0, z0 + (h * 0.62f) );
		b.Frustum( ShipPart.Funnel, new Vector3( x + spread, spread * 0.75f, z0 ), apex, 8f, 6f, 6, false );
		b.Frustum( ShipPart.Funnel, new Vector3( x + spread, -spread * 0.75f, z0 ), apex, 8f, 6f, 6, false );
		b.Frustum( ShipPart.Funnel, new Vector3( x - (spread * 1.1f), 0, z0 ), apex, 8f, 6f, 6, false );
		b.Frustum( ShipPart.Funnel, new Vector3( x - (spread * 0.1f), 0, z0 ), new Vector3( x - (spread * 0.1f), 0, z0 + h ), 9f, 4f, 6, false );
		b.Box( ShipPart.Superstructure, new Vector3( apex.x, 0, apex.z + 14 ), new Vector3( 80, 100, 26 ) );
		b.Box( ShipPart.Funnel, new Vector3( apex.x, 0, z0 + (h * 0.8f) ), new Vector3( 8, 190, 5 ) );
		b.Frustum( ShipPart.Funnel, new Vector3( apex.x, 0, z0 + h ), new Vector3( apex.x, 0, z0 + h + 60 ), 2.5f, 1f, 5, false );
	}

	private static void Funnel( ShipMeshBuilder b, float x, float y, float z0, float r, float h, float rake, float lean = 0f )
	{
		var top = new Vector3( x - (h * rake), y + (h * lean), z0 + h );
		var capStart = Vector3.Lerp( new Vector3( x, y, z0 ), top, 0.82f );
		b.Frustum( ShipPart.Superstructure, new Vector3( x, y, z0 ), capStart, r, r * 0.9f, 14, false );
		b.Frustum( ShipPart.Funnel, capStart, top, r * 0.9f, r * 0.86f, 14 );
		b.Frustum( ShipPart.Funnel, new Vector3( x, y, z0 ), Vector3.Lerp( new Vector3( x, y, z0 ), top, 0.08f ), r * 1.12f, r * 1.06f, 14, false );
	}

	/// <summary>A gun turret: barbette, sloped housing, barrels. Returns the muzzle (ship space) of its middle barrel.</summary>
	private static Vector3 Turret( ShipMeshBuilder b, Vector3 pos, float yaw, float size, int barrels, float barrelLen, float barrelR, float barbetteH, float elevation = 8f )
	{
		b.Push( pos, Rotation.FromYaw( yaw ) );
		if ( barbetteH > 1f )
		{
			b.Frustum( ShipPart.Turret, Vector3.Zero, new Vector3( 0, 0, barbetteH ), size * 0.54f, size * 0.5f, 16 );
		}

		b.Push( new Vector3( 0, 0, barbetteH ), Rotation.Identity );
		var s = size;
		var profile = new List<Vector2>
		{
			new( -0.5f * s, 0 ), new( 0.5f * s, 0 ), new( 0.5f * s, 0.22f * s ), new( 0.3f * s, 0.42f * s ), new( -0.5f * s, 0.42f * s ),
		};
		b.Prism( ShipPart.Turret, profile, -s * 0.46f, s * 0.46f );
		var el = elevation * MathF.PI / 180f;
		var dir = new Vector3( MathF.Cos( el ), 0, MathF.Sin( el ) );
		var spacing = barrels > 1 ? MathF.Min( s * 0.3f, (s * 0.8f) / (barrels - 1) ) : 0f;
		Vector3 tipMid = default;
		for ( var k = 0; k < barrels; k++ )
		{
			var y = (k - ((barrels - 1) * 0.5f)) * spacing;
			var from = new Vector3( 0.46f * s, y, 0.2f * s );
			var tip = from + (dir * barrelLen);
			b.Frustum( ShipPart.Funnel, from, tip, barrelR * 1.15f, barrelR * 0.85f, 8 );
			b.Box( ShipPart.Turret, from + new Vector3( 0, 0, 0 ), new Vector3( s * 0.1f, barrelR * 2.8f, barrelR * 2.8f ) );
			if ( k == (barrels - 1) / 2 )
			{
				tipMid = tip + (dir * 25f);
			}
		}

		var muzzle = b.ToShip( tipMid );
		b.Pop();
		b.Pop();
		return muzzle;
	}

	private static void Boat( ShipMeshBuilder b, Vector3 pos, float yaw, float len = 300f )
	{
		b.Push( pos, Rotation.FromYaw( yaw ) );
		var profile = new List<Vector2>
		{
			new( -0.5f * len, 0 ), new( 0.28f * len, 0 ), new( 0.5f * len, 0.38f * len * 0.28f ), new( 0.5f * len, 0.45f * len * 0.28f ), new( -0.5f * len, 0.38f * len * 0.28f ),
		};
		b.Prism( ShipPart.Superstructure, profile, -len * 0.14f, len * 0.14f );
		b.Box( ShipPart.Funnel, new Vector3( 0, 0, len * 0.11f ), new Vector3( len * 0.6f, len * 0.2f, 6 ) );
		b.Pop();
	}

	private static void AaMount( ShipMeshBuilder b, Vector3 pos, float yaw, float size = 90f )
	{
		b.Push( pos, Rotation.FromYaw( yaw ) );
		b.Frustum( ShipPart.Turret, Vector3.Zero, new Vector3( 0, 0, size * 0.35f ), size * 0.3f, size * 0.26f, 8 );
		b.Box( ShipPart.Turret, new Vector3( 0, 0, size * 0.5f ), new Vector3( size * 0.5f, size * 0.5f, size * 0.3f ) );
		for ( var k = -1; k <= 1; k += 2 )
		{
			b.Frustum( ShipPart.Funnel, new Vector3( size * 0.2f, k * size * 0.14f, size * 0.52f ), new Vector3( size * 0.2f + (size * 1.1f), k * size * 0.14f, size * 0.52f + (size * 0.35f) ), 3.5f, 2.5f, 5 );
		}

		b.Pop();
	}

	private static void Aircraft( ShipMeshBuilder b, Vector3 pos, float yaw, float scale = 1f )
	{
		b.Push( pos, Rotation.FromYaw( yaw ) );
		b.Frustum( ShipPart.Superstructure, new Vector3( -110 * scale, 0, 0 ), new Vector3( 100 * scale, 0, 0 ), 9 * scale, 17 * scale, 8 );
		b.Frustum( ShipPart.Funnel, new Vector3( 100 * scale, 0, 0 ), new Vector3( 118 * scale, 0, 0 ), 17 * scale, 12 * scale, 8 );
		b.Box( ShipPart.Turret, new Vector3( 10 * scale, 0, -2 * scale ), new Vector3( 52 * scale, 310 * scale, 5 * scale ) );
		b.Box( ShipPart.Turret, new Vector3( -112 * scale, 0, 3 * scale ), new Vector3( 28 * scale, 120 * scale, 4 * scale ) );
		b.Box( ShipPart.Turret, new Vector3( -116 * scale, 0, 22 * scale ), new Vector3( 30 * scale, 4 * scale, 38 * scale ) );
		b.Pop();
	}

	private static Vector3 P( float x, float y, float z ) => new( x, y, z );

	// ------------------------------------------------------------------ classes

	private static Design Battleship( ShipMeshBuilder b )
	{
		var h = Hull( 4, 6.8f, 190f, 250f, 0.4f, 0.22f );
		h.Build( b );
		var d = DesignOf( h, 4 );
		var L = h.L;
		float Z( float f ) => h.DeckZ( f * L );

		// Main battery: two forward turrets (the second one superfiring) and two aft, facing aft at rest.
		d.Muzzles.Add( Turret( b, P( 0.325f * L, 0, Z( 0.325f ) ), 0, 430, 3, 880, 22, 26 ) );
		d.Muzzles.Add( Turret( b, P( 0.205f * L, 0, Z( 0.205f ) ), 0, 410, 3, 840, 21, 112 ) );
		Turret( b, P( -0.215f * L, 0, Z( -0.215f ) ), 180, 410, 3, 840, 21, 112 );
		Turret( b, P( -0.34f * L, 0, Z( -0.34f ) ), 180, 430, 3, 880, 22, 26 );

		// Bridge tower, funnel, deckhouse, tripod mainmast.
		var bridgeTop = Tower( b, 0.075f * L, 0, Z( 0.075f ), 560, 320, 150, 125, 105, 90, 70 );
		b.Box( ShipPart.Funnel, P( 0.075f * L - 60, 0, bridgeTop + 22 ), P( 150, 190, 40 ) );
		Mast( b, 0.075f * L - 120, 0, bridgeTop + 40, 260, 0.08f );
		b.Box( ShipPart.Superstructure, P( -0.045f * L, 0, Z( -0.045f ) + 45 ), P( 820, 400, 90 ) );
		b.Box( ShipPart.Window, P( -0.045f * L + 411, 0, Z( -0.045f ) + 55 ), P( 4, 330, 26 ) );
		Funnel( b, -0.04f * L, 0, Z( -0.04f ) + 90, 112, 400, 0.13f );
		Funnel( b, -0.092f * L, 0, Z( -0.092f ) + 90, 88, 300, 0.13f );
		Tripod( b, -0.15f * L, Z( -0.15f ), 500, 90 );

		// Secondary battery in twin mounts, boats, anchor gear.
		foreach ( var f in new[] { 0.14f, -0.115f, -0.155f } )
		{
			foreach ( var side in new[] { -1f, 1f } )
			{
				Turret( b, P( f * L, side * (h.DeckHalf( f * L ) - 95), Z( f ) ), side > 0 ? 90 : -90, 150, 2, 230, 6.5f, 0, 14 );
			}
		}

		foreach ( var f in new[] { -0.0f, -0.075f, 0.01f } )
		{
			foreach ( var side in new[] { -1f, 1f } )
			{
				Boat( b, P( (f - 0.01f) * L, side * 300, Z( f ) + 55 ), 0 );
			}
		}

		foreach ( var side in new[] { -1f, 1f } )
		{
			b.Frustum( ShipPart.Funnel, P( 0.43f * L, side * 70, Z( 0.43f ) ), P( 0.43f * L, side * 70, Z( 0.43f ) + 28 ), 30, 24, 8 );
			AaMount( b, P( 0.0f * L - 300, side * 175, Z( 0 ) + 90 ), 0, 90 );
		}

		return d;
	}

	/// <summary>As long as the battleship but slimmer: three twin turrets, a tall narrow tower, two funnels far apart (tools/blender/battlecruiser.py).</summary>
	private static Design Battlecruiser( ShipMeshBuilder b )
	{
		const int cells = 4;
		const float len = cells * CellSize * HullShare;
		var h = new ShipHull
		{
			L = len, B = len / 8.3f, Freeboard = 180f, Draft = 235f, BowRise = 0.55f, BowFlare = 0.26f, Transom = 0.6f, BowStart = 0.5f,
			StemRake = 0.062f, StemCurve = 1.7f,
		};
		h.Build( b );
		var d = DesignOf( h, cells );

		d.Muzzles.Add( Turret( b, P( 1560, 0, h.DeckZ( 1560 ) ), 0, 330, 2, 730, 23, 24, 5 ) );
		d.Muzzles.Add( Turret( b, P( 1010, 0, h.DeckZ( 1010 ) ), 0, 330, 2, 730, 23, 122, 5 ) );
		Turret( b, P( -1500, 0, h.DeckZ( -1500 ) ), 180, 330, 2, 730, 23, 24, 5 );

		var z = h.DeckZ( -100 ) + 84;
		b.Box( ShipPart.Superstructure, P( -215, 0, z - 45 ), P( 2030, 330, 90 ) );
		var top = Tower( b, 500, 0, z, 260, 210, 160, 115, 110, 95 );
		b.Box( ShipPart.Turret, P( 482, 0, top + 24 ), P( 100, 230, 48 ) );
		Mast( b, 404, 0, top, 330, 0.12f );
		Funnel( b, 205, 0, z, 100, 400, 0.2f );
		Funnel( b, -590, 0, z, 100, 385, 0.2f );
		Tower( b, -1018, 0, z, 295, 210, 90 );
		Tripod( b, -950, z + 94, 440, 60 );
		foreach ( var side in new[] { -1f, 1f } )
		{
			Boat( b, P( -150, side * 40, z ), 0, 270 );
			Boat( b, P( -150, side * 114, z ), 0, 270 );
			foreach ( var x in new[] { 650f, 440f, -960f, -1160f } )
			{
				Turret( b, P( x, side * (h.DeckHalf( x ) - 78), h.DeckZ( x ) ), side * (x > 0 ? 20 : 160), 105, 2, 145, 5, 0, 12 );
			}
		}

		return d;
	}

	private static Design Carrier( ShipMeshBuilder b )
	{
		var h = Hull( 5, 8f, 190f, 250f, 0.14f, 0.12f, 0.85f, 0.6f );
		h.Build( b );
		var d = DesignOf( h, 5 );
		var L = h.L;
		var fz = 400f; // flight deck height
		var w = h.B * 0.74f;

		// Hangar side wall and the flight deck on top, with an overhang.
		b.Box( ShipPart.Hull, P( -0.04f * L, 0, 190 + ((fz - 190) * 0.5f) ), P( 0.92f * L, h.B * 0.88f, fz - 190 ) );
		var outline = new List<Vector3>
		{
			P( -0.5f * L, -w * 0.84f, fz ), P( 0.33f * L, -w, fz ), P( 0.52f * L, -w * 0.38f, fz ),
			P( 0.52f * L, w * 0.38f, fz ), P( 0.33f * L, w, fz ), P( -0.5f * L, w * 0.84f, fz ),
		};
		b.Poly( ShipPart.Deck, outline, Vector3.Up );
		var under = outline.Select( p => p with { z = fz - 30 } ).ToList();
		for ( var i = 0; i < outline.Count; i++ )
		{
			var j = (i + 1) % outline.Count;
			b.Quad( ShipPart.Hull, outline[i], outline[j], under[j], under[i], P( 0, 0, fz - 100 ) );
		}

		b.Poly( ShipPart.Hull, under, -Vector3.Up );
		b.Box( ShipPart.Window, P( 0, w * 0.93f, fz - 60 ), P( L * 0.8f, 6, 40 ) );
		b.Box( ShipPart.Window, P( 0, -w * 0.93f, fz - 60 ), P( L * 0.8f, 6, 40 ) );

		// Markings, elevators.
		for ( var i = -6; i <= 6; i++ )
		{
			b.Box( ShipPart.Mark, P( i * L * 0.062f, 0, fz + 1.5f ), P( L * 0.034f, 16, 3 ) );
		}

		b.Box( ShipPart.Mark, P( 0.0f, w * 0.74f, fz + 1.5f ), P( L * 0.86f, 10, 3 ) );
		b.Box( ShipPart.Mark, P( 0.0f, -w * 0.52f, fz + 1.5f ), P( L * 0.86f, 10, 3 ) );
		b.Box( ShipPart.Funnel, P( 0.2f * L, w * 0.18f, fz + 2 ), P( 430, 360, 4 ) );
		b.Box( ShipPart.Funnel, P( -0.22f * L, w * 0.18f, fz + 2 ), P( 430, 360, 4 ) );

		// Island, starboard (-Y): tower, raked funnels and mast.
		var iy = -w * 0.7f;
		var top = Tower( b, 0.07f * L, iy, fz, 640, 250, 150, 130, 110 );
		b.Box( ShipPart.Funnel, P( 0.07f * L - 80, iy, top + 20 ), P( 160, 210, 36 ) );
		Mast( b, 0.07f * L - 130, iy, top + 34, 300, 0.1f );
		Funnel( b, -0.03f * L, iy - 20, fz, 82, 330, 0.06f, -0.16f );
		Funnel( b, -0.075f * L, iy - 20, fz, 74, 300, 0.06f, -0.16f );
		b.Box( ShipPart.Superstructure, P( -0.05f * L, iy, fz + 55 ), P( 800, 240, 110 ) );

		// Deck-edge gun sponsons.
		foreach ( var side in new[] { -1f, 1f } )
		{
			foreach ( var f in new[] { 0.3f, 0.08f, -0.14f, -0.36f } )
			{
				var wy = side * (w * (f > 0.25f ? 0.97f : 1.0f) + 10);
				b.Box( ShipPart.Superstructure, P( f * L, wy, fz - 22 ), P( 150, 70, 30 ) );
				AaMount( b, P( f * L, wy, fz - 4 ), 0, 100 );
				if ( f > 0.25f && side > 0 )
				{
					d.Muzzles.Add( b.ToShip( P( f * L + 120, wy, fz + 40 ) ) );
				}
			}
		}

		// Parked aircraft aft.
		for ( var i = 0; i < 4; i++ )
		{
			Aircraft( b, P( (-0.43f * L) + (i * 330), w * 0.5f, fz + 14 ), 0, 1.1f );
			Aircraft( b, P( (-0.4f * L) + (i * 330), -w * 0.18f, fz + 14 ), 0, 1.1f );
		}

		for ( var i = 0; i < 3; i++ )
		{
			Aircraft( b, P( (0.07f * L) + (i * -330) - 350, w * 0.5f, fz + 14 ), 0, 1.1f );
		}

		d.DeckZ = _ => fz + 3f;
		d.DeckHalf = _ => w * 0.8f;
		d.HullTop = 190f;
		d.SideY = ( x, z ) => h.SideY( x, MathF.Min( z, 150 ) );
		return d;
	}

	private static Design Cruiser( ShipMeshBuilder b )
	{
		var h = Hull( 3, 8.6f, 165f, 210f, 0.38f, 0.2f );
		h.Build( b );
		var d = DesignOf( h, 3 );
		var L = h.L;
		float Z( float f ) => h.DeckZ( f * L );

		d.Muzzles.Add( Turret( b, P( 0.3f * L, 0, Z( 0.3f ) ), 0, 300, 3, 520, 15, 20, 8 ) );
		d.Muzzles.Add( Turret( b, P( 0.19f * L, 0, Z( 0.19f ) ), 0, 290, 3, 500, 14, 88, 8 ) );
		Turret( b, P( -0.3f * L, 0, Z( -0.3f ) ), 180, 300, 3, 520, 15, 20, 8 );

		var top = Tower( b, 0.085f * L, 0, Z( 0.085f ), 400, 230, 130, 105, 85 );
		b.Box( ShipPart.Funnel, P( 0.085f * L - 40, 0, top + 14 ), P( 110, 140, 26 ) );
		Mast( b, 0.085f * L - 90, 0, top + 24, 230, 0.1f );
		Funnel( b, -0.01f * L, 0, Z( -0.01f ), 72, 270, 0.12f );
		Funnel( b, -0.09f * L, 0, Z( -0.09f ), 68, 250, 0.12f );
		Mast( b, -0.17f * L, 0, Z( -0.17f ), 330, 0.06f );

		foreach ( var side in new[] { -1f, 1f } )
		{
			Boat( b, P( -0.05f * L, side * 175, Z( -0.05f ) + 40 ), 0, 250 );
			AaMount( b, P( 0.0f * L + 250, side * 120, Z( 0 ) + 5 ), 0, 80 );
			AaMount( b, P( -0.13f * L, side * 130, Z( -0.13f ) + 5 ), 0, 80 );
			Turret( b, P( 0.12f * L, side * (h.DeckHalf( 0.12f * L ) - 70), Z( 0.12f ) ), side > 0 ? 90 : -90, 110, 2, 150, 5, 0, 12 );
		}

		Aircraft( b, P( -0.2f * L, 0, Z( -0.2f ) + 12 ), 0, 0.85f );
		return d;
	}

	/// <summary>A small sub hunter: a long forecastle, a low quarterdeck with depth charges, one funnel, a tall mast (tools/blender/frigate.py).</summary>
	private static Design Frigate( ShipMeshBuilder b )
	{
		const int cells = 3;
		const float len = cells * CellSize * HullShare;
		var h = new ShipHull
		{
			L = len, B = len / 8.8f, Freeboard = 118f, Draft = 180f, BowRise = 0.35f, BowFlare = 0.24f, Transom = 0.7f,
			Step = 62f, StepAt = 1f / 3f,
		};
		h.Build( b );
		var d = DesignOf( h, cells );

		var z = h.DeckZ( 0 ) + 58;
		d.Muzzles.Add( Turret( b, P( 1290, 0, h.DeckZ( 1290 ) ), 0, 190, 1, 330, 12, 12, 7 ) );
		Turret( b, P( -900, 0, h.DeckZ( -900 ) + 74 ), 180, 170, 1, 290, 11, 10, 7 );
		b.Box( ShipPart.Superstructure, P( 180, 0, z - 32 ), P( 1240, 224, 64 ) );
		b.Box( ShipPart.Superstructure, P( -873, 0, h.DeckZ( -900 ) + 36 ), P( 334, 200, 76 ) );
		Tower( b, 570, 0, z, 380, 200, 76, 82, 62 );
		Mast( b, 250, 0, z, 870 );
		Funnel( b, -40, 0, z, 92, 330, 0.12f );
		AaMount( b, P( -340, 0, z ), 180, 130 );

		// Depth charges: two racks over the stern, throwers along the sides.
		foreach ( var side in new[] { -1f, 1f } )
		{
			b.Box( ShipPart.Funnel, P( -1795, side * 64, h.DeckZ( -1795 ) + 40 ), P( 470, 60, 44 ) );
			Boat( b, P( -90, side * 172, h.DeckZ( -90 ) + 6 ), 0, 240 );
			foreach ( var x in new[] { -1140f, -1270f, -1400f, -1530f } )
			{
				var y = side * (h.DeckHalf( x ) - 60);
				b.Frustum( ShipPart.Funnel, P( x - 28, y, h.DeckZ( x ) + 60 ), P( x + 28, y, h.DeckZ( x ) + 60 ), 20, 20, 8 );
				b.Frustum( ShipPart.Turret, P( x, y, h.DeckZ( x ) ), P( x, y, h.DeckZ( x ) + 44 ), 16, 13, 8 );
			}
		}

		return d;
	}

	private static Design Destroyer( ShipMeshBuilder b )
	{
		var h = Hull( 2, 9f, 125f, 170f, 0.45f, 0.24f, 0.62f, 0.5f );
		h.Build( b );
		var d = DesignOf( h, 2 );
		var L = h.L;
		float Z( float f ) => h.DeckZ( f * L );

		d.Muzzles.Add( Turret( b, P( 0.32f * L, 0, Z( 0.32f ) ), 0, 170, 1, 270, 9, 8, 8 ) );
		d.Muzzles.Add( Turret( b, P( 0.215f * L, 0, Z( 0.215f ) ), 0, 165, 1, 260, 9, 58, 8 ) );
		Turret( b, P( -0.31f * L, 0, Z( -0.31f ) ), 180, 170, 1, 270, 9, 10, 8 );
		Turret( b, P( -0.22f * L, 0, Z( -0.22f ) ), 180, 160, 1, 250, 9, 55, 8 );

		var top = Tower( b, 0.1f * L, 0, Z( 0.1f ), 270, 150, 100, 75 );
		Mast( b, 0.1f * L - 50, 0, top + 6, 220, 0.12f );
		Funnel( b, 0.0f * L, 0, Z( 0 ), 44, 190, 0.14f );
		Funnel( b, -0.085f * L, 0, Z( -0.085f ), 42, 180, 0.14f );

		// Torpedo tubes (a quad mount on the centreline), depth-charge racks aft.
		b.Box( ShipPart.Turret, P( -0.155f * L, 0, Z( -0.155f ) + 20 ), P( 150, 150, 36 ) );
		for ( var k = 0; k < 4; k++ )
		{
			var yy = (k - 1.5f) * 34f;
			b.Frustum( ShipPart.Funnel, P( -0.155f * L - 120, yy, Z( -0.155f ) + 50 ), P( -0.155f * L + 120, yy, Z( -0.155f ) + 50 ), 13, 13, 8 );
		}

		foreach ( var side in new[] { -1f, 1f } )
		{
			b.Frustum( ShipPart.Funnel, P( -0.44f * L, side * 50, Z( -0.44f ) + 12 ), P( -0.44f * L, side * 50, Z( -0.44f ) + 42 ), 16, 16, 8 );
			AaMount( b, P( 0.045f * L, side * 55, Z( 0.045f ) ), 0, 70 );
		}

		return d;
	}

	private static Design Submarine( ShipMeshBuilder b )
	{
		var cells = 3;
		var len = cells * CellSize * HullShare;
		var r = len / 11f * 0.5f;
		var axisZ = -r * 0.62f;

		float Radius( float s )
		{
			if ( s < 0.28f )
			{
				return r * (0.1f + (0.9f * MathF.Sin( s / 0.28f * MathF.PI * 0.5f )));
			}

			if ( s > 0.86f )
			{
				var t = (s - 0.86f) / 0.14f;
				return r * MathF.Max( 0.06f, MathF.Sqrt( MathF.Max( 0f, 1f - (t * t) ) ) );
			}

			return r;
		}

		// Cigar hull as a revolve about the long axis.
		const int stations = 36, segs = 16;
		var grid = new Vector3[stations + 1, segs + 1];
		for ( var i = 0; i <= stations; i++ )
		{
			var s = i / (float)stations;
			var x = (-len * 0.5f) + (s * len);
			for ( var j = 0; j <= segs; j++ )
			{
				var a = MathF.Tau * j / segs;
				grid[i, j] = new Vector3( x, MathF.Cos( a ) * Radius( s ), axisZ + (MathF.Sin( a ) * Radius( s )) );
			}
		}

		b.Skin( grid, j => j is >= 4 and <= 6 ? ShipPart.Hull : (j > 8 ? ShipPart.Boot : ShipPart.Hull), i => new Vector3( grid[i, 0].x, 0, axisZ ) );
		var topZ = axisZ + r;

		// Casing (deck), conning tower, periscopes, deck gun, planes and rudder.
		b.Box( ShipPart.Deck, P( 0.02f * len, 0, topZ + 1 ), P( len * 0.72f, r * 0.8f, 8 ) );
		b.Push( P( 0.06f * len, 0, topZ ), Rotation.Identity );
		b.Prism( ShipPart.Superstructure, new List<Vector2> { new( -240, 0 ), new( 250, 0 ), new( 170, 190 ), new( -170, 190 ) }, -r * 0.34f, r * 0.34f );
		b.Box( ShipPart.Window, P( 160, 0, 120 ), P( 4, r * 0.5f, 34 ) );
		b.Frustum( ShipPart.Funnel, P( -40, 20, 190 ), P( -40, 20, 330 ), 6, 4, 6, false );
		b.Frustum( ShipPart.Funnel, P( 60, -20, 190 ), P( 60, -20, 280 ), 5, 3.5f, 6, false );
		b.Pop();

		var d = new Design { Cells = cells, L = len, Beam = r * 2f, HullTop = r * 0.8f, Freeboard = _ => topZ + 8 };
		d.Muzzles.Add( Turret( b, P( 0.27f * len, 0, topZ + 8 ), 0, 120, 1, 190, 7, 0, 6 ) );
		Turret( b, P( -0.2f * len, 0, topZ + 8 ), 180, 70, 1, 90, 5, 0, 6 );
		b.Box( ShipPart.Hull, P( -0.47f * len, 0, axisZ ), P( 260, 14, r * 2.4f ) );
		b.Box( ShipPart.Hull, P( -0.45f * len, 0, axisZ ), P( 230, r * 3.4f, 12 ) );
		b.Box( ShipPart.Hull, P( 0.3f * len, 0, axisZ + (r * 0.2f) ), P( 120, r * 2.6f, 8 ) );
		d.DeckZ = _ => topZ + 8;
		d.DeckHalf = _ => r * 0.4f;
		d.SideY = ( x, z ) =>
		{
			var rad = Radius( Math.Clamp( (x + (len * 0.5f)) / len, 0f, 1f ) );
			var dz = MathF.Min( z - axisZ, rad * 0.98f );
			return MathF.Sqrt( MathF.Max( 4f, (rad * rad) - (dz * dz) ) );
		};

		// The modelled boat's casing (deck_half, casing and wall in tools/blender/submarine.py): wider than the pressure hull above the water
		// and at both ends, where the hull itself runs below the surface.
		d.Modelled = m =>
		{
			float DeckHalf( float x ) => x > 900f ? MathF.Max( 4f, 88f * (1f - MathF.Pow( (x - 900f) / 1150f, 2.8f )) )
				: x < -900f ? 88f * (1f - (0.72f * MathF.Pow( (-900f - x) / 1060f, 2.2f ))) : 88f;
			var pressureHull = m.SideY;
			m.DeckHalf = DeckHalf;
			m.HullTop = topZ;
			m.SideDamageReach = 1500f;
			m.SideY = ( x, z ) =>
			{
				var half = DeckHalf( Math.Clamp( x, -1960f, 2050f ) );
				var rad = Radius( Math.Clamp( (x + (len * 0.5f)) / len, 0f, 1f ) );
				var foot = MathF.Min( half + 7f, rad * 0.8f );
				var footZ = MathF.Min( topZ - 1f, axisZ + MathF.Sqrt( (rad * rad) - (foot * foot) ) - 7f );
				var casing = half + ((foot - half) * Math.Clamp( (topZ + 1f - z) / (topZ + 1f - footZ), 0f, 1f ));
				return x is < -1960f or > 2050f || z < footZ ? pressureHull( x, z ) : MathF.Max( pressureHull( x, z ), casing );
			};
		};
		return d;
	}

	// ------------------------------------------------------------------ damage

	/// <summary>
	/// Damage of one cell slot: a sooty, holed deck patch plus a breach with a soot streak and torn plating on one side of the hull.
	/// Slots run stern to bow.
	/// </summary>
	private static void Damage( ShipMeshBuilder b, Design d, int slot, Random rng )
	{
		var x = ((slot + 0.5f) - (d.Cells * 0.5f)) * CellSize;
		var side = slot % 2 == 0 ? 1f : -1f;

		// Deck: soot halo with a ragged hole inside.
		var rx = CellSize * 0.2f;
		var ry = MathF.Min( d.DeckHalf( x ) * 0.8f, CellSize * 0.16f );
		var yc = (float)(rng.NextDouble() - 0.5) * d.DeckHalf( x ) * 0.3f;
		List<Vector3> Ring( float kx, float ky, float lift, int n, float lo )
		{
			var pts = new List<Vector3>();
			for ( var k = 0; k < n; k++ )
			{
				var a = MathF.Tau * k / n;
				var rad = lo + ((float)rng.NextDouble() * (1f - lo));
				var px = x + (MathF.Cos( a ) * rx * kx * rad);
				pts.Add( new Vector3( px, yc + (MathF.Sin( a ) * ry * ky * rad), d.DeckZ( px ) + lift ) );
			}

			return pts;
		}

		b.Poly( ShipPart.Scorch, Ring( 1.25f, 1.2f, 3f, 12, 0.7f ), Vector3.Up );
		b.Poly( ShipPart.Breach, Ring( 0.62f, 0.6f, 5f, 9, 0.6f ), Vector3.Up );
		for ( var k = 0; k < 4; k++ )
		{
			var a = ((float)rng.NextDouble() * MathF.Tau);
			var px = x + (MathF.Cos( a ) * rx * 0.5f);
			var py = yc + (MathF.Sin( a ) * ry * 0.5f);
			var tilt = Rotation.From( ((float)rng.NextDouble() - 0.5f) * 50f, (float)rng.NextDouble() * 180f, ((float)rng.NextDouble() - 0.5f) * 50f );
			b.Box( ShipPart.Scorch, new Vector3( px, py, d.DeckZ( px ) + 14f ), new Vector3( 90f + ((float)rng.NextDouble() * 80f), 20f, 32f ), tilt );
		}

		x = Math.Clamp( x, -d.SideDamageReach, d.SideDamageReach );

		// Hull side: soot halo, hole, streak up to the rail, torn plating bent outward.
		var top = d.HullTop;
		var zc = top * 0.5f;
		var bx = CellSize * 0.15f;
		var bz = MathF.Max( top * 0.36f, 36f );
		Vector3 Hp( float px, float pz, float out_ ) => new( px, side * (d.SideY( px, pz ) + d.SideDamageLift + out_), pz );
		List<Vector3> Hole( float k, float outward, int n, float lo )
		{
			var pts = new List<Vector3>();
			for ( var i = 0; i < n; i++ )
			{
				var a = MathF.Tau * i / n;
				var rad = lo + ((float)rng.NextDouble() * (1f - lo));
				var px = x + (MathF.Cos( a ) * bx * k * rad);
				var pz = Math.Clamp( zc + (MathF.Sin( a ) * bz * k * rad), 6f, top - 4f );
				pts.Add( Hp( px, pz, outward ) );
			}

			return pts;
		}

		// A patch in rings from its middle outward, each point laid on the hull, so a curved side doesn't cut through it.
		void Patch( ShipPart part, List<Vector3> rim, float outward )
		{
			const int rings = 4;
			var mx = rim.Average( p => p.x );
			var mz = rim.Average( p => p.z );
			var inside = new Vector3( x, 0, zc );
			Vector3 At( Vector3 p, int ring ) => Hp( mx + ((p.x - mx) * ring / rings), mz + ((p.z - mz) * ring / rings), outward );
			for ( var i = 0; i < rim.Count; i++ )
			{
				var p = rim[i];
				var q = rim[(i + 1) % rim.Count];
				b.Tri( part, At( p, 0 ), At( p, 1 ), At( q, 1 ), inside );
				for ( var ring = 1; ring < rings; ring++ )
				{
					b.Quad( part, At( p, ring ), At( p, ring + 1 ), At( q, ring + 1 ), At( q, ring ), inside );
				}
			}
		}

		var n = new Vector3( 0, side, 0 );
		Patch( ShipPart.Scorch, Hole( 1.5f, 3f, 12, 0.7f ), 3f );
		var sx = bx * 0.5f;
		var za = zc + (bz * 0.6f);
		var zb = top * 0.99f;
		b.Poly( ShipPart.Scorch, new List<Vector3>
		{
			Hp( x - sx, za, 3f ), Hp( x + sx, za, 3f ), Hp( x + (sx * 0.45f), zb, 3f ), Hp( x - (sx * 0.45f), zb, 3f ),
		}, n );
		Patch( ShipPart.Breach, Hole( 0.85f, 7f, 9, 0.6f ), 7f );
		for ( var k = 0; k < 4; k++ )
		{
			var a = ((float)rng.NextDouble() * 0.5f) + (k * MathF.PI * 0.5f);
			var px = x + (MathF.Cos( a ) * bx * 0.8f);
			var pz = Math.Clamp( zc + (MathF.Sin( a ) * bz * 0.8f), 8f, top - 6f );
			var tipX = px + (MathF.Cos( a ) * 70f * (0.5f + (float)rng.NextDouble()));
			var tipZ = Math.Clamp( pz + (MathF.Sin( a ) * 40f), 6f, top );
			b.Tri( ShipPart.Scorch, Hp( px - 28f, pz, 5f ), Hp( px + 28f, pz, 5f ), Hp( tipX, tipZ, 28f ), new Vector3( 0, 0, zc ) );
		}
	}
}
