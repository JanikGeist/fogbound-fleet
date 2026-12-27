#nullable enable

using System;
using System.Text;
using System.Text.Json.Nodes;
using Schiffe.Core.Ai;
using Schiffe.Core.Flags;
using Schiffe.Core.Progress;

namespace Schiffe.Game;

/// <summary>
/// A player as the other side sees them: Steam display name, the paint of each ship class (<see cref="Camouflages"/>) and what the player
/// wears besides: ids of the title and the victory effect (<see cref="Rewards"/>, empty for none) and the flag (<see cref="FlagDesign"/>
/// as text, empty from an older build). All of it is cosmetic.
/// </summary>
public sealed record PlayerInfo( string Name, string Paint = "", string Title = "", string Effect = "", string Flag = "" )
{
	/// <summary>Longest name we show.</summary>
	public const int MaxNameLength = 32;

	/// <summary>Placeholder before the real name is known.</summary>
	public static PlayerInfo Unknown { get; } = new( "?" );

	/// <summary>Name trimmed and cut to <see cref="MaxNameLength"/>; blank becomes <c>?</c>. Everything worn is reduced to known values.</summary>
	public PlayerInfo Sanitized()
	{
		var name = (Name ?? string.Empty).Trim();
		if ( name.Length > MaxNameLength )
		{
			name = name.Substring( 0, MaxNameLength );
		}

		return new PlayerInfo( name.Length == 0 ? "?" : name, Camouflages.Sanitize( Paint ), Rewards.Sanitize( Title, RewardKind.Title ),
			Rewards.Sanitize( Effect, RewardKind.Effect ), FlagDesign.TryParse( Flag, out var flag ) ? flag.Encode() : "" );
	}

	/// <summary>JSON for the wire.</summary>
	public JsonObject ToJson() => new() { ["name"] = Name, ["paint"] = Paint, ["title"] = Title, ["effect"] = Effect, ["flag"] = Flag };

	/// <summary>Reads a player from JSON; null if it isn't one.</summary>
	public static PlayerInfo? FromJson( JsonNode? node )
	{
		if ( node is not JsonObject o || o["name"] is not JsonValue n || !n.TryGetValue<string>( out var name ) )
		{
			return null;
		}

		// Whatever an older build doesn't send stays empty: plain steel, no title, the default flag.
		string Text( string key ) => o[key] is JsonValue v && v.TryGetValue<string>( out var t ) ? t : "";
		return new PlayerInfo( name, Text( "paint" ), Text( "title" ), Text( "effect" ), Text( "flag" ) ).Sanitized();
	}
}

/// <summary>
/// Test-only instructions the host can put into the setup so a scripted network test can drive both machines
/// (<c>tools/net-test.sh</c>). Honoured only when the game runs with the debug switch on (see <c>OnlineDebug</c>); the guest of a
/// normal match ignores them.
/// </summary>
public sealed record OnlineDirectives
{
	/// <summary>The AI difficulty that plays a seat for its human (placement and every shot), or null for a normal match.</summary>
	public AiDifficulty? AutoPlay { get; init; }

	/// <summary>The seat (0 host, 1 guest) that lies once about a hit, or -1 for nobody.</summary>
	public int LiarSeat { get; init; } = -1;

	/// <summary>Scene time scale of an automated match (accelerates the shot sequences and the AI's think time), 1 = normal.</summary>
	public float TimeScale { get; init; } = 1f;

	/// <summary>True if no directive is set.</summary>
	public bool IsEmpty => AutoPlay is null && LiarSeat < 0 && TimeScale == 1f;
}

/// <summary>
/// The host's match setup as plain data for the guest: ids resolved by both sides from their identical content, the
/// conditions, the cosmetic seed and the host's player. The rules the match is played by travel inside the protocol's
/// own <c>MatchConfigMessage</c>; this is what the game layer needs to build the scene and the HUD.
/// </summary>
public sealed record OnlineSetup( string MatchId, MatchSetup Match, PlayerInfo Host, OnlineDirectives Directives, int Round = 0 )
{
	/// <summary>Encodes the setup as UTF-8 JSON.</summary>
	public byte[] Encode()
	{
		var root = new JsonObject
		{
			["matchId"] = MatchId,
			["round"] = Round,
			["rules"] = Match.RuleSetId,
			["map"] = Match.MapId,
			["tod"] = Match.Conditions.TimeOfDayId,
			["weather"] = Match.Conditions.WeatherId,
			["seed"] = Match.Seed.ToString(),
			["host"] = Host.ToJson(),
		};
		if ( Directives.AutoPlay is { } auto )
		{
			root["autoplay"] = auto.ToString();
		}

		if ( Directives.LiarSeat >= 0 )
		{
			root["liar"] = Directives.LiarSeat;
		}

		if ( Directives.TimeScale != 1f )
		{
			root["timescale"] = Directives.TimeScale;
		}

		return Encoding.UTF8.GetBytes( root.ToJsonString() );
	}

	/// <summary>Decodes a setup; false for anything malformed. Never throws.</summary>
	public static bool TryDecode( ReadOnlySpan<byte> data, out OnlineSetup setup )
	{
		setup = null!;
		try
		{
			if ( data.Length > 4096 || JsonNode.Parse( Encoding.UTF8.GetString( data ) ) is not JsonObject o )
			{
				return false;
			}

			var matchId = (string?)o["matchId"];
			var rules = (string?)o["rules"];
			var map = (string?)o["map"];
			var host = PlayerInfo.FromJson( o["host"] );
			if ( string.IsNullOrEmpty( matchId ) || string.IsNullOrEmpty( rules ) || string.IsNullOrEmpty( map ) || host is null
				|| !ulong.TryParse( (string?)o["seed"], out var seed ) || matchId.Length > 64 )
			{
				return false;
			}

			AiDifficulty? auto = null;
			if ( o["autoplay"] is JsonValue a && a.TryGetValue<string>( out var autoName ) )
			{
				if ( !Enum.TryParse<AiDifficulty>( autoName, out var parsed ) )
				{
					return false;
				}

				auto = parsed;
			}

			var liar = o["liar"] is JsonValue l && l.TryGetValue<int>( out var seat ) && seat is 0 or 1 ? seat : -1;
			var scale = o["timescale"] is JsonValue ts && ts.TryGetValue<double>( out var tv ) ? (float)Math.Clamp( tv, 0.1, 50 ) : 1f;
			var match = new MatchSetup
			{
				RuleSetId = rules,
				MapId = map,
				Seed = seed,
				Conditions = new MatchConditions
				{
					TimeOfDayId = (string?)o["tod"] ?? MatchConditions.MapDefault,
					WeatherId = (string?)o["weather"] ?? MatchConditions.MapDefault,
				},
			};
			var round = o["round"] is JsonValue r && r.TryGetValue<int>( out var rv ) ? rv : 0;
			setup = new OnlineSetup( matchId, match, host, new OnlineDirectives { AutoPlay = auto, LiarSeat = liar, TimeScale = scale }, round );
			return true;
		}
		catch ( Exception e ) when ( e is FormatException or InvalidOperationException or System.Text.Json.JsonException or ArgumentException )
		{
			return false;
		}
	}
}
