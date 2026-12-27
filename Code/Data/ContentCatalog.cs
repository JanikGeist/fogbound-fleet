using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Rules;

namespace Schiffe.Data;

/// <summary>A (map, rule set) pair the menu may offer.</summary>
public readonly record struct PlayablePair( MapResource Map, RuleSetResource Rules );

/// <summary>
/// Lists the shipped content (rule sets, maps, ship classes) through the engine's <see cref="ResourceLibrary"/> and the
/// pairs that are playable (GDD §4.4). The setup menu reads from here, so new assets show up without code changes.
/// </summary>
public static class ContentCatalog
{
	/// <summary>All rule sets, ordered by <see cref="RuleSetPresets.MenuOrder"/> first, then by id.</summary>
	public static IReadOnlyList<RuleSetResource> RuleSets()
	{
		// Ship classes first: a rule set's fleet references them and resolves lazily until they are loaded.
		ShipClasses();
		return Ordered( LoadAll<RuleSetResource>( "rules" ), r => r.Id, RuleSetPresets.MenuOrder );
	}

	/// <summary>All maps, ordered by <see cref="MapPresets.AllIds"/> first, then by id.</summary>
	public static IReadOnlyList<MapResource> Maps()
		=> Ordered( LoadAll<MapResource>( "smap" ), m => m.Id, MapPresets.AllIds );

	/// <summary>All ship classes, longest first, then by id.</summary>
	public static IReadOnlyList<ShipClassResource> ShipClasses()
		=> LoadAll<ShipClassResource>( "ship" ).OrderByDescending( s => s.Length ).ThenBy( s => s.Id, System.StringComparer.Ordinal ).ToList();

	/// <summary>The shipped times of day in menu order (<see cref="TimeOrder"/>), then by id.</summary>
	public static IReadOnlyList<TimeOfDayResource> TimesOfDay() => Ordered( LoadAll<TimeOfDayResource>( "tod" ), t => t.Id, TimeOrder );

	/// <summary>The shipped weather presets in menu order (<see cref="WeatherOrder"/>), then by id.</summary>
	public static IReadOnlyList<WeatherResource> Weathers() => Ordered( LoadAll<WeatherResource>( "weather" ), w => w.Id, WeatherOrder );

	/// <summary>Menu order of the time-of-day presets (GDD §5.1).</summary>
	public static readonly string[] TimeOrder = { "dawn", "midday", "golden_hour" };

	/// <summary>Menu order of the weather presets (GDD §5.1, the scale Clear to Storm).</summary>
	public static readonly string[] WeatherOrder = { "clear", "overcast", "rain", "storm" };

	/// <summary>Finds a time of day by id, or null.</summary>
	public static TimeOfDayResource FindTimeOfDay( string id ) => TimesOfDay().FirstOrDefault( t => t.Id == id );

	/// <summary>Finds a weather preset by id, or null.</summary>
	public static WeatherResource FindWeather( string id ) => Weathers().FirstOrDefault( w => w.Id == id );

	/// <summary>Finds a rule set by id, or null.</summary>
	public static RuleSetResource FindRuleSet( string id ) => RuleSets().FirstOrDefault( r => r.Id == id );

	/// <summary>Finds a map by id, or null.</summary>
	public static MapResource FindMap( string id ) => Maps().FirstOrDefault( m => m.Id == id );

	/// <summary>True if the map and the rule set can be played together (<see cref="Compatibility"/>, deterministic).</summary>
	public static bool IsPlayable( MapResource map, RuleSetResource rules )
		=> Compatibility.IsPlayable( map.ToCore(), rules.ToCore() );

	/// <summary>Every playable (map, rule set) pair, maps in menu order, rule sets within each map in menu order.</summary>
	public static IReadOnlyList<PlayablePair> PlayablePairs()
	{
		var rules = RuleSets();
		var pairs = new List<PlayablePair>();
		foreach ( var map in Maps() )
		{
			var shape = map.ToCore();
			foreach ( var r in rules )
			{
				if ( Compatibility.IsPlayable( shape, r.ToCore() ) )
				{
					pairs.Add( new PlayablePair( map, r ) );
				}
			}
		}

		return pairs;
	}

	/// <summary>The rule sets playable on <paramref name="map"/>.</summary>
	public static IReadOnlyList<RuleSetResource> PlayableRuleSets( MapResource map )
	{
		var shape = map.ToCore();
		return RuleSets().Where( r => Compatibility.IsPlayable( shape, r.ToCore() ) ).ToList();
	}

	private static readonly string[] Extensions = { "rules", "smap", "ship", "tod", "weather" };

	// Asset paths per extension, from one scan of the mounted files. A scan walks every mounted file (about 90 ms), so it must not
	// happen per lookup: the menu asks several times per click.
	private static Dictionary<string, List<string>> _paths;

	/// <summary>Forgets which asset files exist, so the next lookup scans for them again (assets added while the editor runs).</summary>
	public static void Rescan() => _paths = null;

	private static List<string> PathsOf( string extension )
	{
		// An extension without files is scanned for again: its content may not have been mounted yet.
		if ( _paths is null || !_paths.TryGetValue( extension, out var paths ) || paths.Count == 0 )
		{
			_paths = ScanPaths();
			paths = _paths[extension];
		}

		return paths;
	}

	private static Dictionary<string, List<string>> ScanPaths()
	{
		var found = Extensions.ToDictionary( e => e, _ => new List<string>() );
		var seen = new HashSet<string>();
		foreach ( var file in FileSystem.Mounted.FindFile( "", "*", true ) )
		{
			var path = file.EndsWith( "_c" ) ? file[..^2] : file;
			var dot = path.LastIndexOf( '.' );
			if ( dot >= 0 && found.TryGetValue( path[(dot + 1)..], out var list ) && seen.Add( path ) )
			{
				list.Add( path );
			}
		}

		return found;
	}

	/// <summary>
	/// Loads every asset of a type from the mounted files with its extension. <c>ResourceLibrary.GetAll</c>
	/// only returns resources that were loaded already (references to unloaded ones are promises), so the catalog finds the files itself. Source files (<c>.rules</c>)
	/// and compiled ones (<c>.rules_c</c>) both count.
	/// </summary>
	private static List<T> LoadAll<T>( string extension ) where T : GameResource
	{
		var result = new List<T>();
		foreach ( var path in PathsOf( extension ) )
		{
			T resource = null;
			try
			{
				resource = ResourceLibrary.Get<T>( path ) ?? GameResource.Load<T>( path );
			}
			catch ( System.Exception e )
			{
				Log.Warning( $"Could not load {path}: {e.Message}" );
			}

			if ( resource is not null )
			{
				result.Add( resource );
			}
		}

		if ( result.Count == 0 )
		{
			// Nothing loadable by path: use whatever the resource library has registered already.
			result.AddRange( ResourceLibrary.GetAll<T>() );
		}

		return result;
	}

	private static List<T> Ordered<T>( IEnumerable<T> items, System.Func<T, string> id, IReadOnlyList<string> order )
	{
		return items
			.OrderBy( i => { var k = order.ToList().IndexOf( id( i ) ); return k < 0 ? int.MaxValue : k; } )
			.ThenBy( i => id( i ), System.StringComparer.Ordinal )
			.ToList();
	}
}

