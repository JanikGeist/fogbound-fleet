namespace Schiffe.Presentation;

/// <summary>
/// The effects of a shot (art direction §6, GDD §6.2), built from our own particle recipes at the 40 m scale: muzzle flash and smoke,
/// the water column and ring of a miss, the explosions of hits and sinkings, steam and the last boil of air. One per battlefield; it
/// only spawns short-lived children of the battlefield's effects root. The persistent ones (fire, buoys, wrecks) are components
/// created by <see cref="BattlefieldView"/> so they can be rebuilt from the boards.
/// </summary>
public sealed class ShotFx
{
	private readonly GameObject _root;

	/// <summary>Creates the effects spawner under <paramref name="root"/>.</summary>
	public ShotFx( GameObject root )
	{
		_root = root;
	}

	/// <summary>Muzzle flash and a smoke puff at a gun, pointing along <paramref name="direction"/>.</summary>
	public void Muzzle( Vector3 at, Vector3 direction, float duration, GunSize gun = GunSize.Medium )
	{
		var d = direction.WithZ( 0 ).Normal;
		var k = VfxMath.MuzzleSize( gun );
		Vfx.Spawn( _root, "Muzzle flash", at + (d * 150f), new Vfx.Spec
		{
			LifeMin = 0.10f,
			LifeMax = 0.24f,
			Size = 1400f * k,
			SizeCurve = new[] { (0f, 0.5f), (0.4f, 1f), (1f, 1.4f) },
			AlphaCurve = new[] { (0f, 1f), (1f, 0f) },
			Colors = new[] { new Color( 1f, 0.75f, 0.2f ), new Color( 0.95f, 0.35f, 0.02f ) },
			Additive = false, // saturated rather than additive: a pale flash vanishes on a sunlit sea
			Speed = 900f * k,
			Burst = 7,
			Radius = 90f,
			Max = 12,
		} );
		Vfx.Spawn( _root, "Muzzle smoke", at + (d * 250f), new Vfx.Spec
		{
			LifeMin = 1.4f,
			LifeMax = 2.6f,
			Size = 800f * k,
			SizeCurve = new[] { (0f, 0.5f), (1f, 2.2f) },
			AlphaCurve = new[] { (0f, 0f), (0.08f, 0.65f), (1f, 0f) },
			Colors = new[] { Vfx.Smoke( 0.82f ), Vfx.Smoke( 0.55f ) },
			Speed = 350f,
			Push = (d * 60f) + (Vector3.Up * 140f),
			Damping = 0.8f,
			Burst = 8,
			Radius = 140f,
			Max = 16,
		} );
		Flash( at, new Color( 1f, 0.7f, 0.35f ) * (6f * k), 2600f * k, MathF.Max( 0.15f, duration ) );
	}

	/// <summary>The water column of a shell that missed: a tall burst of spray (bigger than real), a foam bloom and a ring wave.</summary>
	public void WaterColumn( Vector3 at, float size = 1f )
	{
		var surface = at + (Vector3.Up * WaterSurface.Height( _root.Scene, at ));
		Vfx.Spawn( _root, "Water column", surface, new Vfx.Spec
		{
			LifeMin = 0.9f,
			LifeMax = 1.5f,
			Size = 680f * MathF.Sqrt( size ),
			SizeCurve = new[] { (0f, 0.6f), (0.5f, 1.2f), (1f, 1.6f) },
			AlphaCurve = new[] { (0f, 0f), (0.1f, 1f), (0.7f, 0.8f), (1f, 0f) },
			Colors = new[] { new Color( 1f, 1f, 1f ), new Color( 0.82f, 0.92f, 0.98f ) },
			Speed = 3000f * MathF.Sqrt( size ),
			Push = new Vector3( 0, 0, -1900f ),
			Damping = 0.25f,
			Burst = 64f * size,
			Radius = 170f * size,
			Max = (int)(96 * MathF.Max( 1f, size )),
			Cone = 16f,
		} );
		Vfx.Spawn( _root, "Splash foam", surface + (Vector3.Up * 40f), new Vfx.Spec
		{
			LifeMin = 0.9f,
			LifeMax = 1.6f,
			Size = 900f * size,
			SizeCurve = new[] { (0f, 0.4f), (1f, 2.2f) },
			AlphaCurve = new[] { (0f, 0f), (0.1f, 0.85f), (1f, 0f) },
			Colors = new[] { new Color( 0.95f, 0.98f, 1f ) },
			Speed = 1100f,
			Damping = 1.6f,
			Burst = 22,
			Radius = 240f,
			Max = 32,
		} );
		RingWave.Spawn( _root, surface, 1100f * size, 4600f * size, 1.5f, new Color( 0.97f, 0.99f, 1f, 0.95f ) );
		RingWave.Spawn( _root, surface, 500f * size, 2600f * size, 0.9f, new Color( 0.97f, 0.99f, 1f, 0.8f ) );
		Flash( at + (Vector3.Up * 600f), new Color( 0.7f, 0.85f, 1f ) * 1.5f, 2000f, 0.35f );
	}

