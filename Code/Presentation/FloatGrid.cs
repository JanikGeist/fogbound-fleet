using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>
/// The physical part of one zone's grid (art direction §3.1, ADR-0010, ADR-0014): beads along the cell edges, heavier yellow
/// beads on the border, spar buoys at the corners and a coordinate buoy with a label per column and row. The foam lines
/// themselves stay in the <see cref="GridOverlay"/> texture (a decal on the water); the floats sit on them.
/// <para>The floats sit on the water as the engine draws it for the camera (<see cref="OceanWaves.DrawnHeight"/>), tilted with its
/// facet, at the place where they cover their spot of the steady grid on screen (<see cref="OceanWaves.SteadySeat"/>, ADR-0034): from the tactical camera the water mesh is coarse and drops the short waves, and floats on the full sea sank into it.
/// The labels hold a fixed height above the sea's crests, so they read steadily while the buoys bob beneath them.</para>
/// <para>Cost: every float kind is one <see cref="SceneModelInstances"/> (4 draws per zone, no object per float). Heights are
/// sampled at <see cref="UpdateHz"/>, not every frame; floats sharing a mesh cell share its vertices. The only per-float CPU work
/// is that sample and one <see cref="Transform"/> write; the labels are one <see cref="TextRenderer"/> per buoy.</para>
/// </summary>
public sealed class FloatGrid : Component
{
	/// <summary>How often the floats are re-seated on the swell (their motion is slow; 30 Hz is smooth and halves the cost).</summary>
	public const float UpdateHz = 30f;

	private const float BeadRadius = 76f;
	private const float BorderBeadRadius = 108f;
	private const float BuoyRadius = 135f;
	private const float SparRadius = 105f;
	private const float LampLightSize = 760f;
	private const float LampRadius = 125f; // covers the bead it stands on

	/// <summary>Label height above the mean sea per inch of wave height: the drawn crests stay below about 0.4 of it.</summary>
	private const float LabelSeaLift = 0.4f;

	private static readonly Color Foam = new( 1f, 1f, 0.97f );
	private static readonly Color Yellow = new( 0.98f, 0.78f, 0.12f );
	private static readonly Color Luminous = new( 0.7f, 1f, 1f );
	private static readonly Color LuminousBorder = new( 1f, 0.95f, 0.35f );

	private static readonly Color LampColor = new( 1f, 0.62f, 0.2f );

	private static readonly Color LampLight = new( 2.6f, 1.25f, 0.35f );

	private sealed class Group
	{
		public SceneModelInstances Objects;
		public Vector3[] Base;
		public Vector3[] Seats; // where each float sat last, on the drawn water
		public float Radius;
		public Transform[] Transforms;
	}

	private static int _zones;

	private readonly List<Group> _groups = new();
	private readonly List<(GameObject Label, int Index, float Lift)> _labels = new();
	private Group _beads;
	private Group _border;
	private Group _buoys;
	private Group _spars;
	private WaterBody _water;
	private float _next;
	private bool _highContrast;
	private float _labelScale = 1f;
	private float _boost = -1f;
	private ConditionsDirector _conditions;
	private Group _lamps;
	private readonly List<SpriteRenderer> _lampLights = new();
	private float _lampLevel;
	private float _lampTarget;

	/// <summary>Brightness of the lamps now, 0 (off) to 1; the sea fog glows with it.</summary>
	public float LampLevel => _lampLevel;

	/// <summary>
	/// Lights the floats at <paramref name="points"/> (local to the zone) as small warm lamps: the quarter a fleet order gave away
	/// (GDD §4.4). They come up softly and stay until <see cref="LampsOut"/>.
	/// </summary>
	public void LightLamps( IEnumerable<(float X, float Y)> points )
	{
		RemoveLamps();
		var origin = WorldPosition;
		_lamps = Add( FloatMeshes.Bead(), points.Select( p => origin + new Vector3( p.X, p.Y, 0 ) ).ToArray(), LampRadius );
		foreach ( var p in _lamps.Base )
		{
			// The light itself: a small additive sprite over the float (instanced floats have no glow of their own).
			var go = new GameObject( true, "Lamp" );
			go.Parent = GameObject;
			go.WorldPosition = p;
			var s = go.AddComponent<SpriteRenderer>();
			s.Sprite = Sprite.FromTexture( Vfx.Soft );
			s.Additive = true;
			s.Lighting = false;
			s.Size = new Vector2( LampLightSize, LampLightSize );
			_lampLights.Add( s );
		}

		_lampTarget = 1f;
		_lampLevel = 0f;
		ApplyLamps();
		_next = 0f;
	}

