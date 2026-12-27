namespace Schiffe.Presentation;

/// <summary>
/// A burning point in the sky of a victory effect: a white core, a coloured halo, a pool of light on the sea under it and a point light for the
/// ships there. The sea's own shader hardly takes point lights, so the pool is a <see cref="WaterOverlay"/>. Its owner moves the object and
/// sets <see cref="Level"/>. Colours are linear (<see cref="VictoryEffect.Glowing"/>).
/// </summary>
internal sealed class SkyLight : Component
{
	private SpriteRenderer _core;
	private SpriteRenderer _halo;
	private PointLight _light;
	private WaterOverlay _pool;
	private Color _color;
	private Color _tint; // deeper: what the air and the water take from the light
	private float _size;
	private float _reach;
	private float _power;

	/// <summary>Brightness now, 0 to 1.</summary>
	public float Level { get; set; } = 1f;

	/// <summary>Creates one. <paramref name="size"/> is the halo's width, <paramref name="reach"/> how far its light carries over the sea (0 = no light).</summary>
	public static SkyLight Create( VictoryStage stage, GameObject parent, Vector3 at, Color color, float size, float reach = 0f, float power = 1f )
	{
		var go = new GameObject( true, "Sky light" ) { Parent = parent };
		go.WorldPosition = at;
		var s = go.AddComponent<SkyLight>();
		s._color = color;
		s._tint = new Color( color.r * color.r, color.g * color.g, color.b * color.b );
		s._size = size;
		s._reach = reach;
		s._power = power;
		s._halo = Glow( go );
		s._core = Glow( go );
		if ( reach > 0f )
		{
			s._light = new GameObject( true, "Light" ) { Parent = go }.AddComponent<PointLight>();
			s._light.Radius = reach;
			s._light.Shadows = false;
			s._pool = new GameObject( true, "Pool" ) { Parent = go }.AddComponent<WaterOverlay>();
			s._pool.Texture = Vfx.Soft;
			s._pool.Size = new Vector2( reach * 2f, reach * 2f );
			s._pool.Roughness = 0.4f;
			s._pool.Transmission = 0f;
			s._pool.NormalDistortion = 0f;
			s._pool.SortLayer = 7;
			if ( stage.Fog.IsValid() )
			{
				stage.Fog.AddGlow( go, () => s.Level, color, reach / 1600f * 0.7f, 0.5f * Vfx.LightStrength );
			}
		}

		s.Apply();
		return s;
	}

	private static SpriteRenderer Glow( GameObject go )
	{
		var r = go.AddComponent<SpriteRenderer>();
		r.Sprite = Sprite.FromTexture( Vfx.Soft );
		r.Lighting = false;
		r.Shadows = false;
		r.Opaque = false;
		return r;
	}

	protected override void OnUpdate() => Apply();

	private void Apply()
	{
		var level = Math.Clamp( Level, 0f, 1f );
		_halo.Size = _size * (0.6f + (0.4f * level));
		_halo.Color = (_tint * 5f).WithAlpha( 0.5f * level );
		_core.Size = _size * 0.36f * (0.6f + (0.4f * level));
		_core.Color = (Color.Lerp( _color, Color.White, 0.25f ) * 10f).WithAlpha( level );
		if ( !_light.IsValid() )
		{
			return;
		}

		// The light hangs low, so a small one reaches the ships; the pool lies on the water.
		_light.WorldPosition = WorldPosition.WithZ( MathF.Min( WorldPosition.z, _reach * 0.3f ) );
		_light.LightColor = _color * (12f * _power * level * Vfx.LightStrength);
		_pool.WorldPosition = WorldPosition.WithZ( 0f );
		_pool.Tint = (_tint * 4f).WithAlpha( 0.3f * _power * level * Vfx.LightStrength );
	}
}

/// <summary>The light of a bursting firework on the sea: up quickly but not in one frame, then slowly out, so a run of bursts is no strobe.</summary>
internal sealed class BurstLight : Component
{
	private SkyLight _light;
	private float _seconds;
	private float _age;

	/// <summary>Lights the sea under <paramref name="at"/> for some seconds.</summary>
	public static void Spawn( VictoryStage stage, GameObject parent, Vector3 at, Color color, float reach, float power, float seconds )
	{
		var light = SkyLight.Create( stage, parent, at, color, reach * 0.4f, reach, power );
		light.Level = 0f;
		var b = light.GameObject.AddComponent<BurstLight>();
		b._light = light;
		b._seconds = seconds;
	}

	protected override void OnUpdate()
	{
		_age += Time.Delta;
		if ( _age >= _seconds )
		{
			GameObject.Destroy();
			return;
		}

		var fall = 1f - (_age / _seconds);
		_light.Level = MathF.Min( _age / 0.12f, 1f ) * fall * fall;
	}
}
