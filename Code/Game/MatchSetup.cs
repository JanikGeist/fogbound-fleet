#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Ai;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;
using CoreSettings = Schiffe.Core.Match.MatchSettings;

namespace Schiffe.Game;

/// <summary>How much of each shot sequence is shown (GDD §6.2, architecture §5.4).</summary>
public enum CinematicsMode
{
	/// <summary>Every beat at full length.</summary>
	Full = 0,

	/// <summary>Shortened beats.</summary>
	Short = 1,

	/// <summary>No flight or impact beats; markers appear at once.</summary>
	Off = 2,
}

/// <summary>
/// Resolves the rule set and map ids of <see cref="MatchSetup"/> into Core objects: from the <c>.rules</c> / <c>.smap</c>
/// data assets in the game (<c>DataContentSource</c>) or from the Core code presets (<see cref="PresetContentSource"/>, tests and fallback).
/// </summary>
public interface IMatchContentSource
{
	/// <summary>The rule set for an id, or null.</summary>
	RuleSet? FindRuleSet( string id );

	/// <summary>The map for an id, or null.</summary>
	GridShape? FindMap( string id );
}

/// <summary>Content from the Core code presets (<see cref="RuleSetPresets"/>, <see cref="MapPresets"/>).</summary>
public sealed class PresetContentSource : IMatchContentSource
{
	/// <summary>Shared instance (stateless).</summary>
	public static PresetContentSource Instance { get; } = new();

	/// <inheritdoc />
	public RuleSet? FindRuleSet( string id ) => id switch
	{
		"classic" => RuleSetPresets.Classic(),
		"full_fleet" => RuleSetPresets.FullFleet(),
		"salvo" => RuleSetPresets.Salvo(),
		"fleet_orders" => RuleSetPresets.FleetOrders(),
		_ => null,
	};

	/// <inheritdoc />
	public GridShape? FindMap( string id ) => MapPresets.ById( id );
}

/// <summary>
/// The look of a match: time of day and weather (ADR-0009). Each is a preset id, <see cref="MapDefault"/> (the map's own default)
/// or <see cref="Random"/> (drawn from the match seed). They are match settings that Core never reads: conditions change the
/// picture and the sound, not the rules.
/// </summary>
public sealed record MatchConditions
{
	/// <summary>Use the map's default preset.</summary>
	public const string MapDefault = "map";

	/// <summary>Pick a preset from the match seed.</summary>
	public const string Random = "random";

	/// <summary>Time-of-day preset id, <see cref="MapDefault"/> or <see cref="Random"/>.</summary>
	public string TimeOfDayId { get; init; } = MapDefault;

	/// <summary>Weather preset id, <see cref="MapDefault"/> or <see cref="Random"/>.</summary>
	public string WeatherId { get; init; } = MapDefault;

	/// <summary>
	/// Turns the choices into two concrete preset ids. An unknown id counts as the map default, and an unknown map default as
	/// the first preset, so a match always gets a valid look. Deterministic in the seed (online peers resolve the same ids).
	/// </summary>
	public (string TimeOfDay, string Weather) Resolve( string mapTimeOfDay, string mapWeather, IReadOnlyList<string> timesOfDay,
		IReadOnlyList<string> weathers, ulong seed )
	{
		var rng = new DeterministicRng( seed, 0xC04D );
		return (Pick( TimeOfDayId, mapTimeOfDay, timesOfDay, rng ), Pick( WeatherId, mapWeather, weathers, rng ));
	}

	private static string Pick( string wanted, string mapDefault, IReadOnlyList<string> ids, DeterministicRng rng )
	{
		if ( ids.Count == 0 )
		{
			return wanted is MapDefault or Random ? mapDefault : wanted;
		}

		var r = rng.NextInt( ids.Count ); // always drawn, so the weather doesn't depend on the time-of-day choice
		if ( wanted == Random )
		{
			return ids[r];
		}

		if ( wanted != MapDefault && Contains( ids, wanted ) )
		{
			return wanted;
		}

		return Contains( ids, mapDefault ) ? mapDefault : ids[0];
	}

	private static bool Contains( IReadOnlyList<string> ids, string id )
	{
		for ( var i = 0; i < ids.Count; i++ )
		{
			if ( ids[i] == id )
			{
				return true;
			}
		}

		return false;
	}
}

/// <summary>
/// Everything the menu chooses for a match vs AI: rule set, map, AI difficulty, seed, cinematics and conditions. Plain data with
/// ids, so the menu, a saved "rematch" and the smoke tool all build it the same way. <see cref="Resolve"/> turns it
/// into Core objects through an <see cref="IMatchContentSource"/>.
/// </summary>
public sealed record MatchSetup
{
	/// <summary>Rule set id (<c>classic</c>, <c>full_fleet</c>, <c>salvo</c>, <c>fleet_orders</c>).</summary>
	public string RuleSetId { get; init; } = "classic";

	/// <summary>Map id (<c>open_sea</c>, <c>archipelago</c>, <c>atoll</c>).</summary>
	public string MapId { get; init; } = "open_sea";

	/// <summary>Difficulty of the AI opponent.</summary>
	public AiDifficulty Difficulty { get; init; } = AiDifficulty.Normal;