	/// <summary>Lets the lamps fade out.</summary>
	public void LampsOut() => _lampTarget = 0f;

	private void ApplyLamps()
	{
		if ( _lamps is not null )
		{
			_lamps.Objects.ColorTint = Color.Lerp( Foam, LampColor, _lampLevel );
			foreach ( var l in _lampLights.Where( l => l.IsValid() ) )
			{
				l.Color = new Color( LampLight.r * _lampLevel, LampLight.g * _lampLevel, LampLight.b * _lampLevel, 1f );
			}
		}
	}

	private void RemoveLamps()
	{
		if ( _lamps is not null )
		{
			_groups.Remove( _lamps );
			_lamps.Objects?.Delete();
			_lamps = null;
			_lampLights.ForEach( l => l.GameObject?.Destroy() );
			_lampLights.Clear();
		}
	}

	private void UpdateLamps()
	{
		if ( _lamps is null || (_lampLevel == _lampTarget && _lampTarget > 0f) )
		{
			return;
		}

		_lampLevel = _lampLevel.Approach( _lampTarget, Time.Delta * 1.8f );
		ApplyLamps();
		if ( _lampLevel <= 0f && _lampTarget <= 0f )
		{
			RemoveLamps();
		}
	}

	/// <summary>Floats drawn (diagnostics and perf notes).</summary>
	public int FloatCount => _groups.Sum( g => g.Base.Length );

	/// <summary>Total height samples taken so far (diagnostics: proves the update is throttled).</summary>
	public int SampleCount { get; private set; }

	/// <summary>High-contrast look: luminous beads, bigger labels (GDD §13).</summary>
	public bool HighContrast
	{
		get => _highContrast;
		set
		{
			_highContrast = value;
			ApplyLook();
		}
	}

	/// <summary>Builds the floats for <paramref name="frame"/>. <paramref name="labelScale"/> grows labels in far zones (PoC F14).</summary>
	public void Build( ZoneFrame frame, GridShape grid, float labelScale )
	{
		Clear();
		_labelScale = labelScale;
		var math = frame.GridMath;
		var origin = frame.WorldPosition;
		Vector3[] At( IEnumerable<(float X, float Y)> pts ) => pts.Select( p => origin + new Vector3( p.X, p.Y, 0 ) ).ToArray();

		Func<Coord, bool> land = c => grid.IsLand( c );
		_beads = Add( FloatMeshes.Bead(), At( FloatGridMath.LineBeads( math, land ) ), BeadRadius );
		_border = Add( FloatMeshes.Bead(), At( FloatGridMath.BorderBeads( math, land ) ), BorderBeadRadius );
		_spars = Add( FloatMeshes.Spar(), At( FloatGridMath.Corners( math ) ), SparRadius );

		var coord = FloatGridMath.CoordBuoys( math );
		_buoys = Add( FloatMeshes.Buoy(), At( coord.Select( b => (b.X, b.Y) ) ), BuoyRadius * labelScale );
		for ( var i = 0; i < coord.Count; i++ )
		{
			_labels.Add( (Label( coord[i].Label ), i, BuoyRadius * labelScale * 3.3f) );
		}

		ApplyLook();
		Update( force: true );
		_next += (_zones++ & 1) * 0.5f / UpdateHz; // the two zones take turns, so no frame carries both updates
	}

	protected override void OnUpdate()
	{
		ApplyBoost();
		UpdateLamps();
		Update( force: false );
	}

	// Beads, border and labels brighten in bad weather and dusk (ConditionsDirector.GridBoost) so they stay readable against the grey.
	private void ApplyBoost()
	{
		_conditions ??= Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		var boost = _conditions.IsValid() ? _conditions.GridBoost : 0f;
		if ( _beads is null || MathF.Abs( boost - _boost ) < 0.004f )
		{
			return;
		}

		_boost = boost;
		ApplyLook();
	}

