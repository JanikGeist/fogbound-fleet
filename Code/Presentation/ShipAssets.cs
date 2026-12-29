namespace Schiffe.Presentation;

/// <summary>
/// Ships modelled in Blender (ADR-0029, <c>tools/blender/</c>): one model per <see cref="ShipPart"/> under <c>models/ships/&lt;class&gt;/</c>,
/// all sharing one baked paint texture (planks, plates, dirt, worn edges on neutral grey) that the livery tints. A class without assets
/// stays procedural.
/// </summary>
internal static class ShipAssets
{
	/// <summary>
	/// Linear factor on the livery colours that puts a modelled ship at the brightness of the procedural ones (whose default material is a
	/// mid grey), given the grey the detail is baked on (BAKE_BASE in tools/blender/shipkit.py). Tuned in a fleet line-up.
	/// </summary>
	public const float TintGain = 0.7f;

	private static readonly ShipPart[] Parts =
	{
		ShipPart.Hull, ShipPart.Boot, ShipPart.Deck, ShipPart.Superstructure, ShipPart.Turret, ShipPart.Funnel, ShipPart.Window, ShipPart.Mark,
	};

	/// <summary>
	/// The modelled classes: their forward muzzles (the RESULT line of tools/blender/ship.sh) and how far a breach stands off the hull side
	/// to clear plating that stands proud of it. (Code rather than a static table: a table would keep its old rows through a hotload.)
	/// </summary>
	private static (Vector3[] Muzzles, float SideLift)? Info( string classId ) => classId switch
	{
		"battleship" => (new Vector3[] { new( 2635, 0, 381 ), new( 1975, 0, 449 ) }, 10f), // the armour belt stands 9 proud
		"battlecruiser" => (new Vector3[] { new( 2434, 0, 357 ), new( 1884, 0, 427 ) }, 9f), // armour belt, 8 proud
		"carrier" => (new Vector3[] { new( 2882, 636, 426 ), new( 2882, -636, 426 ) }, 10f), // twin mounts port and starboard; armour belt
		"cruiser" => (new Vector3[] { new( 1798, 0, 286 ), new( 1333, 0, 355 ) }, 7f),
		"frigate" => (new Vector3[] { new( 1685, 0, 320 ) }, 7f), // one light gun; a rubbing strake along the forecastle
		"destroyer" => (new Vector3[] { new( 1162, 0, 237 ), new( 882, 0, 303 ) }, 4f),
		"submarine" => (new Vector3[] { new( 1350, 0, 195 ) }, 4f),
		_ => null,
	};

	/// <summary>Muzzles of the forward guns, forward-most first.</summary>
	public static Vector3[] Muzzles( string classId ) => Info( classId )?.Muzzles ?? System.Array.Empty<Vector3>();

	/// <summary>Where a class carries its scout, ready on the catapult (origin of the floatplane model, ship space) and the way it points; null without one.</summary>
	public static (Vector3 Position, float Yaw)? Catapult( string classId ) => classId == "cruiser" ? (new Vector3( -692, 0, 287 ), -62f) : null; // tools/blender/cruiser.py

	/// <summary>
	/// Aircraft parked on deck (ship space, wheels on the ground, yaw in degrees): on the bow with their wings spread, amidships and on the
	/// after lift folded. The middle of the flight deck stays free for the air strike to take off (<see cref="OrderStep"/>).
	/// </summary>
	public static (float X, float Y, float Yaw, bool Folded)[] DeckPark( string classId ) => classId != "carrier"
		? System.Array.Empty<(float, float, float, bool)>()
		: new[]
		{
			(2130f, 415f, -38f, false), (2420f, 405f, -38f, false), (2710f, 330f, -38f, false),
			(2130f, -415f, 38f, false), (2420f, -405f, 38f, false), (2710f, -330f, 38f, false),
			(-420f, 430f, -60f, true), (-210f, 430f, -60f, true), (0f, 430f, -60f, true), (210f, 430f, -60f, true),
			(-1513f, 115f, 0f, true),
		};

	/// <summary>Height of the carrier's flight deck (FZ in tools/blender/carrier.py).</summary>
	public const float FlightDeck = 400f;

	/// <summary>How far breaches stand off the hull side.</summary>
	public static float SideLift( string classId ) => Info( classId )?.SideLift ?? 0f;

	/// <summary>The part models of a class, or null if it isn't modelled (or an asset is missing: then the procedural ship is drawn).</summary>
	public static Dictionary<ShipPart, Model> Load( string classId )
	{
		if ( Info( classId ) is null )
		{
			return null;
		}

		var result = new Dictionary<ShipPart, Model>();
		foreach ( var part in Parts )
		{
			var path = $"models/ships/{classId}/{classId}_{part.ToString().ToLowerInvariant()}.vmdl";
			var model = Model.Load( path );
			if ( model is null || model.IsError )
			{
				Log.Warning( $"Ship model missing: {path}; drawing the procedural {classId}." );
				return null;
			}

			result[part] = model;
		}

		return result;
	}
}
