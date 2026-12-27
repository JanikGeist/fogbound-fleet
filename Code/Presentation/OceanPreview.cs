using Schiffe.Core.Grid;
using Schiffe.Data;

namespace Schiffe.Presentation;

/// <summary>
/// The battle's sea in the editor, without starting a match (<c>scenes/ocean_preview.scene</c>): the real ocean, conditions and grid,
/// seen from the player's camera. <see cref="Volume"/> compares the look with and without the wave shading (ADR-0030).
/// Not used by the game.
/// </summary>
public sealed class OceanPreview : Component, Component.ExecuteInEditor
{
	/// <summary>The weather presets.</summary>
	public enum WeatherChoice { Clear, Overcast, Rain, Storm }

	/// <summary>The time-of-day presets.</summary>
	public enum TimeChoice { Dawn, Midday, GoldenHour }

	/// <summary>Wave shading: 1 = the game's look, 0 = the flat look before it.</summary>
	[Property, Range( 0, 1 )] public float Volume { get; set; } = 1f;

	/// <summary>How still the grid lies on the waves (ADR-0034): 0 = it rides them, 1 = it does not move. The game uses <see cref="OceanSurface.GridSteadiness"/>.</summary>
	[Property, Range( 0, 1 )] public float GridSteadiness { get; set; } = OceanSurface.GridSteadiness;

	/// <summary>Weather preset shown.</summary>
	[Property] public WeatherChoice Weather { get; set; } = WeatherChoice.Clear;

	/// <summary>Time of day shown.</summary>
	[Property] public TimeChoice TimeOfDay { get; set; } = TimeChoice.Midday;

	/// <summary>Direction the sea runs in (a match draws it from its seed).</summary>
	[Property, Range( 0, 360 )] public float SeaHeading { get; set; }

	/// <summary>Shows the battlefield grid.</summary>
	[Property] public bool ShowGrid { get; set; } = true;

	/// <summary>Steps through every weather at every time of day; off = the choices above stay.</summary>
	[Property] public bool Cycle { get; set; } = true;

	/// <summary>Seconds each combination shows while <see cref="Cycle"/> is on.</summary>
	[Property, Range( 2, 30 )] public float CycleSeconds { get; set; } = 8f;

	private const int Cells = 10;
	private const float CellSize = 1600f;

	private GameObject _root;
	private GameObject _grid;
	private WaterBody _ocean;
	private ConditionsDirector _conditions;
	private (float, WeatherChoice, TimeChoice, float)? _applied;
	private RealTimeSince _sinceStep;

	protected override void OnEnabled() => Build();

	protected override void OnDisabled()
	{
		_root?.Destroy();
		_root = null;
	}

	protected override void OnUpdate()
	{
		if ( !_root.IsValid() )
		{
			Build();
		}

		_grid.Enabled = ShowGrid;
		if ( !Cycle )
		{
			_sinceStep = 0;
		}
		else if ( _sinceStep >= CycleSeconds )
		{
			_sinceStep = 0;
			Weather = (WeatherChoice)(((int)Weather + 1) % 4);
			if ( Weather == WeatherChoice.Clear )
			{
				TimeOfDay = (TimeChoice)(((int)TimeOfDay + 1) % 3);
			}
		}

		if ( OceanSurface.Uses( _ocean ) )
		{
			_ocean.Material.Set( "OceanGridSteady", GridSteadiness );
		}

		var wanted = (Volume, Weather, TimeOfDay, SeaHeading);
		if ( _applied != wanted )
		{
			Apply();
			_applied = wanted;
		}
	}

	/// <summary>Names the combination on screen (editor viewport only).</summary>
	protected override void DrawGizmos()
	{
		Gizmo.Draw.Color = Color.White;
		var step = ((int)TimeOfDay * 4) + (int)Weather + 1;
		Gizmo.Draw.ScreenText( $"{Weather}, {TimeOfDay}  ({step}/12)  Volume {Volume:0.##}{(Cycle ? "" : "  paused")}", new Vector2( 24, 24 ), "Poppins", 24, TextFlag.LeftTop );
	}

	private void Build()
	{
		_root?.Destroy();
		_applied = null;
		_root = new GameObject( true, "Preview (generated)" ) { Parent = GameObject, Flags = GameObjectFlags.NotSaved };

		var sea = new GameObject( false, "Ocean" ) { Parent = _root, Flags = GameObjectFlags.NotSaved };
		_ocean = sea.AddComponent<WaterBody>(); // configured as BattlefieldView.Build does
		_ocean.Ocean = true;
		_ocean.Depth = 4000;
		_ocean.Waves = true;
		_ocean.Effects = false;
		_ocean.Reflections = WaterBody.ReflectionType.ScreenSpace;
		_ocean.ReflectionEnvironment = WaterBody.EnvironmentMode.Sky;
		if ( OceanSurface.Create() is { } material )
		{
			_ocean.Material = material;
		}

		sea.Enabled = true;
		_conditions = _root.AddComponent<ConditionsDirector>();

		_grid = new GameObject( true, "Grid" ) { Parent = _root, Flags = GameObjectFlags.NotSaved };
		var frame = _grid.AddComponent<ZoneFrame>();
		frame.Columns = frame.Rows = Cells;
		frame.CellSize = CellSize;
		_grid.AddComponent<GridOverlay>().Rebuild( new GridShape( Cells, Cells ), null );
	}

	private void Apply()
	{
		var weather = ContentCatalog.FindWeather( Weather.ToString().ToLowerInvariant() );
		var time = ContentCatalog.FindTimeOfDay( TimeOfDay == TimeChoice.GoldenHour ? "golden_hour" : TimeOfDay.ToString().ToLowerInvariant() );
		if ( weather is null || time is null )
		{
			Log.Warning( $"Ocean preview: preset '{Weather}' or '{TimeOfDay}' not found" );
			return;
		}

		// The floats and effects of a match running in another tab read these statics: leave them as they were.
		var (cross, a, b, wind, height) = (OceanWaves.CrossAmount, OceanWaves.CrossAngleA, OceanWaves.CrossAngleB, OceanWaves.WindAngle, OceanWaves.HeightScale);
		var (gloom, mist) = (Vfx.Gloom, Vfx.Mist);
		_conditions.SeaHeading = SeaHeading;
		_conditions.Set( time, weather, true );
		OceanSurface.ApplyVolume( _ocean, _conditions.SeaConditions, Volume );
		(OceanWaves.CrossAmount, OceanWaves.CrossAngleA, OceanWaves.CrossAngleB, OceanWaves.WindAngle, OceanWaves.HeightScale) = (cross, a, b, wind, height);
		(Vfx.Gloom, Vfx.Mist) = (gloom, mist);
	}
}
