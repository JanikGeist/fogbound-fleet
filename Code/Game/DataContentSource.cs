using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Data;

namespace Schiffe.Game;

/// <summary>
/// Rule sets and maps from the data assets (<c>.rules</c>, <c>.smap</c>, <c>.ship</c> in <c>Assets/data</c>) through the
/// <see cref="ContentCatalog"/>. The game's default source: new assets are playable without code changes. If an id is not in
/// the catalog (assets not loaded), it falls back to the Core preset of that id and logs a warning, so a match still starts.
/// </summary>
public sealed class DataContentSource : IMatchContentSource
{
	/// <summary>Shared instance (stateless).</summary>
	public static DataContentSource Instance { get; } = new();

	/// <inheritdoc />
	public RuleSet FindRuleSet( string id )
	{
		var found = ContentCatalog.FindRuleSet( id )?.ToCore();
		if ( found is null )
		{
			Log.Warning( $"Rule set '{id}' not found in the data assets, using the Core preset" );
		}

		return found ?? PresetContentSource.Instance.FindRuleSet( id );
	}

	/// <inheritdoc />
	public GridShape FindMap( string id )
	{
		var found = ContentCatalog.FindMap( id )?.ToCore();
		if ( found is null )
		{
			Log.Warning( $"Map '{id}' not found in the data assets, using the Core preset" );
		}

		return found ?? PresetContentSource.Instance.FindMap( id );
	}
}
