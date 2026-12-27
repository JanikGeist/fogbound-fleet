#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Schiffe.Core.Progress;

/// <summary>
/// Reads and writes <see cref="ProgressState"/> as versioned JSON through <see cref="JsonNode"/> (no reflection). Reading never
/// throws: corrupt JSON or a root that is not an object gives an empty state, each field is read on its own so a wrong-typed
/// value keeps its default, and non-string list entries are skipped. Unknown fields are dropped on the next save. A file from a
/// newer build is read best-effort. Storage (the file) belongs to the Game layer.
/// </summary>
public static class ProgressSerializer
{
	/// <summary>Key holding the layout version.</summary>
	public const string VersionKey = "progressVersion";

	/// <summary>Writes the state as indented JSON. Sets are written sorted, so the output is stable.</summary>
	public static string Serialize( ProgressState state )
	{
		ArgumentNullException.ThrowIfNull( state );
		var maps = new JsonArray();
		foreach ( var m in state.WonMaps )
		{
			maps.Add( m );
		}

		var rules = new JsonArray();
		foreach ( var r in state.WonRules )
		{
			rules.Add( r );
		}

		var wins = new JsonObject();
		foreach ( var (mode, count) in state.Wins )
		{
			wins[mode] = JsonValue.Create( count );
		}

		var achievements = new JsonArray();
		foreach ( var a in state.UnlockedAchievements )
		{
			achievements.Add( a );
		}

		var hints = new JsonArray();
		foreach ( var h in state.SeenHints )
		{
			hints.Add( h );
		}

		var counts = new JsonArray();
		foreach ( var c in state.DailyCounts )
		{
			counts.Add( JsonValue.Create( c ) );
		}

		var replaced = new JsonArray();
		for ( var slot = 0; slot < state.DailyReplaced.Length; slot++ )
		{
			if ( state.DailyReplaced[slot] )
			{
				replaced.Add( JsonValue.Create( slot ) );
			}
		}

		var o = new JsonObject
		{
			[VersionKey] = ProgressState.CurrentProgressVersion,
			["totalShipsSunk"] = JsonValue.Create( state.TotalShipsSunk ),
			["matchesPlayed"] = JsonValue.Create( state.MatchesPlayed ),
			["wonMaps"] = maps,
			["wonRules"] = rules,
			["wins"] = wins,
			["achievements"] = achievements,
			["seenHints"] = hints,
			["dailyKey"] = state.DailyKey,
			["dailyCounts"] = counts,
			["dailyReplaced"] = replaced,
		};
		return o.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
	}

	/// <summary>Reads a state from JSON. Never throws; falls back field by field to an empty state.</summary>
	public static ProgressState Deserialize( string? json )
	{
		var state = new ProgressState();
		if ( string.IsNullOrWhiteSpace( json ) )
		{
			return state;
		}

		JsonObject root;
		try
		{
			if ( JsonNode.Parse( json ) is not JsonObject o )
			{
				return state;
			}

			root = o;
		}
		catch ( JsonException )
		{
			return state;
		}

		if ( root["totalShipsSunk"] is JsonValue sunk && sunk.TryGetValue( out long total ) )
		{
			state.TotalShipsSunk = total;
		}

		if ( root["matchesPlayed"] is JsonValue played && played.TryGetValue( out long matches ) ) // added without a version bump
		{
			state.MatchesPlayed = matches;
		}

		ReadStrings( root, "wonMaps", state.WonMaps );
		ReadStrings( root, "wonRules", state.WonRules ); // this and wins were added without a version bump, like seenHints
		if ( root["wins"] is JsonObject wins )
		{
			foreach ( var (mode, value) in wins )
			{
				if ( value is JsonValue v && v.TryGetValue( out long count ) && count > 0 )
				{
					state.Wins[mode] = count;
				}
			}
		}

		ReadStrings( root, "achievements", state.UnlockedAchievements );
		ReadStrings( root, "seenHints", state.SeenHints ); // added without a version bump: older files simply have none
		if ( root["dailyKey"] is JsonValue key && key.TryGetValue( out string? daily ) && root["dailyCounts"] is JsonArray counts )
		{
			state.DailyKey = daily ?? "";
			for ( var i = 0; i < Math.Min( counts.Count, state.DailyCounts.Length ); i++ )
			{
				state.DailyCounts[i] = counts[i] is JsonValue c && c.TryGetValue( out int n ) ? Math.Max( 0, n ) : 0;
			}

			foreach ( var entry in root["dailyReplaced"] as JsonArray ?? new JsonArray() ) // added without a version bump
			{
				if ( entry is JsonValue r && r.TryGetValue( out int slot ) && slot >= 0 && slot < state.DailyReplaced.Length )
				{
					state.DailyReplaced[slot] = true;
				}
			}
		}

		return state;
	}

	private static void ReadStrings( JsonObject root, string key, ISet<string> into )
	{
		if ( root[key] is not JsonArray array )
		{
			return;
		}

		foreach ( var entry in array )
		{
			if ( entry is JsonValue v && v.TryGetValue( out string? s ) && !string.IsNullOrWhiteSpace( s ) )
			{
				into.Add( s );
			}
		}
	}
}
