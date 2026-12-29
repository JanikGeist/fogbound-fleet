using Schiffe.Core.Orders;
using Schiffe.UI;

namespace Schiffe.Presentation;

/// <summary>
/// An emplacement on its cell: its model (tools/blender/emplacements.py), bigger than life so it reads from the tactical camera, with its name
/// above it (a question mark over a tarpaulin while the enemy's kind is not known) and the turns until it is ready again.
/// The aerial of a jamming station and the turret of a coastal battery are models of their own and move; they rest while it reloads.
/// </summary>
public sealed class EmplacementView : Component
{
	// Where the moving parts sit (ASSEMBLY in tools/blender/emplacements.py).
	private static readonly Vector3 AerialPivot = new( 0, 0, 240 );
	private static readonly Vector3 TurretPivot = new( 0, 0, 90 );
	private static readonly Vector3 GunPivot = new( 150, 72, 104 ); // on the turret; the other gun at -72
	private static readonly Vector3 GunMuzzle = new( 600, 0, 0 );
	private static readonly Vector3 HulkFunnel = new( -160, 0, 420 );

	private const float AerialSpeed = 16f; // degrees per second
	private const float JamSpeed = 150f;
	private const float TurretSpeed = 95f;
	private const float TurretReach = 120f; // the command post stands behind it
	private const float RestElevation = 5f;
	private const float FireElevation = 16f;
	private const float RecoilSeconds = 1.1f;
	private const float Recoil = 70f;
	private const float AimHold = 9f; // seconds it keeps pointing at its target

	/// <summary>Seconds a station jams on screen, as in its sound (<c>jamming</c> in tools/audio-process.py).</summary>
	public const float JamSeconds = 3.6f;

	// The paint is baked in full colour, darker than a plain tint expects.
	private const float GhostGain = 2.2f;

	private Color? _tint;
	private TextRenderer _label;
	private string _model;
	private GameObject _aerial;
	private GameObject _turret;
	private readonly GameObject[] _guns = new GameObject[2];
	private readonly float[] _recoil = new float[2];
	private int _nextGun;
	private float _bodyYaw;
	private float _aerialSpeed;
	private float _turretYaw;
	private float _elevation;
	private float _clock;
	private Vector3? _aim;
	private float _aimLeft;
	private float _jamLeft;
	private float _nextSpark;
	private ShotFx _fx;

	/// <summary>What is shown.</summary>
	public ShownEmplacement State { get; private set; }

	/// <summary>
	/// Builds one on the ground at <paramref name="at"/>, facing <paramref name="yaw"/> (degrees); <paramref name="tint"/> paints all of it (the
	/// placement ghost).
	/// </summary>
	public static EmplacementView Create( GameObject parent, Vector3 at, float yaw, ShownEmplacement state, Color? tint )
	{
		var go = new GameObject( true, $"Emplacement {state.Kind?.ToString() ?? "?"} {state.Cell}" );
		go.Parent = parent;
		go.WorldPosition = at;
		var view = go.AddComponent<EmplacementView>();
		view.State = state;
		view._tint = tint;
		view.Build( yaw );
		return view;
	}

	/// <summary>The mark of a shell that found nothing on an island: a crater.</summary>
	public static GameObject Crater( GameObject parent, Vector3 at, string name )
	{
		var go = new GameObject( true, name );
		go.Parent = parent;
		go.WorldPosition = at;
		var body = Body( go, "crater", (at.x * 0.13f) + (at.y * 0.07f) ); // turned per cell, so that several don't look stamped
		body.Tint = new Color( 1.7f, 1.7f, 1.7f ); // the rim has to show from the tactical camera
		return go;
	}

	/// <summary>
	/// Shows a new state of the same emplacement. False if that takes another model (it was unknown, or is destroyed now): then it has to be built anew.
	/// Keeping the object keeps its turret and aerial where they are.
	/// </summary>
	public bool TryUpdate( ShownEmplacement state )
	{
		if ( state.Cell != State.Cell || ModelOf( state ) != _model )
		{
			return false;
		}

		State = state;
		GameObject.Name = $"Emplacement {state.Kind?.ToString() ?? "?"} {state.Cell}";
		Write();
		return true;
	}

	/// <summary>A jamming station silences an order: its aerial spins and sparks jump at its insulators.</summary>
	public void Jam( ShotFx fx )
	{
		_fx = fx;
		_jamLeft = JamSeconds;
		_nextSpark = 0f;
	}

