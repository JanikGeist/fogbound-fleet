#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Progress;

/// <summary>A correction of one stat, sent once by the player's own game.</summary>
/// <param name="Id">Unique among the changes of a player; the stat <see cref="AccountChanges.SentPrefix"/> + id marks it as sent.</param>
/// <param name="Key">Name of the stat (<see cref="AccountChanges.IsStat"/>).</param>
/// <param name="Amount">What is added; can be negative.</param>
public sealed record StatChange( string Id, string Key, long Amount );

/// <summary>
/// What the author has changed about a player (ADR-0058): anchors, shop items, achievements and stats. It is laid over what the backend knows
/// (<see cref="ApplyTo"/>), so taking it back undoes it. Stats are the exception, because the leaderboards read them from the backend: the player's game
/// sends those once (<see cref="Unsent"/>).
/// </summary>
public sealed record AccountChanges
{
	/// <summary>Prefix of the stats that mark a <see cref="StatChange"/> as sent.</summary>
	public const string SentPrefix = "corrected.";

	/// <summary>The most anchors that can be given or taken.</summary>
	public const int MaxAnchors = 1_000_000;

	private const long MaxAmount = 1_000_000_000;
	private const int MaxStats = 200;

	/// <summary>No changes.</summary>
	public static AccountChanges None { get; } = new();

	/// <summary>Anchors on top of the earned ones; negative takes some away.</summary>
	public int Anchors { get; init; }

	/// <summary>Ids of the shop items the player owns without paying.</summary>
	public IReadOnlyList<string> Given { get; init; } = Array.Empty<string>();

	/// <summary>Ids of the shop items the player can neither own nor buy. What was paid for them counts as anchors again.</summary>
	public IReadOnlyList<string> Withheld { get; init; } = Array.Empty<string>();

	/// <summary>Ids of the achievements unlocked for the player.</summary>
	public IReadOnlyList<string> Achievements { get; init; } = Array.Empty<string>();

	/// <summary>Stat corrections, oldest first.</summary>
	public IReadOnlyList<StatChange> Stats { get; init; } = Array.Empty<StatChange>();

	/// <summary>The metrics that can be corrected: those that are added up. Best values stand on their own and can't be taken back.</summary>
	public static IReadOnlyList<string> Metrics { get; } = new[]
	{
		StatKeys.GamesPlayed, StatKeys.GamesWon, StatKeys.ShotsFired, StatKeys.Hits, StatKeys.ShipsSunk, StatKeys.ShotsToWinSum, StatKeys.ShotsToWinCount,
	};

	private static readonly HashSet<string> _statKeys = Enum.GetValues<MatchMode>().SelectMany( mode => Metrics.SelectMany( m => KeysOf( mode, null, m )
		.Concat( RuleSetPresets.AllIds.SelectMany( id => KeysOf( mode, id, m ) ) ) ) ).ToHashSet();

	/// <summary>True for a stat that can be corrected. Purchases and daily challenges can't: they decide the balance.</summary>
	public static bool IsStat( string? key ) => key is not null && _statKeys.Contains( key );

	/// <summary>The stats a correction touches: the mode's own one, and the one of the rule set if there is one (every match counts in both).</summary>
	public static IReadOnlyList<string> KeysOf( MatchMode mode, string? rulesId, string metric ) => rulesId is null
		? new[] { StatKeys.Key( mode, metric ) }
		: new[] { StatKeys.Key( mode, metric ), StatKeys.RulesKey( mode, rulesId, metric ) };

	/// <summary>These changes with <paramref name="anchors"/> more.</summary>
	public AccountChanges AddAnchors( int anchors ) => this with { Anchors = Math.Clamp( Anchors + anchors, -MaxAnchors, MaxAnchors ) };

	/// <summary>These changes with an item given. An extra colour brings its scheme along.</summary>
	public AccountChanges Give( ShopItem item )
	{
		ArgumentNullException.ThrowIfNull( item );
		var ids = item.Parent is { } parent ? new[] { parent, item.Id } : new[] { item.Id };
		return this with { Given = Given.Union( ids ).ToArray(), Withheld = Withheld.Except( ids ).ToArray() };
	}

	/// <summary>These changes with an item withheld.</summary>
	public AccountChanges Withhold( ShopItem item )
	{
		ArgumentNullException.ThrowIfNull( item );
		return this with { Given = Given.Where( i => i != item.Id ).ToArray(), Withheld = Withheld.Append( item.Id ).Distinct().ToArray() };
	}