	/// <summary>A hit: flash, fireball, debris and smoke.</summary>
	public void Explosion( Vector3 at, float size = 1f )
	{
		var p = at + (Vector3.Up * 150f);
		Vfx.Spawn( _root, "Flash core", p + (Vector3.Up * 120f), new Vfx.Spec
		{
			LifeMin = 0.12f,
			LifeMax = 0.24f,
			Size = 1700f * size,
			SizeCurve = new[] { (0f, 0.6f), (0.3f, 1f), (1f, 1.25f) },
			AlphaCurve = new[] { (0f, 1f), (1f, 0f) },
			Colors = new[] { new Color( 1f, 1f, 0.9f ), new Color( 1f, 0.8f, 0.4f ) },
			Additive = true,
			Burst = 3,
			Radius = 60f,
			Max = 4,
		} );
		Vfx.Spawn( _root, "Fireball", p, new Vfx.Spec
		{
			LifeMin = 0.55f,
			LifeMax = 1.0f,
			Size = 1600f * size,
			SizeCurve = new[] { (0f, 0.5f), (0.35f, 1.3f), (1f, 1.7f) },
			AlphaCurve = new[] { (0f, 1f), (0.55f, 0.85f), (1f, 0f) },
			Colors = new[] { new Color( 1f, 0.55f, 0.08f ), new Color( 0.9f, 0.2f, 0f ), new Color( 0.3f, 0.05f, 0.02f ) }, // opaque and saturated: additive orange goes cream on a sunlit sea
			Speed = 1000f * size,
			Push = new Vector3( 0, 0, 500f ),
			Damping = 1.4f,
			Burst = 18,
			Radius = 300f * size,
			Max = 32,
		} );
		Vfx.Spawn( _root, "Explosion smoke", p, new Vfx.Spec
		{
			LifeMin = 1.6f,
			LifeMax = 2.8f,
			Size = 1100f * size,
			SizeCurve = new[] { (0f, 0.5f), (1f, 2.3f) },
			AlphaCurve = new[] { (0f, 0f), (0.1f, 0.8f), (1f, 0f) },
			Colors = new[] { Vfx.Smoke( 0.16f ), Vfx.Smoke( 0.36f ) },
			Speed = 500f * size,
			Push = new Vector3( 120f, 0, 420f ),
			Damping = 0.9f,
			Burst = 12,
			Radius = 280f * size,
			Max = 24,
		} );
		Vfx.Spawn( _root, "Debris", p, new Vfx.Spec
		{
			LifeMin = 0.8f,
			LifeMax = 1.5f,
			Size = 230f,
			SizeCurve = new[] { (0f, 1f), (1f, 0.6f) },
			AlphaCurve = new[] { (0f, 1f), (0.8f, 1f), (1f, 0f) },
			Colors = new[] { Vfx.Smoke( 0.14f ), Vfx.Smoke( 0.3f ) },
			Speed = 2100f * size,
			Push = new Vector3( 0, 0, -1700f ),
			Burst = 24,
			Radius = 120f,
			Max = 32,
			Cone = 55f,
		} );
		Flash( p + (Vector3.Up * 300f), new Color( 1f, 0.55f, 0.2f ) * 11f, 4000f, 0.55f );
	}

	/// <summary>A secondary explosion on a sinking ship: a bigger fireball and a dark pall.</summary>
	public void Secondary( Vector3 at ) => Explosion( at, 1.35f );

	/// <summary>A burst of white steam where a ship's boilers let go.</summary>
	public void Steam( Vector3 at, float scale = 1f )
	{
		Vfx.Spawn( _root, "Steam", at + (Vector3.Up * 120f * scale), new Vfx.Spec
		{
			LifeMin = 1.2f,
			LifeMax = 2.2f,
			Size = 650f * scale,
			SizeCurve = new[] { (0f, 0.5f), (1f, 2.0f) },
			AlphaCurve = new[] { (0f, 0f), (0.15f, 0.6f), (1f, 0f) },
			Colors = new[] { new Color( 0.95f, 0.96f, 0.97f ) },
			Speed = 500f * scale,
			Push = new Vector3( 80f, 0, 360f ) * scale,
			Damping = 0.7f,
			Burst = 14,
			Radius = 200f * scale,
			Max = 20,
		} );
	}

	/// <summary>The last air of a sinking ship boiling to the surface: foam and a ring.</summary>
	public void Boil( Vector3 at )
	{
		var surface = at + (Vector3.Up * WaterSurface.Height( _root.Scene, at ));
		Vfx.Spawn( _root, "Air boil", surface + (Vector3.Up * 30f), new Vfx.Spec
		{
			LifeMin = 1.0f,
			LifeMax = 1.8f,
			Size = 560f,
			SizeCurve = new[] { (0f, 0.4f), (1f, 2.0f) },
			AlphaCurve = new[] { (0f, 0f), (0.1f, 0.6f), (1f, 0f) },
			Colors = new[] { new Color( 0.88f, 0.95f, 0.98f ) },
			Speed = 600f,
			Push = new Vector3( 0, 0, 220f ),
			Damping = 1.2f,
			Burst = 16,
			Radius = 420f,
			Max = 24,
		} );
		RingWave.Spawn( _root, surface, 700f, 3000f, 1.6f, new Color( 0.85f, 0.95f, 1f, 0.6f ) );
	}

