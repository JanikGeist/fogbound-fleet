using System.Threading.Tasks;
using Schiffe.Core.Grid;
using Schiffe.Data;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>
/// The play setup's live preview in the menu scene: the chosen map's islands (<see cref="IslandField"/>, one zone at the world origin)
/// on the menu ocean, under the chosen time of day and weather (<see cref="ConditionsDirector"/>, <see cref="TimeOfDayGrade"/>,
/// <see cref="WeatherFx"/>), all the battle's own presentation. <see cref="MenuBackdrop"/> frames it while <see cref="Showing"/>.
/// The islands are computed on a worker thread and kept once built, so opening the setup and changing the map never hold up a frame.
/// A <i>Random</i> choice cycles through the presets so the preview doesn't pretend to know the draw.
/// </summary>
public sealed class SetupPreview : Component
{
	/// <summary>Cell edge in world units (the battle's, ADR-0005).</summary>
	[Property] public float CellSize { get; set; } = 1600f;

	/// <summary>Seconds each preset shows while a condition is <i>Random</i>.</summary>
	[Property, Range( 2, 30, false )] public float RandomCycleSeconds { get; set; } = 6f;

	/// <summary>Seconds a change of conditions takes to blend in the preview.</summary>
	[Property, Range( 0, 10, false )] public float BlendSeconds { get; set; } = 1.5f;

	/// <summary>True while the setup screen shows the preview (camera framing the map; its islands appear once computed).</summary>
	public bool Showing { get; private set; }

	/// <summary>The map sits in the middle of the screen, above the setup strip (the online lobby), instead of right of the setup card.</summary>
	public bool Centred { get; set; }

	/// <summary>Centre of the previewed zone (world).</summary>
	public Vector3 Centre { get; private set; }

	/// <summary>Edge of the previewed zone in world units.</summary>
	public float Span { get; private set; } = 16000f;

	/// <summary>Map on show, or null.</summary>
	public string BuiltMapId { get; private set; }

	/// <summary>Islands of the previewed map, or null while they are being computed.</summary>
	public IslandField Islands { get; private set; }

	/// <summary>The conditions director of the menu scene.</summary>
	public ConditionsDirector Conditions { get; private set; }

	private readonly Dictionary<string, PreviewMap> _maps = new(); // every map shown so far; only the one on show is enabled
	private MatchConditions _choice = new();
	private string _mapId = MatchSetup.Default.MapId;
	private ulong _seed = 1;
	private float _cycle;

	protected override void OnStart()
	{
		EnsureConditions();
		GraphicsApplier.Apply( Scene, SettingsStore.Current.GraphicsQuality );
		Apply(); // the main menu shows the default map's look until the setup changes it
	}

	protected override void OnUpdate()
	{
		if ( !Showing || (_choice.TimeOfDayId != MatchConditions.Random && _choice.WeatherId != MatchConditions.Random) )
		{
			_cycle = 0f;
			return;
		}

		_cycle += Time.Delta;
		if ( _cycle >= RandomCycleSeconds )
		{
			_cycle = 0f;
			_seed++;
			Apply();
		}
	}

	/// <summary>Shows <paramref name="mapId"/> under the given conditions (preset ids, "map" or "random"); cheap when nothing changed.</summary>
	public void Show( string mapId, string timeOfDayId, string weatherId )
	{
		var choice = new MatchConditions { TimeOfDayId = timeOfDayId ?? MatchConditions.MapDefault, WeatherId = weatherId ?? MatchConditions.MapDefault };
		var changed = !Showing || mapId != _mapId || choice != _choice;
		Showing = true;
		_mapId = mapId;
		_choice = choice;
		if ( BuiltMapId != mapId )
		{
			ShowMap( mapId );
		}

		if ( changed )
		{
			Apply();
		}
	}

	/// <summary>
	/// Hides the islands, hands the camera back to the drift and blends back to the default look: the drift camera sits just above
	/// the water, where a storm's swell would swallow it.
	/// </summary>
	public void Hide()
	{
		Showing = false;
		ShowMap( null );
		_mapId = MatchSetup.Default.MapId;
		_choice = new MatchConditions();
		Apply();
	}

	private void EnsureConditions()
	{
		if ( Conditions.IsValid() )
		{
			return;
		}

		Conditions = Components.GetOrCreate<ConditionsDirector>();
		Conditions.BlendSeconds = BlendSeconds;
		Components.GetOrCreate<TimeOfDayGrade>();
		Components.GetOrCreate<WeatherFx>();
	}

	private void Apply()
	{
		EnsureConditions();
		Conditions.Apply( new MatchSetup { MapId = _mapId, Conditions = _choice, Seed = _seed }, instant: false );
	}

	/// <summary>A map's zone in the preview, with its islands once they are computed.</summary>
	private sealed class PreviewMap
	{
		public GameObject Root { get; init; }
		public float Span { get; init; }
		public IslandField Islands { get; set; }
	}

	/// <summary>Puts a map on show in place of the last one (null: none), building it the first time.</summary>
	private void ShowMap( string mapId )
	{
		if ( BuiltMapId is not null && _maps.TryGetValue( BuiltMapId, out var last ) && last.Root.IsValid() )
		{
			last.Root.Enabled = false;
		}

		BuiltMapId = mapId;
		Islands = null;
		if ( mapId is null )
		{
			return;
		}

		if ( !_maps.TryGetValue( mapId, out var map ) || !map.Root.IsValid() )
		{
			var grid = DataContentSource.Instance.FindMap( mapId );
			if ( grid is null )
			{
				return;
			}

			_maps[mapId] = map = Build( mapId, grid );
		}

		map.Root.Enabled = true;
		Centre = map.Root.WorldPosition;
		Span = map.Span;
		Islands = map.Islands;
	}

	private PreviewMap Build( string mapId, GridShape grid )
	{
		var root = new GameObject( true, $"Setup Preview {mapId} (runtime)" ) { Parent = GameObject };
		root.WorldPosition = Vector3.Zero;

		var zoneObject = new GameObject( true, "Zone" ) { Parent = root };
		zoneObject.WorldPosition = Vector3.Zero;
		var zone = zoneObject.AddComponent<ZoneFrame>();
		zone.Columns = grid.Width;
		zone.Rows = grid.Height;
		zone.CellSize = CellSize;

		var map = new PreviewMap { Root = root, Span = Math.Max( grid.Width, grid.Height ) * CellSize };
		_ = BuildIslands( mapId, map, zone, grid );
		return map;
	}

	private async Task BuildIslands( string mapId, PreviewMap map, ZoneFrame zone, GridShape grid )
	{
		var asset = ContentCatalog.FindMap( mapId );
		try
		{
			map.Islands = await IslandField.BuildAsync( map.Root, zone, grid, asset?.IslandStyle ?? default, asset?.Landmark ?? default );
		}
		catch ( Exception e )
		{
			Log.Warning( $"Preview islands of '{mapId}' failed: {e.Message}" );
		}

		if ( this.IsValid() && BuiltMapId == mapId )
		{
			Islands = map.Islands;
		}
	}
}
