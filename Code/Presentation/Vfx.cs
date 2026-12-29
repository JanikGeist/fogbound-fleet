namespace Schiffe.Presentation;

/// <summary>
/// Our own particle effects, authored at the game's 40 m scale (PoC F7: the stock prefabs are human-sized, and scaling them
/// misses the forces). Everything is built in code from a <see cref="Spec"/>: a looping or bursting <see cref="ParticleEffect"/>
/// with one emitter and a sprite renderer. Effects are created disabled at their final transform, pre-warmed if they loop, then
/// enabled (F7). Presentation only: nothing here decides an outcome, and the grid marks carry the information (F8).
/// </summary>
internal static class Vfx
{
	/// <summary>Particle density multiplier from the graphics quality (1 = authored).</summary>
	public static float ParticleScale { get; set; } = 1f;

	/// <summary>Gloom of the sky 0..1 (rain, storm), set by the conditions director: lifts the smoke so it reads on dark water.</summary>
	public static float Gloom { get; set; }

	/// <summary>Mist and haze 0..1 (dawn, haze), set by the conditions director: keeps smoke dark against the pale sea.</summary>
	public static float Mist { get; set; }

	/// <summary>A smoke colour toned for the current weather (<see cref="VfxMath.SmokeTone"/>).</summary>
	public static Color Smoke( float grey, float alpha = 1f )
	{
		var c = VfxMath.SmokeTone( grey, Gloom, Mist );
		return new Color( c, c, c * 1.02f > 1f ? 1f : c * 1.02f, alpha );
	}

	/// <summary>Strength of the flashing lights: reduced with Reduce motion.</summary>
	public static float LightStrength => VfxMath.LightStrength( Schiffe.Game.SettingsStore.Current.ReduceMotion );

	private static Texture _soft;
	private static Texture _ring;

	/// <summary>One emitter's recipe. Sizes are world units (a cell is 1,600).</summary>
	public sealed class Spec
	{
		public float LifeMin = 1f;
		public float LifeMax = 1.5f;

		/// <summary>Sprite size at birth.</summary>
		public float Size = 400f;

		/// <summary>Size over the particle's life (time 0..1 → factor).</summary>
		public (float T, float V)[] SizeCurve = { (0f, 1f), (1f, 1f) };

		/// <summary>Opacity over the particle's life.</summary>
		public (float T, float V)[] AlphaCurve = { (0f, 0f), (0.12f, 1f), (1f, 0f) };

		/// <summary>Colours over the life (evenly spaced).</summary>
		public Color[] Colors = { Color.White };

		public bool Additive;
		public float Speed;
		public Vector3 Push;
		public float Damping;

		/// <summary>Air drag: the share of its speed a particle loses per second (exponential). Fast bursts need it; <see cref="Damping"/> hardly brakes them.</summary>
		public float Drag;
		public float Burst;
		public float Rate;
		public float Duration = 0.1f;
		public bool Loop;
		public float Radius = 60f;
		public int Max = 64;
		public float PreWarm;
		public float Cone;

		/// <summary>Draw particles as ribbons along their velocity (rain streaks).</summary>
		public bool Stretch;

		/// <summary>Seconds of travel the streak shows (its length is speed × this).</summary>
		public float StretchSeconds = 0.04f;

		/// <summary>A streak never gets shorter than this many times its width (0 = the engine's limit): a star that has slowed down stays a dot.</summary>
		public float StretchMin;
	}

	/// <summary>A soft round sprite: white with a smooth falloff, the base of every puff.</summary>
	public static Texture Soft => _soft ??= MakeSoft();

	/// <summary>A thin soft ring (shock wave, ring marker).</summary>
	public static Texture Ring => _ring ??= MakeRing();

