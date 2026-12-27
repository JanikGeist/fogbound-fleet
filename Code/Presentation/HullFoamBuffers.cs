namespace Schiffe.Presentation;

/// <summary>
/// What the ocean shader draws the hull foam from (ADR-0025), one per water body: every visible ship's pose, its real waterline
/// (the hull side's half-beam at several heights, from the ship model) and a few seconds of history of the water working against
/// its hull at stations along both sides. The shader finds each water pixel's distance to the hull where the water actually meets it
/// and reads the history back at the time the foam there left the hull, so a slap bursts at the hull and rolls outward.
/// <para>
/// <see cref="HullFoam"/> components register here. Only visible ships have one (pillar 4), so a hidden ship sends nothing to the GPU.
/// </para>
/// </summary>
public sealed class HullFoamBuffers : Component
{
	/// <summary>Ships the textures hold.</summary>
	public const int MaxShips = 24;

	/// <summary>History stations per side, stern to bow.</summary>
	public const int Stations = 16;

	/// <summary>Waterline profile columns, stern to bow.</summary>
	public const int ProfileColumns = 64;

	/// <summary>History length in samples (ring buffer).</summary>
	public const int HistoryColumns = 256;

	/// <summary>RGBA texels of pose data per ship.</summary>
	public const int PoseTexels = 4;

	/// <summary>Heights (world units, relative to the hull's rest waterline) at which the profile holds the hull's half-beam.</summary>
	public static readonly float[] Levels = { -200f, -70f, 60f, 190f };

	private readonly HullFoam[] _slots = new HullFoam[MaxShips];
	private readonly float[] _pose = new float[PoseTexels * 4 * MaxShips];
	private readonly float[] _shape = new float[ProfileColumns * 4 * MaxShips];
	private readonly float[] _column = new float[MaxShips * 2 * Stations];
	private readonly float[] _clear = new float[HistoryColumns * 2 * Stations];
	private readonly bool[] _sampled = new bool[MaxShips];
	private readonly float[] _age = new float[MaxShips];
	private Texture _poseTexture;
	private Texture _shapeTexture;
	private Texture _historyTexture;
	private bool _shapeDirty;
	private int _head;
	private float _accumulator;
	private float _rate = 20f;
	private WaterBody _water;
	private ConditionsDirector _conditions;

	/// <summary>Ships registered right now (verification).</summary>
	public int Count => _slots.Count( s => s is not null );

	/// <summary>The buffers of the scene's water, created on first use; null without a water body.</summary>
	public static HullFoamBuffers For( Scene scene )
	{
		var water = scene.GetAllComponents<WaterBody>().FirstOrDefault();
		return water.IsValid() ? water.GameObject.Components.GetOrCreate<HullFoamBuffers>() : null;
	}

	internal bool Register( HullFoam ship )
	{
		if ( Array.IndexOf( _slots, ship ) >= 0 )
		{
			return true;
		}

		var slot = Array.IndexOf( _slots, null );
		if ( slot < 0 )
		{
			return false;
		}

		_slots[slot] = ship;
		ship.BuildProfile( new Span<float>( _shape, slot * ProfileColumns * 4, ProfileColumns * 4 ) );
		_shapeDirty = true;
		// Whatever the slot's last ship left in the history must not show on this one.
		_historyTexture?.Update<float>( _clear, 0, slot * 2 * Stations, HistoryColumns, 2 * Stations );
		return true;
	}

	internal void Unregister( HullFoam ship )
	{
		var slot = Array.IndexOf( _slots, ship );
		if ( slot >= 0 )
		{
			_slots[slot] = null;
		}
	}

	protected override void OnStart()
	{
		var quality = Schiffe.Game.SettingsStore.Current.GraphicsQuality;
		_rate = Schiffe.Core.Settings.GraphicsProfile.For( quality ).HullFoamRate;
		_poseTexture = Create( PoseTexels, MaxShips, ImageFormat.RGBA32323232F, 16, "hull_foam_pose" );
		_shapeTexture = Create( ProfileColumns, MaxShips, ImageFormat.RGBA32323232F, 16, "hull_foam_shape" );
		_historyTexture = Create( HistoryColumns, MaxShips * 2 * Stations, ImageFormat.R32F, 4, "hull_foam_history" );
	}

