#nullable enable

using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Rules;

namespace Schiffe.Game;

/// <summary>One playable rule set × map combination the play setup offers, with the localization tokens of both names.</summary>
public sealed record SetupChoice( string RuleId, string RuleToken, string MapId, string MapToken );

/// <summary>
/// The combinations of the play setup. The menu builds them from the data assets; this is the engine-free fallback
/// built from the Core presets, used (with a warning) when the catalog is empty.
/// </summary>
public static class SetupChoices
{
	/// <summary>
	/// What the setup starts with, against the AI and online: Fleet Orders on Archipelago, where every feature is in play. Without that
	/// pair the first one, or null if there is none. Time of day and weather are the map's own.
	/// </summary>
	public static SetupChoice? Preselected( IReadOnlyList<SetupChoice> choices )
		=> choices.FirstOrDefault( c => c.RuleId == "fleet_orders" && c.MapId == "archipelago" ) ?? choices.FirstOrDefault();

	/// <summary>Every playable preset combination, maps in menu order and rule sets within each map in menu order.</summary>
	public static IReadOnlyList<SetupChoice> FromPresets()
	{
		var list = new List<SetupChoice>();
		foreach ( var mapId in MapPresets.AllIds )
		{
			var map = MapPresets.ById( mapId );
			foreach ( var ruleId in RuleSetPresets.MenuOrder )
			{
				var rules = PresetContentSource.Instance.FindRuleSet( ruleId );
				if ( map is not null && rules is not null && Compatibility.IsPlayable( map, rules ) )
				{
					list.Add( new SetupChoice( ruleId, $"rules.{ruleId}.name", mapId, $"map.{mapId}.name" ) );
				}
			}
		}

		return list;
	}
}