	/// <summary>Match seed: coin toss, AI placement, AI choices and think times derive from it.</summary>
	public ulong Seed { get; init; } = 1;

	/// <summary>Length of the shot sequences.</summary>
	public CinematicsMode Cinematics { get; init; } = CinematicsMode.Full;

	/// <summary>Time of day and weather (presentation only; Core never reads it).</summary>
	public MatchConditions Conditions { get; init; } = new();

	/// <summary>
	/// Test/automation only: seat 0 is played by an AI of this difficulty instead of the local human (smoke match).
	/// </summary>
	public AiDifficulty? AutoPlayHuman { get; init; }

	/// <summary>True for the guided match of <see cref="TutorialGuide"/>: a fixed enemy side, one lesson per turn, no progress. Build it with <see cref="TutorialGuide.Setup"/>.</summary>
	public bool Tutorial { get; init; }

	/// <summary>The ships the player starts placing with, class ids with commas (what they had last time); null for the standard fleet. Only read where ships can be chosen.</summary>
	public string? Ships { get; init; }

	/// <summary>The defaults: Classic, Open Sea, Normal.</summary>
	public static MatchSetup Default { get; } = new();

	/// <summary>
	/// Builds the Core settings. Throws with a readable message for unknown ids. Both sides choose their ships wherever the fleet has a place with a
	/// choice (<see cref="RuleSet.ChooseShips"/>), but not in the tutorial.
	/// </summary>
	public ResolvedMatchSetup Resolve( IMatchContentSource? source = null )
	{
		source ??= PresetContentSource.Instance;
		var rules = source.FindRuleSet( RuleSetId ) ?? throw new ArgumentException( $"unknown rule set '{RuleSetId}'" );
		if ( !Tutorial )
		{
			rules.OfferChoice();
		}

		var map = source.FindMap( MapId ) ?? throw new ArgumentException( $"unknown map '{MapId}'" );
		var core = new CoreSettings( rules, map, Seed, $"{RuleSetId}-{MapId}-{Seed}" );
		return new ResolvedMatchSetup( this, core );
	}
}

/// <summary>
/// The ships the player chose last, for each rule set apart: in Fleet Orders they are a decision, elsewhere only a look, and not every rule set has the
/// same fleet. One text to save: <c>fleet_orders=carrier,frigate;salvo=carrier,cruiser</c>.
/// </summary>
public static class SavedFleets
{
	// Before every rule set had a choice, the text was the fleet of Fleet Orders alone.
	private static string[] Parts( string? saved ) => string.IsNullOrEmpty( saved ) ? Array.Empty<string>() : (saved.Contains( '=' ) ? saved : "fleet_orders=" + saved).Split( ';' );

	/// <summary>The ships saved for a rule set, class ids with commas; empty if there are none. The rules check them (<see cref="RuleSet.FleetOf"/>).</summary>
	public static string For( string? saved, string ruleSet )
	{
		foreach ( var part in Parts( saved ) )
		{
			if ( part.StartsWith( ruleSet + "=", StringComparison.Ordinal ) )
			{
				return part.Substring( ruleSet.Length + 1 );
			}
		}

		return "";
	}

	/// <summary>The text with the ships of one rule set replaced.</summary>
	public static string With( string? saved, string ruleSet, IEnumerable<ShipClassDef> ships )
	{
		var parts = new List<string>();
		foreach ( var part in Parts( saved ) )
		{
			if ( part.Contains( '=' ) && !part.StartsWith( ruleSet + "=", StringComparison.Ordinal ) )
			{
				parts.Add( part );
			}
		}

		var ids = new List<string>();
		foreach ( var ship in ships )
		{
			ids.Add( ship.Id.Value );
		}

		parts.Add( $"{ruleSet}={string.Join( ',', ids )}" );
		return string.Join( ';', parts );
	}
}

/// <summary>Settings with the Core objects built.</summary>
public sealed record ResolvedMatchSetup( MatchSetup Source, CoreSettings Core )
{
	/// <summary>The rules.</summary>
	public RuleSet Rules => Core.Rules;

	/// <summary>The map.</summary>
	public GridShape Grid => Core.Grid;
}

/// <summary>
/// Hand-over from the menu to the battle scene: the menu sets <see cref="Next"/> before loading the scene, the
/// director takes it on start (defaults if nothing was set). Game layer only; Core has no static state. The scene
/// switching (<c>Start</c>, <c>ReturnToMenu</c>) is the engine part in <c>MatchLaunch.Scenes.cs</c>.
/// </summary>
public static partial class MatchLaunch
{
	/// <summary>Settings for the next match, or null for the defaults.</summary>
	public static MatchSetup? Next { get; set; }

	/// <summary>Online: the host's setup for the next online match (the battle scene starts a <c>MatchNet</c> instead of an AI match), or null.</summary>
	public static MatchSetup? NextOnline { get; set; }

	/// <summary>Online, test sessions only: directives that go with <see cref="NextOnline"/>.</summary>
	public static OnlineDirectives? NextDirectives { get; set; }

	/// <summary>Returns the pending settings (or the defaults) and clears them.</summary>
	public static MatchSetup Take()
	{
		var s = Next ?? MatchSetup.Default;
		Next = null;
		return s;
	}
}