	/// <summary>A shell into an island: earth (or snow) thrown up in a fan, and a low cloud of dust rolling out.</summary>
	public void GroundBurst( Vector3 at, bool ice, float size = 1f )
	{
		var dark = ice ? new Color( 0.80f, 0.88f, 0.95f ) : new Color( 0.20f, 0.15f, 0.10f );
		var pale = ice ? new Color( 0.96f, 0.98f, 1f ) : new Color( 0.52f, 0.44f, 0.33f );
		Vfx.Spawn( _root, "Earth", at + (Vector3.Up * 60f), new Vfx.Spec
		{
			LifeMin = 0.8f,
			LifeMax = 1.5f,
			Size = 520f * size,
			SizeCurve = new[] { (0f, 0.5f), (0.4f, 1f), (1f, 1.3f) },
			AlphaCurve = new[] { (0f, 0f), (0.06f, 1f), (0.7f, 0.85f), (1f, 0f) },
			Colors = new[] { dark, pale },
			Speed = 2300f * MathF.Sqrt( size ),
			Push = new Vector3( 0, 0, -2000f ),
			Damping = 0.3f,
			Burst = 44,
			Radius = 150f * size,
			Max = 64,
			Cone = 32f,
		} );
		Vfx.Spawn( _root, "Dust", at + (Vector3.Up * 120f), new Vfx.Spec
		{
			LifeMin = 1.6f,
			LifeMax = 3f,
			Size = 780f * size,
			SizeCurve = new[] { (0f, 0.4f), (1f, 2.3f) },
			AlphaCurve = new[] { (0f, 0f), (0.2f, 0.4f), (1f, 0f) },
			Colors = new[] { pale },
			Speed = 700f * size,
			Push = new Vector3( 100f, 40f, 110f ),
			Damping = 1.5f,
			Burst = 14,
			Radius = 260f * size,
			Max = 20,
		} );
	}

	/// <summary>A wreck on land smoking for some seconds.</summary>
	public void Smoulder( Vector3 at ) => Vfx.Spawn( _root, "Smoulder", at + (Vector3.Up * 250f), new Vfx.Spec
	{
		LifeMin = 2f,
		LifeMax = 3.2f,
		Size = 480f,
		SizeCurve = new[] { (0f, 0.5f), (1f, 2.4f) },
		AlphaCurve = new[] { (0f, 0f), (0.25f, 0.6f), (1f, 0f) },
		Colors = new[] { Vfx.Smoke( 0.12f ), Vfx.Smoke( 0.34f ) },
		Speed = 90f,
		Push = new Vector3( 150f, 70f, 280f ),
		Damping = 0.5f,
		Rate = 6f,
		Duration = 8f,
		Radius = 160f,
		Max = 32,
	} );

	/// <summary>A sea mine: a blast and a wall of water far bigger than a shell's.</summary>
	public void MineBlast( Vector3 at )
	{
		Explosion( at, 1.15f );
		WaterColumn( at, 1.7f );
		Flash( at + (Vector3.Up * 500f), new Color( 1f, 0.75f, 0.45f ) * 12f, 6000f, 0.7f );
	}

	/// <summary>A torpedo going off in a net: the blast stays under water and lifts a dome of foam.</summary>
	public void NetCatch( Vector3 at )
	{
		WaterColumn( at, 0.75f );
		Boil( at );
		Flash( at + (Vector3.Up * 200f), new Color( 0.75f, 1f, 0.95f ) * 5f, 3200f, 0.5f );
	}

	/// <summary>Seconds between two pings of a listening post, as in its sound (<c>listening_ping</c> in tools/audio-process.py).</summary>
	private const float PingInterval = 1.4f;

	/// <summary>A listening post hears something: three pings, each with rings that run out over the water around it. About 5.5 s.</summary>
	public void Ping( Vector3 at )
	{
		var tint = new Color( 1.1f, 2.6f, 2.3f, 1f ); // brighter than foam, or the waves swallow it
		var water = at.WithZ( 0f );
		for ( var i = 0; i < 3; i++ )
		{
			var fade = tint.WithAlpha( 1f - (0.2f * i) );
			RingWave.Spawn( _root, water, 1000f, 11000f, 2.8f, fade, i * PingInterval );
			RingWave.Spawn( _root, water, 500f, 7000f, 2.8f, fade, i * PingInterval );
		}

		Flash( at + (Vector3.Up * 400f), new Color( 0.5f, 1f, 0.9f ) * 5f, 3000f, 1f );
	}

	/// <summary>A jamming station drowns out the radio: quick short rings over the water, crowded where a listening post's ping is calm.</summary>
	public void Jam( Vector3 at )
	{
		var water = at.WithZ( 0f );
		for ( var i = 0; i < 9; i++ )
		{
			RingWave.Spawn( _root, water, 700f, i % 3 == 0 ? 8200f : 4600f, 1.3f, new Color( 2.6f, 1.9f, 0.7f, i % 3 == 0 ? 1f : 0.6f ), i * 0.32f );
		}
	}

