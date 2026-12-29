using Schiffe.Core.Flags;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>
/// A ship: the meshes of its class (<see cref="ShipModels"/>, modelled or procedural, ADR-0029) anchored on its cells through the <see cref="ZoneFrame"/>,
/// painted in a <see cref="ShipLivery"/>. It floats on the waves (<see cref="ShipFloat"/>), makes foam where the sea meets its hull (<see cref="HullFoam"/>) and spray where it slams into it (<see cref="ShipSpray"/>), shows
/// per-cell battle damage and lists a little with each hit. Hidden-information rule: an enemy ship gets a <see cref="ShipView"/> only once it
/// is revealed (sunk with its position, or the end-of-match reveal), so it can't leak through rendering.
/// </summary>
public sealed class ShipView : Component
{
	private const float MaxList = 5f;

	private readonly Dictionary<ShipPart, ModelRenderer> _parts = new();
	private List<(ShipPart Part, ModelRenderer R)>[] _damage = System.Array.Empty<List<(ShipPart, ModelRenderer)>>();
	private int[] _slotOfCell = System.Array.Empty<int>();
	private bool[] _slotHit = System.Array.Empty<bool>();
	private ShipModelSet _set;
	private float _sink;
	private float _sinkTarget;
	private ShipFloat _float;
	private HullFoam _foam;
	private WreckDecor _wreck;
	private readonly List<ModelRenderer> _aircraft = new();
	private GameObject _scout;
	private bool _scoutAboard = true;
	private bool _aircraftAboard = true;
	private float _sinkSpeed = 0.8f;
	private ShipLivery _livery = ShipLivery.Nordmark;
	private float _listSide = 1f;
	private GameObject _models;
	private FlagCloth _cloth;
	private FlagDesign _flag;

	/// <summary>The cells this ship covers.</summary>
	public ShipPlacement Placement { get; private set; }

	/// <summary>The kinematic float that moves the ship on the waves.</summary>
	public ShipFloat Float => _float;

	/// <summary>The hull foam. Every <see cref="ShipView"/> is visible by construction, so every ship has one.</summary>
	public HullFoam Foam => _foam;

	/// <summary>True once it is shown as sunk.</summary>
	public bool IsSunk { get; private set; }

	/// <summary>Number of cells shown as damaged.</summary>
	public int DamagedCells => _slotHit.Count( h => h );

	/// <summary>Paint scheme while afloat (a sunk ship is shown burnt).</summary>
	public ShipLivery Livery
	{
		get => _livery;
		set
		{
			_livery = value;
			ApplyLivery();
		}
	}

	/// <summary>The flag it flies, which can change at any time; null (as created) or <see cref="FlagDesign.NoFlag"/> for none, not even a staff.</summary>
	public FlagDesign Flag
	{
		get => _flag;
		set
		{
			_flag = value;
			if ( value is null or { IsNone: true } )
			{
				if ( _cloth.IsValid() )
				{
					_cloth.GameObject.Destroy();
				}

				_cloth = null;
			}
			else if ( _cloth.IsValid() )
			{
				_cloth.Design = value;
			}
			else if ( _sink < 1f )
			{
				_cloth = FlagCloth.Create( _models, _set.Id, value );
				if ( IsSunk )
				{
					_cloth.Sinking = _sink;
				}
			}
		}
	}

	/// <summary>Middle of the flag's edge at the staff, or null without a flag.</summary>
	public Vector3? FlagPosition => _cloth.IsValid() ? _cloth.Middle : null;

	/// <summary>Triangles of this ship's class mesh (for budgets).</summary>
	public int Triangles => _set?.Triangles ?? 0;

	/// <summary>False once the scout has left the catapult (a class without one ignores it).</summary>
	public bool ScoutAboard
	{
		get => _scoutAboard;
		set
		{
			_scoutAboard = value;
			if ( _scout.IsValid() )
			{
				_scout.Enabled = value && _aircraftAboard;
			}
		}
	}

	/// <summary>False leaves every aircraft off the ship (the placement ghost).</summary>
	public bool AircraftAboard
	{
		get => _aircraftAboard;
		set
		{
			_aircraftAboard = value;
			foreach ( var r in _aircraft )
			{
				r.GameObject.Enabled = value && (r.GameObject != _scout || _scoutAboard);
			}
		}
	}

