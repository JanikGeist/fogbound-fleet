namespace Schiffe.Presentation;

/// <summary>
/// The Archipelago's lighthouse (M6), built in code: a stone plinth, a keeper's house with a red roof, a tapering tower in red and
/// white bands, a gallery with a railing, and a lantern room with a roof (its glass is a separate glowing model, see <see cref="AddLantern"/>).
/// About 0.8 of a cell tall and slim (radius 0.06 cell), so it hides the least of the grid behind it. Presentation only.
/// </summary>
internal static class LighthouseModel
{
	private static readonly Color Stone = new( 0.55f, 0.53f, 0.50f );
	private static readonly Color White = new( 0.88f, 0.87f, 0.84f );
	private static readonly Color Red = new( 0.70f, 0.17f, 0.15f );
	private static readonly Color Dark = new( 0.17f, 0.17f, 0.18f );

	/// <summary>Adds the tower and house standing on <paramref name="at"/> (local, ground height) and returns the lantern centre.</summary>
	public static Vector3 Build( IslandMeshBuilder m, Vector3 at, float cs, Vector3 axisA, Vector3 axisB )
	{
		var u = cs / 1600f; // sizes below are for the 1,600-unit cell
		var z = at - (Vector3.Up * 12f * u);

		m.Cylinder( Stone, z, 150f * u, 70f * u, 130f * u, 14 ); // plinth
		z += Vector3.Up * 70f * u;

		// Keeper's house beside the tower, aligned with the cell axes.
		var house = at + (axisA * 190f * u) + (axisB * -30f * u);
		m.Box( White, house + (Vector3.Up * 38f * u), new Vector3( 170f, 120f, 76f ) * u, MathF.Atan2( axisA.y, axisA.x ) * 180f / MathF.PI );
		m.Roof( Red, house + (Vector3.Up * 76f * u), new Vector2( 200f, 140f ) * u, 54f * u );

		// Tower: three tapering bands, red / white / red, 150 → 90 radius over 540 units.
		float[] radii = { 105f, 92f, 80f, 68f };
		Color[] bands = { Red, White, Red };
		for ( var i = 0; i < 3; i++ )
		{
			m.Cylinder( bands[i], z, radii[i] * u, 180f * u, radii[i + 1] * u, 16, false );
			z += Vector3.Up * 180f * u;
		}

		// Gallery: a wider deck, a thin dark railing.
		m.Cylinder( Dark, z, 118f * u, 14f * u, 118f * u, 16 );
		m.Cylinder( Dark, z + (Vector3.Up * 14f * u), 112f * u, 40f * u, 112f * u, 16, false );
		z += Vector3.Up * 14f * u;
		var lamp = z + (Vector3.Up * 38f * u);

		// Lantern room base, then the roof and finial. The glass itself is AddLantern's glowing model.
		m.Cylinder( Dark, z, 56f * u, 14f * u, 56f * u, 12 );
		m.Cylinder( Dark, z + (Vector3.Up * 76f * u), 64f * u, 12f * u, 64f * u, 12 );
		m.Cone( Red, z + (Vector3.Up * 88f * u), 66f * u, 70f * u, 12 );
		m.Cylinder( Dark, z + (Vector3.Up * 156f * u), 6f * u, 28f * u, 3f * u, 6 );
		return lamp;
	}

	/// <summary>
	/// A harbour light (Atoll): a slim white tower with a green band and a small lantern, about half the lighthouse's height, on a
	/// concrete foot. Returns the lantern centre for <see cref="AddLantern"/> at scale 0.55.
	/// </summary>
	public static Vector3 Beacon( IslandMeshBuilder m, Vector3 at, float cs )
	{
		var u = cs / 1600f;
		var green = new Color( 0.16f, 0.42f, 0.24f );
		var z = at - (Vector3.Up * 12f * u);
		m.Cylinder( Stone, z, 80f * u, 50f * u, 72f * u, 12 );
		z += Vector3.Up * 50f * u;
		m.Cylinder( White, z, 50f * u, 220f * u, 40f * u, 12, false );
		z += Vector3.Up * 220f * u;
		m.Cylinder( green, z, 40f * u, 60f * u, 36f * u, 12, false );
		z += Vector3.Up * 60f * u;
		m.Cylinder( Dark, z, 60f * u, 8f * u, 60f * u, 12 ); // gallery
		z += Vector3.Up * 8f * u;
		var lamp = z + (Vector3.Up * 21f * u);
		m.Cylinder( Dark, z + (Vector3.Up * 42f * u), 36f * u, 7f * u, 36f * u, 10 );
		m.Cone( green, z + (Vector3.Up * 49f * u), 38f * u, 38f * u, 10 );
		return lamp;
	}

	/// <summary>Adds the glowing lantern glass (unlit, so it shows in every light) and a point light that comes up in dull weather.</summary>
	public static void AddLantern( GameObject parent, Vector3 lamp, float cs, float scale = 1f )
	{
		var u = cs / 1600f * scale;
		var m = new IslandMeshBuilder();
		m.Cylinder( new Color( 1f, 0.86f, 0.5f ), lamp - (Vector3.Up * 24f * u), 50f * u, 62f * u, 50f * u, 12, false );
		var material = Material.Create( "lighthouse_lamp", "shaders/standard.shader" );
		material.Set( "F_UNLIT", 1 );
		material.Set( "g_tColor", Texture.White ); // without a colour texture the glass showed the engine's magenta placeholder
		foreach ( var renderer in m.Build( parent, "Lighthouse glass", material, false ) )
		{
			renderer.Tint = new Color( 1f, 0.85f, 0.45f );
		}

		var go = new GameObject( true, "Lighthouse light" ) { Parent = parent };
		go.LocalPosition = lamp;
		var light = go.AddComponent<PointLight>();
		light.LightColor = new Color( 1f, 0.8f, 0.45f );
		light.Radius = cs * 1.4f * scale;
		light.Shadows = false;
		go.AddComponent<LighthouseLamp>().Light = light;
	}
}

/// <summary>The lantern's light follows the sky: dim in sunshine, brighter under a dark storm sky, and it breathes slowly (still with reduced motion).</summary>
internal sealed class LighthouseLamp : Component
{
	public PointLight Light { get; set; }

	private ConditionsDirector _conditions;

	protected override void OnUpdate()
	{
		if ( !Light.IsValid() )
		{
			return;
		}

		_conditions ??= Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		var dark = 1f - Math.Clamp( _conditions?.Daylight ?? 1f, 0f, 1f );
		var pulse = Schiffe.Game.SettingsStore.Current.ReduceMotion ? 1f : 0.85f + (0.15f * MathF.Sin( Time.Now * 1.4f ));
		Light.LightColor = new Color( 1f, 0.8f, 0.45f ) * (0.15f + (1.6f * dark)) * pulse;
	}
}