	/// <summary>Creates an effect from a spec as a child of <paramref name="parent"/>. It starts at once (burst) or after its pre-warm (loop).</summary>
	public static GameObject Spawn( GameObject parent, string name, Vector3 world, Spec s, float lifeSeconds = 0f )
	{
		var go = new GameObject( false, name );
		go.Parent = parent;
		go.WorldPosition = world;

		var fx = go.AddComponent<ParticleEffect>();
		fx.MaxParticles = System.Math.Max( 4, (int)(s.Max * System.Math.Clamp( ParticleScale, 0.4f, 1f )) );
		fx.Lifetime = new ParticleFloat( s.LifeMin, s.LifeMax );
		fx.ApplyColor = true;
		fx.ApplyAlpha = true;
		fx.ApplyShape = true;
		fx.Scale = OverLife( s.SizeCurve );
		fx.Alpha = OverLife( s.AlphaCurve );
		fx.Gradient = Gradient( s.Colors );
		fx.StartVelocity = new ParticleFloat( s.Speed * 0.6f, s.Speed );
		fx.Damping = s.Damping;
		if ( s.Push != Vector3.Zero )
		{
			fx.Force = true;
			fx.ForceDirection = s.Push;
		}

		if ( s.Drag > 0f )
		{
			var drag = s.Drag;
			// The second value is the share of its life, not the frame time. Capped, or one long frame would stop a burst before it opens.
			fx.OnStep += ( p, _ ) => p.Velocity *= MathF.Exp( -drag * MathF.Min( Time.Delta, 1f / 30f ) );
		}

		fx.PreWarm = s.PreWarm;

		if ( s.Cone > 0f )
		{
			// A cone pointing straight up: the column of a splash, the spray of an explosion.
			go.WorldRotation = Rotation.FromPitch( -90f );
			var cone = go.AddComponent<ParticleConeEmitter>();
			cone.ConeAngle = s.Cone;
			cone.InVolume = true;
			Setup( cone, s );
		}
		else
		{
			var sphere = go.AddComponent<ParticleSphereEmitter>();
			sphere.Radius = s.Radius;
			Setup( sphere, s );
		}

		var r = go.AddComponent<ParticleSpriteRenderer>();
		r.Sprite = Sprite.FromTexture( Soft );
		r.Scale = s.Size;
		r.Additive = s.Additive;
		r.Lighting = false;
		r.Shadows = false;
		r.Opaque = false;
		if ( s.Stretch )
		{
			r.VelocityStretch = true;
			r.StretchTime = s.StretchSeconds;
			if ( s.StretchMin > 0f )
			{
				r.StretchLengthLimits = new Vector2( s.StretchMin, 100f );
			}
		}

		if ( !s.Loop )
		{
			var life = lifeSeconds > 0f ? lifeSeconds : s.Duration + s.LifeMax + 0.5f;
			go.AddComponent<FxLife>().Seconds = life;
		}

		go.Enabled = true;
		return go;
	}

	/// <summary>
	/// Throws one particle of an effect made with <see cref="Spawn"/> from a point at a given velocity. For what a sphere or a cone can't do:
	/// jets, smoke blown out of a gun, an even trail behind something fast. Its spec loops and has no rate and no speed.
	/// </summary>
	public static void Throw( GameObject effect, Vector3 from, Vector3 velocity )
	{
		if ( effect.IsValid() && effect.Components.Get<ParticleEffect>() is { IsFull: false } fx && fx.Emit( from, 0f ) is { } p )
		{
			p.Velocity = velocity;
		}
	}

	private static void Setup( ParticleEmitter em, Spec s )
	{
		em.Burst = s.Burst * ParticleScale;
		em.Rate = s.Rate * ParticleScale;
		em.Loop = s.Loop;
		em.DestroyOnEnd = false;
		em.Duration = s.Duration;
	}

	private static ParticleFloat OverLife( (float T, float V)[] pts )
	{
		var frames = new Curve.Frame[pts.Length];
		for ( var i = 0; i < pts.Length; i++ )
		{
			frames[i] = new Curve.Frame( pts[i].T, pts[i].V );
		}

		return new ParticleFloat
		{
			Type = ParticleFloat.ValueType.Curve,
			Evaluation = ParticleFloat.EvaluationType.Life,
			CurveA = new Curve( frames ),
		};
	}

	private static ParticleGradient Gradient( Color[] colors )
	{
		if ( colors.Length == 1 )
		{
			return colors[0];
		}

		var frames = new Gradient.ColorFrame[colors.Length];
		for ( var i = 0; i < colors.Length; i++ )
		{
			frames[i] = new Gradient.ColorFrame( i / (float)(colors.Length - 1), colors[i] );
		}

		return new ParticleGradient
		{
			Type = ParticleGradient.ValueType.Gradient,
			Evaluation = ParticleGradient.EvaluationType.Life,
			GradientA = new Gradient( frames ),
		};
	}