	/// <summary>An electric spark: a blue-white wink that throws a few glowing beads.</summary>
	public void Spark( Vector3 at )
	{
		Vfx.Spawn( _root, "Spark", at, new Vfx.Spec
		{
			LifeMin = 0.07f,
			LifeMax = 0.16f,
			Size = 300f,
			AlphaCurve = new[] { (0f, 1f), (1f, 0f) },
			Colors = new[] { new Color( 0.7f, 0.88f, 1f ) * Vfx.LightStrength },
			Additive = true,
			Burst = 2,
			Radius = 15f,
			Max = 3,
		} );
		Vfx.Spawn( _root, "Spark beads", at, new Vfx.Spec
		{
			LifeMin = 0.25f,
			LifeMax = 0.5f,
			Size = 38f,
			AlphaCurve = new[] { (0f, 1f), (0.6f, 0.9f), (1f, 0f) },
			Colors = new[] { new Color( 0.8f, 0.92f, 1f ), new Color( 1f, 0.75f, 0.4f ) },
			Additive = true,
			Speed = 650f,
			Push = new Vector3( 0, 0, -900f ),
			Burst = 7,
			Radius = 10f,
			Max = 10,
		} );
		Flash( at, new Color( 0.6f, 0.8f, 1f ) * 3f, 1500f, 0.14f );
	}

	/// <summary>The decoy hulk blown apart: planks fly, dust of dry timber hangs over the foam.</summary>
	public void Splinters( Vector3 at )
	{
		Vfx.Spawn( _root, "Planks", at + (Vector3.Up * 160f), new Vfx.Spec
		{
			LifeMin = 1f,
			LifeMax = 1.9f,
			Size = 90f,
			AlphaCurve = new[] { (0f, 1f), (0.85f, 1f), (1f, 0f) },
			Colors = new[] { new Color( 0.42f, 0.31f, 0.2f ), new Color( 0.26f, 0.19f, 0.13f ) },
			Speed = 1900f,
			Push = new Vector3( 0, 0, -1500f ),
			Burst = 34,
			Radius = 170f,
			Max = 44,
			Cone = 50f,
			Stretch = true,
			StretchSeconds = 0.12f,
		} );
		Vfx.Spawn( _root, "Timber dust", at + (Vector3.Up * 200f), new Vfx.Spec
		{
			LifeMin = 1.4f,
			LifeMax = 2.6f,
			Size = 620f,
			SizeCurve = new[] { (0f, 0.4f), (1f, 2f) },
			AlphaCurve = new[] { (0f, 0f), (0.15f, 0.5f), (1f, 0f) },
			Colors = new[] { new Color( 0.55f, 0.46f, 0.34f ) },
			Speed = 520f,
			Push = new Vector3( 90f, 40f, 130f ),
			Damping = 1.2f,
			Burst = 12,
			Radius = 230f,
			Max = 16,
		} );
	}

	/// <summary>One glowing round of an anti-air gun.</summary>
	public void Tracer( Vector3 from, Vector3 to ) => TracerRound.Spawn( _root, from, to );

	/// <summary>An anti-air shell going off in the sky: a wink and a dark puff that hangs there.</summary>
	public void Flak( Vector3 at )
	{
		Vfx.Spawn( _root, "Flak wink", at, new Vfx.Spec
		{
			LifeMin = 0.08f,
			LifeMax = 0.14f,
			Size = 800f,
			AlphaCurve = new[] { (0f, 1f), (1f, 0f) },
			Colors = new[] { new Color( 1f, 0.8f, 0.4f ) },
			Additive = true,
			Burst = 2,
			Radius = 20f,
			Max = 4,
		} );
		Vfx.Spawn( _root, "Flak puff", at, new Vfx.Spec
		{
			LifeMin = 1.3f,
			LifeMax = 2.2f,
			Size = 520f,
			SizeCurve = new[] { (0f, 0.5f), (0.15f, 1f), (1f, 1.9f) },
			AlphaCurve = new[] { (0f, 0f), (0.05f, 0.85f), (1f, 0f) },
			Colors = new[] { Vfx.Smoke( 0.1f ), Vfx.Smoke( 0.3f ) },
			Speed = 260f,
			Damping = 2f,
			Burst = 6,
			Radius = 130f,
			Max = 8,
		} );
	}

	/// <summary>The smoke and flame behind a falling plane; the plane moves it and stops it.</summary>
	public GameObject BurningTrail( Vector3 at ) => Vfx.Spawn( _root, "Burning plane", at, new Vfx.Spec
	{
		LifeMin = 0.9f,
		LifeMax = 1.7f,
		Size = 400f,
		SizeCurve = new[] { (0f, 0.6f), (0.2f, 1f), (1f, 2.6f) },
		AlphaCurve = new[] { (0f, 0.9f), (0.3f, 0.75f), (1f, 0f) },
		Colors = new[] { new Color( 1f, 0.5f, 0.08f ), Vfx.Smoke( 0.12f ), Vfx.Smoke( 0.22f ), Vfx.Smoke( 0.32f ) },
		Speed = 60f,
		Push = new Vector3( 40f, 0f, 120f ),
		Damping = 1f,
		Rate = 70f,
		Loop = true,
		Radius = 40f,
		Max = 120,
	} );

	/// <summary>A brief light (muzzle, explosion) that fades out. It lights the sea and, with the sea fog, the cell from inside.</summary>
	public void Flash( Vector3 at, Color color, float radius, float seconds )
	{
		var go = new GameObject( true, "Flash" );
		go.Parent = _root;
		go.WorldPosition = at;
		var f = go.AddComponent<FlashLight>();
		f.Color = color * Vfx.LightStrength; // Reduce motion: softer, so a salvo is not a strobe
		f.Radius = radius;
		f.Seconds = seconds * (Vfx.LightStrength < 1f ? 1.5f : 1f);
	}