	/// <summary>A point of the ship model in the world now, riding the waves.</summary>
	public Vector3 PointToWorld( Vector3 shipSpace ) => WorldTransform.PointToWorld( shipSpace * ModelScale );

	private float ModelScale => GameObject.Children.Count > 0 ? GameObject.Children[0].LocalScale.x : 1f;

	/// <summary>Creates a ship view under <paramref name="parent"/> on the zone's cells.</summary>
	public static ShipView Create( GameObject parent, ZoneFrame frame, ShipPlacement placement, ShipLivery livery, string name )
	{
		var go = new GameObject( true, name );
		go.Parent = parent;
		var view = go.AddComponent<ShipView>();
		view._livery = livery;
		view.Build( frame, placement );
		return view;
	}

	/// <summary>Places the ship on its cells and builds its meshes (shared models, one renderer per part group).</summary>
	public void Build( ZoneFrame frame, ShipPlacement placement )
	{
		Placement = placement;
		var cs = frame.CellSize;
		var scale = cs / ShipModels.CellSize;
		var yaw = ZoneFrame.ShipYaw( placement.Orientation );
		WorldPosition = frame.ShipCentre( placement.Origin, placement.Orientation, placement.Length );
		WorldRotation = Rotation.FromYaw( yaw );

		_set = ShipModels.Get( ShipModels.ClassOf( placement.ClassId.Value, placement.Length ) );
		var models = new GameObject( true, "Models" );
		models.Parent = GameObject;
		models.LocalScale = scale;
		_models = models;
		foreach ( var (part, model) in _set.Parts )
		{
			var r = Renderer( models, part.ToString(), model );
			_parts[part] = r;
		}

		// Which model slot (stern to bow) each of the ship's cells is on.
		var forward = Rotation.FromYaw( yaw ).Forward;
		var cells = placement.Cells;
		_slotOfCell = new int[cells.Count];
		for ( var i = 0; i < cells.Count; i++ )
		{
			var along = Vector3.Dot( frame.CellCentre( cells[i] ) - WorldPosition, forward );
			_slotOfCell[i] = Math.Clamp( (int)MathF.Floor( (along / cs) + (_set.Cells * 0.5f) ), 0, _set.Cells - 1 );
		}

		_slotHit = new bool[_set.Cells];
		_damage = new List<(ShipPart, ModelRenderer)>[_set.Cells];
		for ( var k = 0; k < _set.Cells; k++ )
		{
			_damage[k] = new List<(ShipPart, ModelRenderer)>();
			foreach ( var (part, model) in _set.Damage[k] )
			{
				var r = Renderer( models, $"Damage {k} {part}", model );
				r.Enabled = false;
				r.RenderType = ModelRenderer.ShadowRenderType.Off;
				_damage[k].Add( (part, r) );
			}
		}

		if ( ShipAssets.Catapult( _set.Id ) is { } catapult )
		{
			_scout = Aircraft( models, "floatplane", catapult.Position, Rotation.FromYaw( catapult.Yaw ), OrderFlyer.ScoutHub );
			_scout.Enabled = _scoutAboard;
		}

		foreach ( var (x, y, planeYaw, folded) in ShipAssets.DeckPark( _set.Id ) )
		{
			var stand = OrderFlyer.Standing( new Vector3( x, y, ShipAssets.FlightDeck ), Rotation.FromYaw( planeYaw ), OrderFlyer.TailDown );
			var plane = Aircraft( models, folded ? "plane_folded" : "plane", stand.Position, stand.Rotation, OrderFlyer.PlaneHub );
			if ( !folded )
			{
				Renderer( plane, "Gear", Model.Load( "models/orders/plane_gear.vmdl" ) ).LocalPosition = OrderFlyer.GearPivot; // the folded model has its own
			}
		}

		ApplyLivery();

		_float = GameObject.Components.GetOrCreate<ShipFloat>();
		_float.Length = _set.Length * scale;
		_float.Beam = _set.Beam * scale;
		_float.Anchor = WorldPosition;
		var deck = _set.Freeboard;
		_float.Freeboard = x => deck( x / scale ) * scale;
		_float.Yaw = yaw;
		_float.Sink = _sink;

		_foam = GameObject.Components.GetOrCreate<HullFoam>();
		_foam.Length = _float.Length;
		_foam.Beam = _float.Beam;
		_foam.Floater = _float;
		var set = _set;
		_foam.SideY = ( x, z ) => set.SideY( x / scale, z / scale ) * scale; // the model's own waterline
		_foam.MaxLength = placement.Length * cs; // the foam stays inside the ship's own cells (PoC F17)
		_foam.MaxBeam = cs;

		var spray = GameObject.Components.GetOrCreate<ShipSpray>();
		spray.Floater = _float;
		spray.Freeboard = deck( 0f ) * scale;
	}