	/// <summary>A coastal battery turns its turret toward <paramref name="target"/> and keeps it there for a while.</summary>
	public void AimAt( Vector3 target )
	{
		_aim = target;
		_aimLeft = AimHold;
	}

	/// <summary>One gun of a coastal battery fires, the two by turns: it jumps back, and this is its muzzle. At <paramref name="target"/> at once, even if the turret had no time to turn.</summary>
	public Vector3 FireGun( Vector3 target )
	{
		AimAt( target );
		if ( !_turret.IsValid() )
		{
			return WorldPosition + new Vector3( 0, 0, 300f );
		}

		_turretYaw = YawTo( target );
		_elevation = FireElevation;
		var gun = _nextGun;
		_nextGun = 1 - gun;
		_recoil[gun] = 0f;
		PoseGuns();
		var muzzle = _guns[gun].WorldTransform.PointToWorld( GunMuzzle );
		_recoil[gun] = RecoilSeconds;
		return muzzle;
	}

	protected override void OnUpdate()
	{
		_clock += Time.Delta;
		var ready = State.Reload == 0;
		if ( _aerial.IsValid() )
		{
			var jamming = _jamLeft > 0f;
			_aerialSpeed = MathX.Approach( _aerialSpeed, jamming ? JamSpeed : ready ? AerialSpeed : 0f, Time.Delta * (jamming ? 260f : 60f) );
			_aerial.LocalRotation *= Rotation.FromYaw( _aerialSpeed * Time.Delta );
			if ( jamming )
			{
				Spark();
			}
		}

		if ( _turret.IsValid() )
		{
			_aimLeft -= Time.Delta;
			var aimed = _aimLeft > 0f && _aim is not null;
			var yaw = aimed ? YawTo( _aim.Value ) : ready ? MathF.Sin( _clock * 0.22f ) * 14f : _turretYaw; // keeps watch, unless it reloads
			_turretYaw = MathX.Approach( _turretYaw, yaw, Time.Delta * (aimed ? TurretSpeed : 8f) );
			_elevation = MathX.Approach( _elevation, aimed ? FireElevation : ready ? RestElevation : 0f, Time.Delta * (aimed ? 22f : 6f) );
			PoseGuns();
		}
	}

	private void Spark()
	{
		_jamLeft -= Time.Delta;
		_nextSpark -= Time.Delta;
		if ( _nextSpark > 0f || _fx is null )
		{
			return;
		}

		_nextSpark = Random.Shared.Float( 0.12f, 0.34f );
		var insulator = new Vector3( -262, 150 * Random.Shared.Next( -1, 2 ), 430 ); // the three on its roof
		_fx.Spark( _aerial.Parent.WorldTransform.PointToWorld( insulator ) );
	}

	// Degrees the turret has to turn from straight ahead.
	private float YawTo( Vector3 target )
	{
		var to = target - WorldPosition;
		var yaw = MathF.Atan2( to.y, to.x ) * 180f / MathF.PI;
		return Math.Clamp( MathX.DeltaDegrees( _bodyYaw, yaw ), -TurretReach, TurretReach );
	}

	private void PoseGuns()
	{
		_turret.LocalRotation = Rotation.FromYaw( _turretYaw );
		for ( var i = 0; i < _guns.Length; i++ )
		{
			_recoil[i] = MathF.Max( 0f, _recoil[i] - Time.Delta );
			var since = 1f - (_recoil[i] / RecoilSeconds); // back in a tenth of the time, then slowly out again
			var back = _recoil[i] <= 0f ? 0f : since < 0.1f ? since / 0.1f : 1f - ((since - 0.1f) / 0.9f);
			var up = Rotation.FromPitch( -_elevation );
			_guns[i].LocalRotation = up;
			_guns[i].LocalPosition = GunPivot.WithY( i == 0 ? GunPivot.y : -GunPivot.y ) - (up.Forward * (back * Recoil));
		}
	}

	private GameObject Part( GameObject parent, string model, Vector3 at )
	{
		var part = Body( parent, model, 0f );
		part.GameObject.Name = model;
		part.GameObject.LocalPosition = at;
		Paint( part );
		return part.GameObject;
	}

	private void Paint( ModelRenderer body )
	{
		if ( _tint is { } c )
		{
			body.Tint = new Color( c.r * GhostGain, c.g * GhostGain, c.b * GhostGain, 1f );
		}
	}

	private static ModelRenderer Body( GameObject parent, string model, float yaw )
	{
		var go = new GameObject( true, "Model" );
		go.Parent = parent;
		go.LocalRotation = Rotation.FromYaw( yaw );
		var r = go.AddComponent<ModelRenderer>();
		r.Model = Model.Load( $"models/emplacements/{model}.vmdl" );
		return r;
	}