	/// <summary>A shell flying between two points; <paramref name="fromFog"/> fades it in, because it comes out of the fog beyond the zone.</summary>
	public Projectile Shell( Vector3 from, Vector3 to, bool fromFog ) => Projectile.Create( _root, from, to, fromFog );
}

/// <summary>A tracer round: a short glowing line on a straight way.</summary>
internal sealed class TracerRound : Component
{
	private const float Speed = 26000f;
	private const float Length = 900f;

	private readonly List<Vector3> _points = new() { default, default };
	private LineRenderer _line;
	private Vector3 _from;
	private Vector3 _to;
	private float _t;

	/// <summary>Fires one.</summary>
	public static void Spawn( GameObject parent, Vector3 from, Vector3 to )
	{
		var go = new GameObject( true, "Tracer" );
		go.Parent = parent;
		go.WorldPosition = from;
		var round = go.AddComponent<TracerRound>();
		round._from = from;
		round._to = to;
	}

	protected override void OnStart()
	{
		_line = GameObject.AddComponent<LineRenderer>();
		_line.UseVectorPoints = true;
		_line.Color = new Color( 3f, 1.7f, 0.6f, 1f );
		_line.Width = 34f;
		_line.Additive = true;
		_line.Lighting = false;
		_line.CastShadows = false;
		Pose();
	}

	protected override void OnUpdate()
	{
		_t += Time.Delta;
		if ( _t * Speed > Vector3.DistanceBetween( _from, _to ) + Length )
		{
			GameObject.Destroy();
			return;
		}

		Pose();
	}

	private void Pose()
	{
		var way = _to - _from;
		var length = MathF.Max( 1f, way.Length );
		_points[0] = _from + (way * (System.Math.Clamp( (_t * Speed) - Length, 0f, length ) / length));
		_points[1] = _from + (way * (System.Math.Clamp( _t * Speed, 0f, length ) / length));
		_line.VectorPoints = _points;
	}
}

/// <summary>Primitive-model helper kept for the greybox islands (<see cref="IslandField"/>): boxes and spheres from the stock models.</summary>
internal static class GreyboxFx
{
	/// <summary>Creates a primitive child with a tint. <paramref name="size"/> is the full extent in world units.</summary>
	public static ModelRenderer Primitive( GameObject parent, string name, Model model, Vector3 localPos, Vector3 size, Color tint )
	{
		var go = new GameObject( true, name );
		go.Parent = parent;
		go.LocalPosition = localPos;
		go.LocalScale = size / (model == Model.Sphere ? 64f : 50f);
		var r = go.AddComponent<ModelRenderer>();
		r.Model = model;
		r.Tint = tint;
		r.RenderType = ModelRenderer.ShadowRenderType.Off;
		return r;
	}
}

/// <summary>A point light that fades out and removes itself.</summary>
internal sealed class FlashLight : Component
{
	public Color Color { get; set; } = Color.White;
	public float Radius { get; set; } = 2000f;
	public float Seconds { get; set; } = 0.3f;

	private PointLight _light;
	private float _age;

	protected override void OnStart()
	{
		_light = GameObject.AddComponent<PointLight>();
		_light.LightColor = Color;
		_light.Radius = Radius;
		_light.Shadows = false;
	}

	protected override void OnUpdate()
	{
		_age += Time.Delta;
		var t = _age / Seconds;
		if ( t >= 1f )
		{
			GameObject.Destroy();
			return;
		}

		_light.LightColor = Color * ((1f - t) * (1f - t));
	}
}

/// <summary>An expanding, fading ring on the water (the wave of a splash). It is a <see cref="WaterOverlay"/>, so it follows the swell.</summary>
internal sealed class RingWave : Component
{
	private WaterOverlay _overlay;
	private float _age;

	public float FromSize { get; set; }
	public float ToSize { get; set; }
	public float Seconds { get; set; }
	public Color Tint { get; set; }

	/// <summary>Spawns a ring at a water point; nothing is seen of it for <paramref name="delay"/> seconds.</summary>
	public static void Spawn( GameObject parent, Vector3 world, float from, float to, float seconds, Color tint, float delay = 0f )
	{
		var go = new GameObject( true, "Ring wave" );
		go.Parent = parent;
		go.WorldPosition = world;
		var r = go.AddComponent<RingWave>();
		r.FromSize = from;
		r.ToSize = to;
		r.Seconds = seconds;
		r.Tint = tint;
		r._age = -delay;
	}

	protected override void OnStart()
	{
		_overlay = GameObject.AddComponent<WaterOverlay>();
		_overlay.Texture = Vfx.Ring;
		_overlay.Roughness = 0.4f;
		_overlay.Transmission = 0.1f;
		_overlay.NormalDistortion = 0f;
		_overlay.SortLayer = 8;
		Apply( _age / Seconds );
	}

	protected override void OnUpdate()
	{
		_age += Time.Delta;
		var t = _age / Seconds;
		if ( t >= 1f )
		{
			GameObject.Destroy();
			return;
		}

		Apply( t );
	}