	/// <summary>These changes without anything about an item.</summary>
	public AccountChanges Leave( ShopItem item )
	{
		ArgumentNullException.ThrowIfNull( item );
		return this with { Given = Given.Where( i => i != item.Id ).ToArray(), Withheld = Withheld.Where( i => i != item.Id ).ToArray() };
	}

	/// <summary>These changes with an achievement unlocked, or no longer.</summary>
	public AccountChanges Unlock( string achievement, bool unlock ) => this with
	{
		Achievements = unlock ? Achievements.Append( achievement ).Distinct().ToArray() : Achievements.Where( a => a != achievement ).ToArray(),
	};

	/// <summary>
	/// These changes with a stat corrected. <paramref name="stamp"/> has to be new for this player, such as the time in milliseconds. Unchanged for a stat
	/// that can't be corrected.
	/// </summary>
	public AccountChanges Correct( MatchMode mode, string? rulesId, string metric, long amount, long stamp )
	{
		var keys = KeysOf( mode, rulesId, metric );
		return amount == 0 || !keys.All( IsStat ) ? this : this with
		{
			Stats = Stats.Concat( keys.Select( ( k, i ) => new StatChange( $"{stamp}_{i}", k, Math.Clamp( amount, -MaxAmount, MaxAmount ) ) ) ).TakeLast( MaxStats ).ToArray(),
		};
	}

	/// <summary>What the player has with these changes, from what the backend knows.</summary>
	public ServiceRecord ApplyTo( ServiceRecord record )
	{
		ArgumentNullException.ThrowIfNull( record );
		return record.WithGrants( Anchors, Given, Withheld, Achievements );
	}

	/// <summary>The stat corrections the backend has not got yet.</summary>
	public IReadOnlyList<StatChange> Unsent( ServiceRecord backend )
	{
		ArgumentNullException.ThrowIfNull( backend );
		return Stats.Where( s => backend.Sum( SentPrefix + s.Id ) < 1 ).ToArray();
	}

	/// <summary>Writes the changes as JSON.</summary>
	public string Serialize()
	{
		static JsonArray List( IEnumerable<string> ids )
		{
			var list = new JsonArray();
			foreach ( var id in ids )
			{
				list.Add( id );
			}

			return list;
		}

		var stats = new JsonArray();
		foreach ( var s in Stats )
		{
			stats.Add( new JsonObject { ["id"] = s.Id, ["key"] = s.Key, ["amount"] = JsonValue.Create( s.Amount ) } );
		}

		return new JsonObject
		{
			["anchors"] = JsonValue.Create( Anchors ),
			["given"] = List( Given ),
			["withheld"] = List( Withheld ),
			["achievements"] = List( Achievements ),
			["stats"] = stats,
		}.ToJsonString();
	}

	/// <summary>Reads changes. Leaves out what this build doesn't know. Null if the text is not a JSON object.</summary>
	public static AccountChanges? Deserialize( string? json )
	{
		JsonObject? o;
		try
		{
			o = JsonNode.Parse( json ?? "" ) as JsonObject;
		}
		catch ( JsonException )
		{
			return null;
		}

		if ( o is null )
		{
			return null;
		}

		string[] Ids( string key, Func<string, bool> known ) => o[key] is JsonArray list ? list.Select( Text ).Where( id => id is not null && known( id ) ).Select( id => id! ).Distinct().ToArray() : Array.Empty<string>();
		var withheld = Ids( "withheld", id => ShopCatalogue.Find( id ) is not null );
		var stats = new List<StatChange>();
		foreach ( var s in (o["stats"] as JsonArray ?? new JsonArray()).OfType<JsonObject>() )
		{
			if ( Text( s["id"] ) is { Length: > 0 and <= 40 } id && Text( s["key"] ) is { } key && IsStat( key ) && Number( s["amount"] ) is { } amount and not 0 && stats.All( x => x.Id != id ) )
			{
				stats.Add( new StatChange( id, key, Math.Clamp( amount, -MaxAmount, MaxAmount ) ) );
			}
		}

		return new AccountChanges
		{
			Anchors = (int)Math.Clamp( Number( o["anchors"] ) ?? 0, -MaxAnchors, MaxAnchors ),
			Withheld = withheld,
			Given = Ids( "given", id => ShopCatalogue.Find( id ) is not null && !withheld.Contains( id ) ),
			Achievements = Ids( "achievements", id => Progress.Achievements.All.Any( a => a.Id == id ) ),
			Stats = stats.TakeLast( MaxStats ).ToArray(),
		};
	}

	private static string? Text( JsonNode? node ) => node is JsonValue v && v.TryGetValue<string>( out var text ) ? text : null;

	private static long? Number( JsonNode? node ) => node is JsonValue v && v.TryGetValue<long>( out var number ) ? number : null;
}