	private static Texture MakeSoft()
	{
		const int n = 64;
		var data = new byte[n * n * 4];
		for ( var y = 0; y < n; y++ )
		{
			for ( var x = 0; x < n; x++ )
			{
				var u = ((x + 0.5f) / n * 2f) - 1f;
				var v = ((y + 0.5f) / n * 2f) - 1f;
				var d = MathF.Min( 1f, MathF.Sqrt( (u * u) + (v * v) ) );
				var a = 1f - (d * d * (3f - (2f * d))); // smoothstep falloff: no hard disc edge
				var i = ((y * n) + x) * 4;
				data[i] = data[i + 1] = data[i + 2] = 255;
				data[i + 3] = (byte)(a * 255f);
			}
		}

		return Texture.Create( n, n, ImageFormat.RGBA8888 ).WithData( data ).WithName( "schiffe_soft" ).Finish();
	}

	private static Texture MakeRing()
	{
		const int n = 128;
		var data = new byte[n * n * 4];
		for ( var y = 0; y < n; y++ )
		{
			for ( var x = 0; x < n; x++ )
			{
				var u = ((x + 0.5f) / n * 2f) - 1f;
				var v = ((y + 0.5f) / n * 2f) - 1f;
				var d = MathF.Sqrt( (u * u) + (v * v) );
				var a = MathF.Max( 0f, 1f - (MathF.Abs( d - 0.82f ) / 0.14f) );
				a *= a;
				var i = ((y * n) + x) * 4;
				data[i] = data[i + 1] = data[i + 2] = 255;
				data[i + 3] = (byte)(a * 255f);
			}
		}

		return Texture.Create( n, n, ImageFormat.RGBA8888 ).WithData( data ).WithName( "schiffe_ring" ).Finish();
	}
}

/// <summary>Destroys its object after <see cref="Seconds"/> (the particles of a one-shot effect need that long to fade).</summary>
internal sealed class FxLife : Component
{
	/// <summary>Seconds to live.</summary>
	public float Seconds { get; set; } = 2f;

	private float _age;

	protected override void OnUpdate()
	{
		_age += Time.Delta;
		if ( _age >= Seconds )
		{
			GameObject.Destroy();
		}
	}
}

/// <summary>The engine ocean's height under a point, so markers, buoys, fires and debris ride the swell like <see cref="ShipFloat"/> does.</summary>
internal static class WaterSurface
{
	private static WaterBody _water;

	/// <summary>The water body of the scene, or null.</summary>
	public static WaterBody Find( Scene scene )
	{
		if ( !_water.IsValid() || _water.Scene != scene )
		{
			_water = scene.GetAllComponents<WaterBody>().FirstOrDefault();
		}

		return _water;
	}

	/// <summary>Wave height above the mean water level at a world point (0 without waves).</summary>
	public static float Height( Scene scene, Vector3 world )
	{
		var water = Find( scene );
		if ( !water.IsValid() || !water.Waves )
		{
			return 0f;
		}

		return OceanWaves.Height( water, world );
	}
}

/// <summary>Keeps an object on the water surface above an anchor: heave from the waves, an optional gentle wobble.</summary>
internal sealed class WaveRider : Component
{
	/// <summary>Where the object sits at the mean water level.</summary>
	public Vector3 Anchor { get; set; }

	/// <summary>Degrees of roll and pitch wobble (0 = none).</summary>
	public float Wobble { get; set; }

	/// <summary>The heading it swings around, in degrees.</summary>
	public float Yaw { get; set; }

	/// <summary>Degrees it swings to either side of <see cref="Yaw"/> while it wobbles.</summary>
	public float Drift { get; set; } = 40f;

	private float _seed;

	protected override void OnStart()
	{
		_seed = (GameObject.Id.GetHashCode() & 1023) * 0.173f;
		Place();
	}

	protected override void OnUpdate() => Place();

	private void Place()
	{
		WorldPosition = Anchor + (Vector3.Up * WaterSurface.Height( Scene, Anchor ));
		if ( Wobble > 0f )
		{
			var t = (Time.Now * 1.7f) + _seed;
			WorldRotation = Rotation.From( MathF.Sin( t ) * Wobble, Yaw + (MathF.Sin( t * 0.31f ) * Drift), MathF.Cos( t * 1.3f ) * Wobble );
		}
	}
}