	private void Apply( float t )
	{
		_overlay.Enabled = t >= 0f;
		t = MathF.Max( 0f, t );
		var e = 1f - ((1f - t) * (1f - t));
		var size = FromSize + ((ToSize - FromSize) * e);
		_overlay.Size = new Vector2( size, size );
		_overlay.Tint = Tint.WithAlpha( Tint.a * (1f - t) );
	}
}

/// <summary>
/// Persistent fire and smoke on a hit cell (GDD §6.2, art direction §6): looping emitters at the 40 m scale riding the swell.
/// Flavour only: the red cross on the grid carries the information (PoC F8). How much it gets follows the zone's emitter budget
/// (<see cref="FireBudget"/>). Created disabled at its final place and pre-warmed when rebuilt from the boards (F7).
/// </summary>
public sealed class FireMarker : Component
{
	private const float FlameRate = 26f;
	private const float SmokeRate = 5.5f;

	private PointLight _light;
	private float _seed;
	private GameObject _flames;
	private GameObject _smoke;
	private float _flameRate;
	private float _smokeRate;
	private float _burnDelay = -1f;
	private float _burnTime;
	private float _burnDuration;
	private float _lightScale = 1f;
	private bool _untracked;

	/// <summary>How much of a fire this cell has.</summary>
	public FireDetail Detail { get; private set; }

	/// <summary>Persistent emitters this fire uses (0 once it is burning out: the budget is released).</summary>
	public int Emitters => BurningOut ? 0 : FireBudget.Cost( Detail );

	/// <summary>True once the cell belongs to a sunk ship and the fire is dying down (or gone).</summary>
	public bool BurningOut => _burnDelay >= 0f;

	/// <summary>The fire's glow on the sea fog, about 0.7 to 1.3 while it burns (a slow breathing, not the light's fast flicker), down to 0 as it burns out.</summary>
	public float Glow { get; private set; } = 1f;

	/// <summary>
	/// The ship on this cell sank: after <paramref name="delay"/> seconds the flames and the light die down over
	/// <paramref name="duration"/> and the smoke thins out with them; then the fire removes itself (the wreck keeps its own wisp).
	/// </summary>
	public void BurnOut( float delay, float duration )
	{
		if ( BurningOut )
		{
			return;
		}

		_burnDelay = MathF.Max( 0f, delay );
		_burnDuration = MathF.Max( 0.1f, duration );
		_burnTime = 0f;
	}

	/// <summary>Where the fire sits at the mean water level.</summary>
	public Vector3 Anchor { get; private set; }

	/// <summary>Spawns a fire at a world position. <paramref name="preWarm"/> seconds of simulation make a rebuilt fire look established.</summary>
	public static FireMarker Create( GameObject parent, Vector3 world, string name, FireDetail detail, float preWarm )
	{
		var go = new GameObject( false, name );
		go.Parent = parent;
		go.WorldPosition = world;
		var m = go.AddComponent<FireMarker>();
		m.Anchor = world;
		m.Detail = detail;
		m.Build( preWarm );
		go.Enabled = true;
		return m;
	}

	private void Build( float preWarm )
	{
		_seed = (GameObject.Id.GetHashCode() & 1023) * 0.37f;
		if ( Detail == FireDetail.None )
		{
			return;
		}

		BattleAudio.Current?.Track( this );

		if ( Detail == FireDetail.Full )
		{
			_flames = Vfx.Spawn( GameObject, "Flames", Anchor + new Vector3( 0, 0, 200 ), new Vfx.Spec
			{
				LifeMin = 0.7f,
				LifeMax = 1.2f,
				Size = 1050f,
				SizeCurve = new[] { (0f, 0.9f), (0.4f, 1f), (1f, 0.4f) },
				AlphaCurve = new[] { (0f, 0f), (0.08f, 1f), (0.8f, 0.8f), (1f, 0f) },
				Colors = new[] { new Color( 1f, 0.55f, 0.08f ), new Color( 0.9f, 0.2f, 0f ), new Color( 0.3f, 0.05f, 0.02f ) }, // opaque and saturated, see the fireball
				Additive = false,
				Speed = 120f,
				Push = new Vector3( 0, 0, 600f ),
				Damping = 1.2f,
				Rate = FlameRate,
				Loop = true,
				Radius = 380f,
				Max = 40,
				PreWarm = preWarm,
			} );
			_light = GameObject.AddComponent<PointLight>();
			_light.LightColor = new Color( 1f, 0.55f, 0.2f ) * 2.5f;
			_light.Radius = 1800f;
			_light.Shadows = false;
		}

		_smoke = Vfx.Spawn( GameObject, "Smoke", Anchor + new Vector3( 0, 0, 900 ), new Vfx.Spec
		{
			LifeMin = 3f,
			LifeMax = 4.5f,
			Size = 700f,
			SizeCurve = new[] { (0f, 0.6f), (1f, 2.6f) },
			AlphaCurve = new[] { (0f, 0f), (0.4f, 0.75f), (1f, 0f) }, // thin at the base so the flames below show
			Colors = new[] { Vfx.Smoke( 0.1f ), Vfx.Smoke( 0.3f ) },
			Speed = 100f,
			Push = new Vector3( 180f, 90f, 260f ),
			Damping = 0.5f,
			Rate = SmokeRate,
			Loop = true,
			Radius = 220f,
			Max = 40,
			PreWarm = MathF.Min( preWarm * 1.5f, 5f ),
		} );
		_flameRate = FlameRate * Vfx.ParticleScale;
		_smokeRate = SmokeRate * Vfx.ParticleScale;
	}

