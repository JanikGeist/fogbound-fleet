namespace Schiffe.Presentation;

/// <summary>A path in the world: where something is after so many seconds.</summary>
public delegate Vector3 FlightPath( float seconds );

/// <summary>Where a plane stands or rolls on its ship after so many seconds, or null once it flies.</summary>
public delegate Transform? DeckRun( float seconds );

/// <summary>
/// The things a fleet order sends across the sea (GDD §4.4): carrier planes, the radar scout, bombs and the torpedo. Each follows a path
/// on its own clock and removes itself at the end, so a plane still flies off while the next turn starts. Models: <c>tools/blender/props.py</c>.
/// </summary>
public sealed class OrderFlyer : Component
{
	/// <summary>The scale of the ships: a carrier of five cells is 172 m long where a real one had about 260 m, so its planes shrink with it.</summary>
	public const float PlaneScale = 0.65f;

	/// <summary>Where the propeller of the scout sits (model units of the floatplane).</summary>
	public static readonly Vector3 ScoutHub = new( 164, 0, 0 );

	/// <summary>The point between the main wheels on the ground (GEAR in tools/blender/planes.py, model units).</summary>
	public static readonly Vector3 GearContact = new( 72, 0, -77 );

	/// <summary>Where the propeller of the attack plane sits (model units).</summary>
	public static readonly Vector3 PlaneHub = new( 198, 0, 0 );

	/// <summary>Where the landing gear model hangs under the attack plane.</summary>
	public static readonly Vector3 GearPivot = new( 0, 0, -20 );

	/// <summary>Degrees the nose points up while the attack plane stands on its tail wheel.</summary>
	public const float TailDown = 13f;

	private const float BombScale = 0.9f;
	private const float TorpedoScale = PlaneScale;
	private const float GearSeconds = 0.6f;
	private const float FallSeconds = 1.35f;

	private FlightPath _path;
	private DeckRun _deck;
	private float _t;
	private float _life;
	private float _hiddenUntil;
	private float _flownFor;
	private GameObject _propeller;
	private GameObject _gear;
	private readonly List<TrailRenderer> _trails = new();
	private bool _banks;
	private float _bank;
	private Vector3 _heading;
	private GameObject _wake;
	private Func<float, bool> _wet;
	private float _downAt = float.PositiveInfinity;
	private BattlefieldView _downIn;
	private ShotRole _downRole;
	private Vector3 _fallFrom;
	private Vector3 _fallSpeed;
	private GameObject _burning;

	/// <summary>
	/// A plane; <paramref name="scout"/> picks the cruiser's floatplane. It follows <paramref name="deck"/> while that gives a pose, then
	/// <paramref name="path"/>. Nothing is seen of it before <paramref name="from"/> seconds.
	/// </summary>
	public static OrderFlyer Plane( GameObject parent, FlightPath path, float life, bool scout, DeckRun deck = null, float from = 0f )
	{
		var f = Create( parent, scout ? "floatplane" : "plane", PlaneScale, path, life );
		f._banks = true;
		f._deck = deck;
		f._hiddenUntil = from;
		f._propeller = f.Part( "propeller", scout ? ScoutHub : PlaneHub );
		if ( deck is not null && !scout )
		{
			f._gear = f.Part( "plane_gear", GearPivot );
		}

		// Vapour from the wing tips: from the tactical camera it shows where these small planes go.
		foreach ( var side in new[] { 1f, -1f } )
		{
			var tip = new GameObject( true, "Wing tip" );
			tip.Parent = f.GameObject;
			tip.LocalPosition = scout ? new Vector3( 24, 214 * side, 21 ) : new Vector3( 30, 255 * side, 0 );
			var trail = tip.AddComponent<TrailRenderer>();
			trail.Emitting = false;
			trail.MaxPoints = 96;
			trail.PointDistance = 160f;
			trail.LifeTime = scout ? 1.8f : 0.8f;
			trail.Opaque = false;
			trail.CastShadows = false;
			var fade = new Gradient( new Gradient.ColorFrame( 0f, Color.White ) );
			fade.AddAlpha( 0f, 0.6f );
			fade.AddAlpha( 1f, 0f );
			trail.Color = fade;
			trail.Width = new Curve( new Curve.Frame( 0f, 16f ), new Curve.Frame( 1f, 85f ) );
			f._trails.Add( trail );
		}

		f.Pose();
		return f;
	}