	private static string ModelOf( ShownEmplacement state ) => state switch
	{
		{ Kind: EmplacementKind.Mine, Destroyed: true } => "mine_wreck",
		{ Kind: EmplacementKind.DecoyHulk, Destroyed: true } => "decoyhulk_wreck",
		{ Destroyed: true } => "wreck",
		{ Kind: { } kind } => kind.ToString().ToLowerInvariant(),
		_ => "unknown",
	};

	private void Build( float yaw )
	{
		_model = ModelOf( State );
		_bodyYaw = yaw;
		_clock = (GameObject.Id.GetHashCode() & 1023) * 0.05f; // two batteries don't swing in step
		var body = Body( GameObject, _model, yaw );
		Paint( body );
		if ( _tint is null && State.Kind is { } afloat && Emplacements.IsAfloat( afloat ) )
		{
			var hulk = afloat == EmplacementKind.DecoyHulk;
			var rider = body.GameObject.AddComponent<WaveRider>(); // floats, while its label stays put
			rider.Anchor = WorldPosition - new Vector3( 0, 0, hulk ? 25f : 50f ); // deep enough that no trough bares its underside
			rider.Wobble = hulk ? 3f : 5f;
			if ( hulk )
			{
				rider.Yaw = yaw;
				rider.Drift = 7f; // on its anchor chain, it must not swing into a neighbouring ship
			}
		}

		if ( !State.Destroyed && State.Kind == EmplacementKind.JammingStation )
		{
			_aerial = Part( body.GameObject, "jammingstation_aerial", AerialPivot );
			_aerial.LocalRotation = Rotation.FromYaw( _clock * 40f );
		}
		else if ( !State.Destroyed && State.Kind == EmplacementKind.CoastalBattery )
		{
			_turret = Part( body.GameObject, "coastalbattery_turret", TurretPivot );
			_guns[0] = Part( _turret, "coastalbattery_gun", GunPivot );
			_guns[1] = Part( _turret, "coastalbattery_gun", GunPivot.WithY( -GunPivot.y ) );
			_elevation = State.Reload == 0 ? RestElevation : 0f;
			PoseGuns();
		}
		else if ( !State.Destroyed && _tint is null && State.Kind == EmplacementKind.DecoyHulk )
		{
			// Somebody keeps a smoky stove going under the funnel, so that it passes for a ship under steam.
			var smoke = Vfx.Spawn( body.GameObject, "Stove smoke", body.WorldTransform.PointToWorld( HulkFunnel ), new Vfx.Spec
			{
				LifeMin = 2.4f,
				LifeMax = 3.8f,
				Size = 260f,
				SizeCurve = new[] { (0f, 0.5f), (1f, 2.4f) },
				AlphaCurve = new[] { (0f, 0f), (0.2f, 0.7f), (1f, 0f) },
				Colors = new[] { Vfx.Smoke( 0.12f ), Vfx.Smoke( 0.36f ) },
				Speed = 25f,
				Push = new Vector3( 80f, 35f, 170f ),
				Damping = 0.4f,
				Rate = 5f,
				Loop = true,
				Radius = 24f,
				Max = 24,
				PreWarm = 2f,
			} );
			smoke.LocalRotation = Rotation.Identity;
		}

		var go = new GameObject( true, "Label" ) { Parent = GameObject };
		go.LocalPosition = new Vector3( 0, 0, 1250 );
		_label = go.AddComponent<TextRenderer>();
		_label.FontSize = 64;
		_label.FontWeight = 800;
		_label.Billboard = TextRenderer.BillboardMode.Always;
		_label.HorizontalAlignment = TextRenderer.HAlignment.Center;
		Write();
	}

	private void Write()
	{
		_label.Scale = State.Kind is null ? 10f : 6f;
		_label.Color = State.Destroyed ? new Color( 1.2f, 1.2f, 1.2f ) : State.Reload > 0 ? new Color( 2.2f, 1.6f, 0.65f ) : new Color( 3f, 3f, 3f );
		var name = State.Kind is { } kind ? NameOf( kind ) : "?";
		_label.Text = State.Destroyed ? $"× {name}" : State.Reload > 0 ? $"{name} ({State.Reload})" : name;
	}

	/// <summary>The localized name of a kind.</summary>
	public static string NameOf( EmplacementKind kind ) => Loc.T( $"emplacement.{kind.ToString().ToLowerInvariant()}.name" );
}