	protected override void OnDestroy() => BattleAudio.Current?.Untrack( this );

	private void UpdateBurnOut()
	{
		_burnTime += Time.Delta;
		var t = System.Math.Clamp( (_burnTime - _burnDelay) / _burnDuration, 0f, 1f );
		if ( t <= 0f )
		{
			return;
		}

		if ( !_untracked )
		{
			_untracked = true;
			BattleAudio.Current?.Untrack( this ); // no longer a loop worth hearing
		}

		_lightScale = 1f - t;
		var flames = _flames?.Components.Get<ParticleEmitter>();
		if ( flames is not null )
		{
			flames.Rate = _flameRate * (1f - t);
		}

		var smoke = _smoke?.Components.Get<ParticleEmitter>();
		if ( smoke is not null )
		{
			smoke.Rate = _smokeRate * (1f - t);
		}

		// Let the last particles live out (smoke lives up to 4.5 s), then the fire is gone and its audio loop with it.
		if ( t >= 1f && _burnTime - _burnDelay > _burnDuration + 5f )
		{
			GameObject.Destroy();
		}
		else if ( t >= 1f && _light is not null )
		{
			_light.Enabled = false;
		}
	}

	protected override void OnUpdate()
	{
		WorldPosition = Anchor + (Vector3.Up * WaterSurface.Height( Scene, Anchor ));
		if ( BurningOut )
		{
			UpdateBurnOut();
		}

		var t = Time.Now + _seed;
		var depth = VfxMath.FlickerDepth( Schiffe.Game.SettingsStore.Current.ReduceMotion ); // Reduce motion: a steady glow
		var flicker = (2.2f + (depth * ((0.8f * MathF.Sin( t * 13f )) + (0.4f * MathF.Sin( t * 5.3f ))))) * _lightScale;
		Glow = (1f + (depth * ((0.18f * MathF.Sin( t * 2.1f )) + (0.1f * MathF.Sin( t * 3.7f ))))) * _lightScale; // the fog's glow breathes slowly
		if ( _light is not null )
		{
			_light.LightColor = new Color( 1f, 0.55f, 0.2f ) * flicker;
		}
	}
}

/// <summary>
/// The small bobbing buoy a miss leaves on its cell (GDD §6.2). It rides the swell and wobbles, so it reads as floating, and it is
/// rebuilt from the boards (no effect on rebuild). Its white top lamp blinks (each buoy on its own beat); in the enemy zone the
/// sea fog glows around it (<see cref="SeaFog.AddGlow"/>, fed by <see cref="Lamp"/>).
/// </summary>
public sealed class BuoyMarker : Component
{
	/// <summary>Seconds between two flashes.</summary>
	public const float BlinkPeriod = 9f;

	private ModelRenderer _lamp;
	private float _phase;

	/// <summary>The lamp's brightness right now, 0 (dark) to 1 (flash).</summary>
	public float Lamp { get; private set; }

	/// <summary>Spawns a buoy at the cell centre (mean water level).</summary>
	public static BuoyMarker Create( GameObject parent, Vector3 world, string name )
	{
		var go = new GameObject( true, name );
		go.Parent = parent;
		go.WorldPosition = world;
		var rider = go.AddComponent<WaveRider>();
		rider.Anchor = world;
		rider.Wobble = 6f;
		return go.AddComponent<BuoyMarker>();
	}

	protected override void OnStart()
	{
		Part( "Float", Model.Sphere, new Vector3( 0, 0, 40 ), new Vector3( 300, 300, 240 ), new Color( 0.96f, 0.96f, 0.94f ) );
		Part( "Band", Model.Sphere, new Vector3( 0, 0, 90 ), new Vector3( 310, 310, 70 ), new Color( 0.95f, 0.35f, 0.12f ) );
		Part( "Mast", Model.Cube, new Vector3( 0, 0, 260 ), new Vector3( 36, 36, 260 ), new Color( 0.25f, 0.27f, 0.3f ) );
		_lamp = Part( "Lamp", Model.Sphere, new Vector3( 0, 0, 420 ), new Vector3( 110, 110, 110 ), Color.White );
		var p = WorldPosition;
		_phase = MathF.Abs( MathF.Sin( (p.x * 0.0123f) + (p.y * 0.0371f) ) ) * BlinkPeriod; // stable per cell, so buoys don't blink in step
	}

	protected override void OnUpdate()
	{
		// A short flash with a soft tail; with Reduce motion a slow, gentle pulse instead of a hard blink.
		var t = ((Time.Now + _phase) % BlinkPeriod) / BlinkPeriod;
		Lamp = Schiffe.Game.SettingsStore.Current.ReduceMotion
			? 0.45f + (0.35f * MathF.Sin( t * MathF.Tau ))
			: t < 0.015f ? t / 0.015f : MathF.Max( 0f, 1f - ((t - 0.015f) / 0.055f) ); // ~0.6 s flash, then dark
		if ( _lamp is not null )
		{
			_lamp.Tint = new Color( 1f, 1f, 1f ) * (0.6f + (5f * Lamp));
		}
	}