	/// <summary>An attack plane with its main wheels on <paramref name="ground"/> and its nose up by some degrees.</summary>
	public static Transform Standing( Vector3 ground, Rotation heading, float noseUp )
	{
		var rotation = heading * Rotation.FromPitch( -noseUp );
		return new Transform( ground - (rotation * (GearContact * PlaneScale)), rotation );
	}

	/// <summary>Seconds on its clock.</summary>
	public float Elapsed => _t;

	/// <summary>When it is taken away, on its clock.</summary>
	public float Life { get => _life; set => _life = value; }

	/// <summary>
	/// The plane is hit at <paramref name="at"/> on its clock: it burns, spirals down and strikes the sea or an island of
	/// <paramref name="view"/>. It runs on this clock alone, so it still comes down while the next turn starts.
	/// </summary>
	public void ShootDown( float at, BattlefieldView view, ShotRole role )
	{
		_downAt = at;
		_downIn = view;
		_downRole = role;
		_life = float.PositiveInfinity;
	}

	// Slowed by the air sideways, faster and faster down.
	private void Fall()
	{
		if ( _burning is null )
		{
			_fallFrom = _path( _downAt );
			_fallSpeed = (_fallFrom - _path( _downAt - 0.03f )) / 0.03f;
			_burning = _downIn.Fx.BurningTrail( _fallFrom );
			_downIn.Fx.Explosion( _fallFrom, 0.3f );
			_trails.ForEach( t => t.Emitting = false );
			BattleAudio.Current?.OrderCue( SoundIds.PlaneDive, _fallFrom, _downRole, ShotBeat.Flight );
		}

		var t = _t - _downAt;
		var k = t / FallSeconds;
		var at = _fallFrom + (_fallSpeed.WithZ( 0 ) * ((1f - MathF.Exp( -2.2f * t )) / 2.2f));
		at.z = _fallFrom.z * (1f - (k * k));
		var land = _downIn.IsLandAt( at );
		if ( at.z <= (land ? 250f : 0f) )
		{
			_downIn.Fx.Explosion( at, 0.45f );
			if ( land )
			{
				_downIn.Fx.GroundBurst( at, _downIn.IceLand, 0.7f );
			}
			else
			{
				_downIn.Fx.WaterColumn( at, 0.6f );
			}

			BattleAudio.Current?.OrderCue( SoundIds.PlaneCrash, at, _downRole, ShotBeat.Miss );
			GameObject.Destroy();
			return;
		}

		var speed = (_fallSpeed.WithZ( 0 ) * MathF.Exp( -2.2f * t )) + new Vector3( 0, 0, -2f * _fallFrom.z * t / (FallSeconds * FallSeconds) );
		WorldPosition = at;
		WorldRotation = Rotation.LookAt( speed.Normal ) * Rotation.FromRoll( 420f * t * t );
		_burning.WorldPosition = at;
	}

	// The smoke or foam already laid lives out.
	private static void LiveOut( GameObject trail )
	{
		if ( !trail.IsValid() )
		{
			return;
		}

		if ( trail.Components.Get<ParticleEmitter>( FindMode.EverythingInSelfAndDescendants ) is { } emitter )
		{
			emitter.Enabled = false;
		}

		trail.AddComponent<FxLife>().Seconds = 2.5f;
	}

	/// <summary>Moves its clock on to at least <paramref name="seconds"/> (the player skipped what was shown until then).</summary>
	public void SkipTo( float seconds )
	{
		if ( _t < seconds )
		{
			_t = seconds;
			_flownFor = MathF.Max( _flownFor, GearSeconds );
			_trails.ForEach( t => t.Enabled = false ); // no streak across the sea
			Pose();
			_trails.ForEach( t => t.Enabled = true );
		}
	}

	/// <summary>A falling bomb.</summary>
	public static OrderFlyer Bomb( GameObject parent, FlightPath path, float life ) => Create( parent, "bomb", BombScale, path, life );

	/// <summary>A torpedo just under the surface with a wake; <paramref name="wet"/> says when it is in the water.</summary>
	public static OrderFlyer Torpedo( GameObject parent, FlightPath path, float life, Func<float, bool> wet )
	{
		var f = Create( parent, "torpedo", TorpedoScale, path, life );
		f._wet = wet;
		return f;
	}

	private static OrderFlyer Create( GameObject parent, string model, float scale, FlightPath path, float life )
	{
		var go = new GameObject( true, $"Order {model}" );
		go.Parent = parent;
		go.WorldPosition = path( 0f );
		go.WorldScale = scale;
		var r = go.AddComponent<ModelRenderer>();
		r.Model = Model.Load( $"models/orders/{model}.vmdl" );
		var f = go.AddComponent<OrderFlyer>();
		f._path = path;
		f._life = life;
		f.Pose();
		return f;
	}