	/// <summary>
	/// The muzzle of a forward gun in world space (rides the waves with the ship). <paramref name="volleyIndex"/> rotates through the
	/// turrets so a salvo comes from several guns.
	/// </summary>
	public Vector3 Muzzle( int volleyIndex )
	{
		if ( _set is null || _set.Muzzles.Length == 0 )
		{
			return WorldPosition + (WorldRotation.Forward * Placement.Length * 350f) + new Vector3( 0, 0, 380 );
		}

		return PointToWorld( _set.Muzzles[Math.Abs( volleyIndex ) % _set.Muzzles.Length] );
	}

	/// <summary>Shows the damage of a hit on <paramref name="cell"/> (a no-op if the ship doesn't cover it or it is already shown).</summary>
	public void MarkHit( Coord cell )
	{
		var cells = Placement.Cells;
		for ( var i = 0; i < cells.Count; i++ )
		{
			if ( cells[i] == cell )
			{
				ShowDamage( _slotOfCell[i] );
				return;
			}
		}
	}

	private void ShowDamage( int slot )
	{
		if ( slot < 0 || slot >= _slotHit.Length || _slotHit[slot] )
		{
			return;
		}

		_slotHit[slot] = true;
		foreach ( var (_, r) in _damage[slot] )
		{
			r.Enabled = true;
		}

		// The ship settles toward the wounded side: the first hit decides which, more hits list it further (not once it is going down).
		if ( DamagedCells == 1 )
		{
			_listSide = slot % 2 == 0 ? 1f : -1f;
		}

		if ( _float is not null )
		{
			_float.DamageList = _listSide * MathF.Min( MaxList, DamagedCells * 1.6f );
		}
	}

	/// <summary>How far the sinking has gone, 0 afloat .. 1 settled.</summary>
	public float SinkProgress => _sink;

	/// <summary>True while the ship is still going down.</summary>
	public bool IsSinking => IsSunk && _sink < _sinkTarget;

	/// <summary>
	/// Shows the ship as sunk: every section scorched, it lists, noses down and settles low in the water over <paramref name="seconds"/>,
	/// darkens to a burnt wreck, and leaves an oil slick and debris. <paramref name="instant"/> skips the animation (rebuild from the
	/// boards, cinematics Off).
	/// </summary>
	public void SetSunk( bool instant = false, float seconds = 1.25f )
	{
		if ( IsSunk )
		{
			return;
		}

		IsSunk = true;
		_sinkTarget = 1f;
		_sinkSpeed = seconds > 0.05f ? 1f / seconds : 20f;
		if ( instant )
		{
			_sink = 1f;
		}

		for ( var k = 0; k < _slotHit.Length; k++ )
		{
			ShowDamage( k );
		}

		ApplyLivery();
		_wreck = WreckDecor.Create( GameObject.Parent, WorldPosition.WithZ( 0 ), _float.Length, _float.Yaw, $"Wreck {GameObject.Name}" );
		Apply();
	}

	/// <summary>Jumps the sinking to its end (the player skipped the sequence).</summary>
	public void FinishSinking()
	{
		if ( IsSunk )
		{
			_sink = _sinkTarget;
			Apply();
		}
	}