	private ModelRenderer Part( string name, Model model, Vector3 localPos, Vector3 size, Color tint )
	{
		var go = new GameObject( true, name );
		go.Parent = GameObject;
		go.LocalPosition = localPos;
		go.LocalScale = size / (model == Model.Sphere ? 64f : 50f);
		var r = go.AddComponent<ModelRenderer>();
		r.Model = model;
		r.Tint = tint;
		r.RenderType = ModelRenderer.ShadowRenderType.Off;
		return r;
	}
}

/// <summary>
/// The shell: a glowing head on a ballistic arc, a thin line trail and a smoke wake. The owning <see cref="ShotSequence"/> sets
/// <see cref="Progress"/>; the shell never decides anything. An enemy shell fades in from the fog beyond the zone.
/// </summary>
public sealed class Projectile : Component
{
	private GameObject _headRoot;
	private LineRenderer _trail;
	private GameObject _smoke;
	private readonly List<Vector3> _points = new();

	/// <summary>Launch point.</summary>
	public Vector3 From { get; set; }

	/// <summary>Impact point.</summary>
	public Vector3 To { get; set; }

	/// <summary>Height of the arc's apex above the straight line.</summary>
	public float Apex { get; set; }

	/// <summary>0 at launch, 1 at impact.</summary>
	public float Progress { get; set; }

	/// <summary>True if the shell appears out of the fog (an enemy shell): its first part is faded.</summary>
	public bool FromFog { get; set; }

	/// <summary>Creates a shell flying from <paramref name="from"/> to <paramref name="to"/>.</summary>
	public static Projectile Create( GameObject parent, Vector3 from, Vector3 to, bool fromFog = false )
	{
		var go = new GameObject( true, "Shell" );
		go.Parent = parent;
		go.WorldPosition = from;
		var p = go.AddComponent<Projectile>();
		p.From = from;
		p.To = to;
		p.FromFog = fromFog;
		p.Apex = Vector3.DistanceBetween( from, to ) * 0.22f;
		return p;
	}

	/// <summary>Position on the arc at <paramref name="t"/> (0..1).</summary>
	public Vector3 PointAt( float t ) => Vector3.Lerp( From, To, t ) + (Vector3.Up * (4f * Apex * t * (1f - t)));

	protected override void OnStart()
	{
		_headRoot = new GameObject( true, "Head" );
		_headRoot.Parent = GameObject;
		var ball = new GameObject( true, "Ball" );
		ball.Parent = _headRoot;
		ball.LocalScale = new Vector3( 300, 300, 300 ) / 64f;
		var r = ball.AddComponent<ModelRenderer>();
		r.Model = Model.Sphere;
		r.Tint = new Color( 2.5f, 1.8f, 0.8f );
		r.RenderType = ModelRenderer.ShadowRenderType.Off;
		var glow = _headRoot.AddComponent<PointLight>();
		glow.LightColor = new Color( 1f, 0.6f, 0.3f ) * 4f;
		glow.Radius = 2200f;
		glow.Shadows = false;

		_trail = GameObject.AddComponent<LineRenderer>();
		_trail.UseVectorPoints = true;
		_trail.Color = new Color( 1f, 0.85f, 0.6f, 0.5f );
		_trail.Width = 70f;
		_trail.Additive = true;
		_trail.Lighting = false;
		_trail.CastShadows = false;

		// The smoke wake hangs in the air where the shell passed.
		_smoke = Vfx.Spawn( GameObject, "Shell smoke", From, new Vfx.Spec
		{
			LifeMin = 0.9f,
			LifeMax = 1.4f,
			Size = 260f,
			SizeCurve = new[] { (0f, 0.6f), (1f, 2.2f) },
			AlphaCurve = new[] { (0f, 0f), (0.1f, 0.5f), (1f, 0f) },
			Colors = new[] { Vfx.Smoke( 0.9f ), Vfx.Smoke( 0.6f ) },
			Speed = 40f,
			Damping = 1f,
			Rate = 36f,
			Loop = true,
			Radius = 40f,
			Max = 60,
		} );
	}

	protected override void OnUpdate()
	{
		var t = System.Math.Clamp( Progress, 0f, 1f );
		var head = PointAt( t );
		var visible = FromFog ? System.Math.Clamp( t / 0.2f, 0f, 1f ) : 1f;
		if ( _headRoot is not null )
		{
			_headRoot.WorldPosition = head;
			_headRoot.LocalScale = Vector3.One * MathF.Max( 0.01f, visible );
		}

		if ( _smoke is not null && _smoke.IsValid() )
		{
			_smoke.WorldPosition = head;
		}

		_points.Clear();
		var start = MathF.Max( 0f, t - 0.25f );
		for ( var i = 0; i <= 12; i++ )
		{
			_points.Add( PointAt( start + ((t - start) * i / 12f) ) );
		}

		if ( _trail is not null )
		{
			_trail.VectorPoints = _points;
			_trail.Color = new Color( 1f, 0.85f, 0.6f, 0.5f * visible );
		}
	}
}