	private static Texture Create( int width, int height, ImageFormat format, int bytesPerTexel, string name ) =>
		Texture.Create( width, height, format ).WithDynamicUsage().WithData( new byte[width * height * bytesPerTexel] ).WithName( name ).Finish();

	protected override void OnDestroy()
	{
		Scene?.RenderAttributes.Set( "OceanHullCount", 0 );
		_poseTexture?.Dispose();
		_shapeTexture?.Dispose();
		_historyTexture?.Dispose();
	}

	protected override void OnUpdate()
	{
		if ( _historyTexture is null )
		{
			return;
		}

		_water ??= Components.Get<WaterBody>();
		if ( !_conditions.IsValid() )
		{
			_conditions = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		}

		// Each ship samples once per history step, spread over the step's frames (no spike when ten ships sample at once); the
		// column goes up when the step is over, so the shader reads every ship at the same head.
		var step = 1f / _rate;
		_accumulator = MathF.Min( _accumulator + Time.Delta, step * 4f );
		var sea = HullFoam.SeaNow.From( _water, _conditions );
		var used = Array.FindLastIndex( _slots, x => x is not null ) + 1;
		var due = (int)MathF.Ceiling( used * MathF.Min( _accumulator / step, 1f ) );
		for ( var slot = 0; slot < due; slot++ )
		{
			_age[slot] += Time.Delta;
			if ( _sampled[slot] )
			{
				continue;
			}

			_sampled[slot] = true;
			var ship = _slots[slot];
			if ( ship.IsValid() )
			{
				ship.Sample( MathF.Max( _age[slot], 0.001f ), sea, new Span<float>( _column, slot * 2 * Stations, 2 * Stations ) );
			}

			_age[slot] = 0f;
		}

		for ( var slot = due; slot < MaxShips; slot++ )
		{
			_age[slot] += Time.Delta;
		}

		if ( _accumulator < step )
		{
			return;
		}

		_accumulator -= step;
		_head = (_head + 1) % HistoryColumns;
		_historyTexture.Update<float>( _column, _head, 0, 1, MaxShips * 2 * Stations );
		Array.Clear( _column );
		Array.Clear( _sampled );
	}

	protected override void OnPreRender()
	{
		if ( _poseTexture is null || !_water.IsValid() )
		{
			return;
		}

		// Poses after every ship has floated this frame, so the contact line sits exactly on the hull.
		var count = 0;
		Array.Clear( _pose );
		var sea = HullFoam.SeaNow.From( _water, _conditions );
		for ( var slot = 0; slot < MaxShips; slot++ )
		{
			var ship = _slots[slot];
			if ( ship.IsValid() && ship.WritePose( sea, new Span<float>( _pose, slot * PoseTexels * 4, PoseTexels * 4 ) ) )
			{
				count = slot + 1;
			}
		}

		_poseTexture.Update<float>( _pose, 0, 0, PoseTexels, MaxShips );
		if ( _shapeDirty )
		{
			_shapeTexture.Update<float>( _shape, 0, 0, ProfileColumns, MaxShips );
			_shapeDirty = false;
		}

		// Scene attributes, not the material: the shader reads these through Attribute(), which materials don't feed.
		var attributes = Scene.RenderAttributes;
		attributes.Set( "OceanHullPose", _poseTexture );
		attributes.Set( "OceanHullShape", _shapeTexture );
		attributes.Set( "OceanHullHistory", _historyTexture );
		attributes.Set( "OceanHullLevels", new Vector4( Levels[0], Levels[1], Levels[2], Levels[3] ) );
		attributes.Set( "OceanHullCount", count );
		attributes.Set( "OceanHullClock", new Vector4( _head, _rate, HistoryColumns, Stations ) );
		attributes.Set( "OceanHullTime", (float)(Time.NowDouble % 3600.0) );
	}
}