	protected override void OnUpdate()
	{
		if ( _sink >= _sinkTarget )
		{
			return;
		}

		_sink = MathF.Min( _sinkTarget, _sink + (Time.Delta * _sinkSpeed) );
		Apply();
	}

	protected override void OnDestroy()
	{
		if ( _wreck.IsValid() )
		{
			_wreck.GameObject.Destroy();
		}
	}

	private void Apply()
	{
		// Ease in: a ship hangs on for a moment, then goes quickly.
		var e = _sink * _sink * (3f - (2f * _sink));
		if ( _float is not null )
		{
			_float.Sink = e;
		}

		if ( _wreck.IsValid() )
		{
			_wreck.Amount = MathF.Min( 1f, _sink * 1.6f );
		}

		if ( _cloth.IsValid() )
		{
			_cloth.Sinking = _sink;
		}
	}

	private void ApplyLivery()
	{
		var l = IsSunk ? _livery.Burnt() : _livery;
		foreach ( var (part, r) in _parts )
		{
			var gain = _set?.TintGain ?? 1f;
			r.Tint = Lift( l.Camo.Pattern >= CamoPattern.Jubilee ? ShipCamo.PartTint( l.Of( part ) ) : l.Of( part ), gain );
			if ( ShipCamo.Covers( part ) )
			{
				var (a, b) = l.CamoOf( part );
				if ( l.Camo.Pattern >= CamoPattern.Jubilee )
				{
					(a, b) = (ShipCamo.PatternPaint( a ), ShipCamo.PatternPaint( b ));
				}

				r.Attributes.Set( "CamoPattern", (float)l.Camo.Pattern );
				r.Attributes.Set( "CamoColorA", Rgb( Lift( a, gain ) ) );
				r.Attributes.Set( "CamoColorB", Rgb( Lift( b, gain ) ) );
				r.Attributes.Set( "CamoColorC", Rgb( Lift( ShipCamo.PatternPaint( l.Camo.C ), gain ) ) );
				r.Attributes.Set( "CamoColorD", Rgb( Lift( ShipCamo.PatternPaint( l.Camo.D ), gain ) ) );
				r.Attributes.Set( "CamoSeed", CamoMath.Seed( _set?.Id ?? "" ) ); // each class has its own layout
				r.Attributes.Set( "CamoClass", (float)CamoMath.ClassIndex( _set?.Id ) );
				r.Attributes.Set( "CamoPart", (float)ShipCamo.PartIndex( part ) );
			}
		}

		foreach ( var r in _aircraft )
		{
			r.Tint = IsSunk ? new Color( 0.3f, 0.28f, 0.27f ) : Color.White; // their own paint, burnt with the ship
		}

		foreach ( var slot in _damage )
		{
			foreach ( var (part, r) in slot )
			{
				r.Tint = l.Of( part );
			}
		}
	}

	/// <summary>Scales a paint colour by a linear factor (tints are sRGB).</summary>
	private static Color Lift( Color c, float gain )
	{
		if ( gain == 1f )
		{
			return c;
		}

		var k = MathF.Pow( gain, 1f / 2.2f );
		return new Color( MathF.Min( 1f, c.r * k ), MathF.Min( 1f, c.g * k ), MathF.Min( 1f, c.b * k ), c.a );
	}

	private static Vector3 Rgb( Color c ) => new( c.r, c.g, c.b );

	private GameObject Aircraft( GameObject parent, string model, Vector3 at, Rotation rotation, Vector3 hub )
	{
		var r = Renderer( parent, model, Model.Load( $"models/orders/{model}.vmdl" ) );
		r.LocalPosition = at;
		r.LocalRotation = rotation;
		r.LocalScale = OrderFlyer.PlaneScale;
		_aircraft.Add( r );
		Renderer( r.GameObject, "Propeller", Model.Load( "models/orders/propeller.vmdl" ) ).LocalPosition = hub;
		return r.GameObject;
	}

	private static ModelRenderer Renderer( GameObject parent, string name, Model model )
	{
		var go = new GameObject( true, name );
		go.Parent = parent;
		go.LocalTransform = global::Transform.Zero;
		var r = go.AddComponent<ModelRenderer>();
		r.Model = model;
		return r;
	}
}