	protected override void OnDestroy() => Clear();

	private Group Add( Model model, Vector3[] positions, float radius )
	{
		var g = new Group
		{
			Base = positions,
			Seats = positions.ToArray(),
			Radius = radius,
			Transforms = new Transform[positions.Length],
			Objects = new SceneModelInstances( Scene.SceneWorld, model ),
		};
		g.Objects.Flags.CastShadows = false;
		_groups.Add( g );
		return g;
	}

	private void Clear()
	{
		foreach ( var g in _groups )
		{
			g.Objects?.Delete();
		}

		_groups.Clear();
		_lamps = null;
		_lampLights.ForEach( l => l.GameObject?.Destroy() );
		_lampLights.Clear();
		foreach ( var l in _labels )
		{
			if ( l.Label.IsValid() )
			{
				l.Label.Destroy();
			}
		}

		_labels.Clear();
	}

	private GameObject Label( string text )
	{
		var go = new GameObject( true, $"Label {text}" );
		go.Parent = GameObject;
		var tr = go.AddComponent<TextRenderer>();
		tr.Text = text;
		tr.FontSize = 64;
		tr.FontWeight = 800;
		tr.Billboard = TextRenderer.BillboardMode.Always;
		tr.HorizontalAlignment = TextRenderer.HAlignment.Center;
		return go;
	}

	private void ApplyLook()
	{
		if ( _beads is null )
		{
			return;
		}

		var lift = 1f + (1.6f * MathF.Max( _boost, 0f ));
		_beads.Objects.ColorTint = (_highContrast ? Luminous : Foam) * lift;
		_border.Objects.ColorTint = (_highContrast ? LuminousBorder : Yellow) * lift;
		_buoys.Objects.ColorTint = Yellow;
		_spars.Objects.ColorTint = Yellow;
		foreach ( var l in _labels )
		{
			var tr = l.Label.Components.Get<TextRenderer>();
			tr.Scale = (_highContrast ? 12f : 9.5f) * _labelScale;
			tr.Color = (_highContrast ? new Color( 1f, 0.97f, 0.5f ) : new Color( 1f, 0.97f, 0.8f )) * (1f + (0.5f * MathF.Max( _boost, 0f )));
		}
	}

	private void Update( bool force )
	{
		if ( _beads is null )
		{
			return;
		}

		if ( !_water.IsValid() )
		{
			_water = Scene.GetAllComponents<WaterBody>().FirstOrDefault();
		}

		if ( !force && Time.Now < _next )
		{
			return;
		}

		_next = Time.Now + (1f / UpdateHz);
		var waves = _water.IsValid() && _water.Waves;
		var eye = Scene.Camera.IsValid() ? Scene.Camera.WorldPosition : new Vector3( 0, 0, 1e6f );
		if ( waves )
		{
			OceanWaves.SetView( _water, Scene.Camera );
		}

		foreach ( var g in _groups )
		{
			for ( var i = 0; i < g.Base.Length; i++ )
			{
				var p = g.Base[i];
				var tilt = Rotation.Identity;
				if ( waves )
				{
					p = OceanWaves.SteadySeat( _water, p, eye, g.Seats[i], force ? 3 : 1, out var normal );
					g.Seats[i] = p;
					tilt = Rotation.FromToRotation( Vector3.Up, normal );
					SampleCount++;
				}

				g.Transforms[i] = new Transform( p + (tilt.Up * (g.Radius * 0.15f)), tilt, g.Radius );
			}

			g.Objects.SetInstances( g.Transforms );
			if ( g == _lamps )
			{
				for ( var i = 0; i < _lampLights.Count; i++ )
				{
					_lampLights[i].WorldPosition = g.Transforms[i].Position + new Vector3( 0, 0, 130 );
				}
			}
		}

		// The labels don't ride the waves: they hold a height above the crests, so they stay still and the water never hides them.
		var sea = waves ? _water.WaveHeight * OceanWaves.HeightScale * LabelSeaLift : 0f;
		foreach ( var (label, index, lift) in _labels )
		{
			var p = _buoys.Base[index];
			label.WorldPosition = new Vector3( p.x, p.y, lift + sea );
		}
	}
}