	private GameObject Part( string model, Vector3 at )
	{
		var go = new GameObject( true, model );
		go.Parent = GameObject;
		go.LocalTransform = new Transform( at );
		go.AddComponent<ModelRenderer>().Model = Model.Load( $"models/orders/{model}.vmdl" );
		return go;
	}

	protected override void OnUpdate()
	{
		_t += Time.Delta;
		if ( _t >= _life )
		{
			GameObject.Destroy();
			return;
		}

		Pose();
	}

	private void Pose()
	{
		if ( _propeller is not null )
		{
			_propeller.LocalRotation = Rotation.FromRoll( _t * 2600f );
			var seen = _t >= _hiddenUntil;
			foreach ( var r in Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
			{
				r.Enabled = seen;
			}
		}

		if ( _t >= _downAt )
		{
			if ( _downIn.IsValid() && !_downIn.TornDown )
			{
				Fall();
			}

			return;
		}

		if ( _deck?.Invoke( _t ) is { } standing )
		{
			WorldPosition = standing.Position;
			WorldRotation = standing.Rotation;
			_heading = standing.Rotation.Forward;
			return;
		}

		if ( _banks && _t >= _hiddenUntil )
		{
			_flownFor += Time.Delta;
			if ( _gear is not null )
			{
				var left = 1f - (_flownFor / GearSeconds);
				_gear.Enabled = left > 0f;
				_gear.LocalScale = new Vector3( 1f, 1f, MathF.Max( 0.01f, left ) ); // folds up into the wing
			}

			_trails.ForEach( t => t.Emitting = _flownFor > 0.15f );
		}

		var at = _path( _t );
		var ahead = _path( _t + 0.03f ) - at;
		if ( ahead.LengthSquared > 1f )
		{
			var heading = ahead.Normal;
			var bank = 0f;
			if ( _banks && _heading.LengthSquared > 0f && Time.Delta > 0f )
			{
				// Leans into the turn: the change of heading, seen from above.
				var turn = ((_heading.x * heading.y) - (_heading.y * heading.x)) / Time.Delta;
				bank = System.Math.Clamp( turn * 28f, -55f, 55f );
			}

			_bank = _bank.LerpTo( bank, 1f - MathF.Exp( -Time.Delta * 6f ) );
			_heading = heading;
			WorldRotation = Rotation.LookAt( heading ) * Rotation.FromRoll( -_bank );
		}

		if ( _wet is not null )
		{
			var wet = _wet( _t );
			at = at.WithZ( WaterSurface.Height( Scene, at ) + 20f );
			if ( wet && _wake is null )
			{
				_wake = Wake( GameObject.Parent, at );
			}

			if ( _wake.IsValid() )
			{
				if ( _wake.Components.Get<ParticleEmitter>( FindMode.EverythingInSelfAndDescendants ) is { } foam )
				{
					foam.Enabled = wet; // none across an island
				}

				_wake.WorldPosition = at + new Vector3( 0, 0, 160 );
			}
		}

		WorldPosition = at;
	}

	protected override void OnDestroy()
	{
		LiveOut( _wake );
		LiveOut( _burning );
	}

	private static GameObject Wake( GameObject parent, Vector3 at ) => Vfx.Spawn( parent, "Torpedo wake", at, new Vfx.Spec
	{
		LifeMin = 1.4f,
		LifeMax = 2.2f,
		Size = 560f,
		SizeCurve = new[] { (0f, 0.5f), (1f, 2.4f) },
		AlphaCurve = new[] { (0f, 0f), (0.05f, 0.85f), (0.5f, 0.45f), (1f, 0f) },
		Colors = new[] { new Color( 0.95f, 1f, 1f ), new Color( 0.8f, 0.95f, 1f ) },
		Speed = 45f,
		Damping = 1f,
		Rate = 200f,
		Loop = true,
		Radius = 60f,
		Max = 480,
	} );
}

/// <summary>A short light that fades out and lights the fog from inside (a muzzle flash of a ship nobody may see).</summary>
public sealed class FadingGlow : Component
{
	private float _t;

	/// <summary>Seconds until dark.</summary>
	public float Seconds { get; set; } = 0.6f;

	/// <summary>Brightness now, 1 to 0.</summary>
	public float Level => MathF.Max( 0f, 1f - (_t / Seconds) );

	protected override void OnUpdate()
	{
		_t += Time.Delta;
		if ( _t >= Seconds )
		{
			GameObject.Destroy();
		}
	}
}
