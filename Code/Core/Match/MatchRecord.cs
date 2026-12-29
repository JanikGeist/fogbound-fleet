#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Match;

/// <summary>
/// A match as data: settings (seed, id, rules, map), the accepted command log and the outcome. Enough to replay it
/// with <see cref="MatchReplayer"/>. JSON is hand-written on <see cref="JsonNode"/> (no reflection).
/// </summary>
public sealed record MatchRecord( MatchSettings Settings, IReadOnlyList<MatchCommand> Commands, int? Winner, FinishReason? Reason )
{
	/// <summary>Version of the JSON layout.</summary>
	public const int FormatVersion = 1;

	/// <summary>Serializes to compact JSON.</summary>
	public string ToJson()
	{
		var cmds = new JsonArray();
		foreach ( var c in Commands )
		{
			cmds.Add( WriteCommand( c ) );
		}

		var root = new JsonObject
		{
			["format"] = FormatVersion,
			["matchId"] = Settings.MatchId,
			["seed"] = Settings.Seed.ToString(),
			["rules"] = WriteRules( Settings.Rules ),
			["map"] = WriteMap( Settings.Grid ),
			["commands"] = cmds,
		};
		if ( Winner is { } w && Reason is { } r )
		{
			root["winner"] = w;
			root["reason"] = r.ToString();
		}

		return root.ToJsonString();
	}

	/// <summary>Parses JSON written by <see cref="ToJson"/>. Throws <see cref="FormatException"/> on bad input.</summary>
	public static MatchRecord FromJson( string json )
	{
		try
		{
			var root = JsonNode.Parse( json )!.AsObject();
			if ( (int)root["format"]! != FormatVersion )
			{
				throw new FormatException( "unsupported match record format" );
			}

			var settings = new MatchSettings(
				ReadRules( root["rules"]!.AsObject() ),
				ReadMap( root["map"]!.AsObject() ),
				ulong.Parse( (string)root["seed"]! ),
				(string)root["matchId"]! );
			var cmds = new List<MatchCommand>();
			foreach ( var n in root["commands"]!.AsArray() )
			{
				cmds.Add( ReadCommand( n!.AsObject() ) );
			}

			int? winner = null;
			FinishReason? reason = null;
			if ( root["winner"] is { } wn )
			{
				winner = (int)wn;
				reason = ParseEnum<FinishReason>( (string)root["reason"]! );
			}

			return new MatchRecord( settings, cmds, winner, reason );
		}
		catch ( FormatException )
		{
			throw;
		}
		catch ( Exception e )
		{
			throw new FormatException( "invalid match record: " + e.Message, e );
		}
	}

	private static JsonObject WriteRules( RuleSet r )
	{
		var fleet = new JsonArray();
		foreach ( var e in r.Fleet )
		{
			fleet.Add( new JsonObject { ["id"] = e.Class.Id.Value, ["length"] = e.Class.Length, ["count"] = e.Count } );
		}

		var o = new JsonObject
		{
			["id"] = r.Id,
			["fleet"] = fleet,
			["adjacency"] = r.Adjacency.ToString(),
			["shotPolicy"] = r.ShotPolicy.Kind.ToString(),
			["shotCount"] = r.ShotPolicy.Count,
			["extraShotOnHit"] = r.ExtraShotOnHit,
			["revealOnSunk"] = r.RevealOnSunk.ToString(),
		};
		if ( r.FleetOrders )
		{
			o["fleetOrders"] = true; // optional, so records from before the mode still read
		}

		if ( r.Emplacements )
		{
			o["emplacements"] = true; // optional like fleetOrders
		}

		if ( r.ChooseShips )
		{
			o["chooseShips"] = true; // optional like fleetOrders
		}

		if ( r.TurnTimerSeconds is { } t )
		{
			o["turnTimer"] = t;
		}

		if ( r.PlacementTimerSeconds is { } p )
		{
			o["placementTimer"] = p;
		}

		return o;
	}

	private static RuleSet ReadRules( JsonObject o )
	{
		var rules = new RuleSet
		{
			Id = (string)o["id"]!,
			Adjacency = ParseEnum<AdjacencyRule>( (string)o["adjacency"]! ),
			ShotPolicy = new ShotPolicy( ParseEnum<ShotPolicyKind>( (string)o["shotPolicy"]! ), (int)o["shotCount"]! ),
			ExtraShotOnHit = (bool)o["extraShotOnHit"]!,
			RevealOnSunk = ParseEnum<RevealOnSunk>( (string)o["revealOnSunk"]! ),
			FleetOrders = o["fleetOrders"] is { } f && (bool)f,
			Emplacements = o["emplacements"] is { } e2 && (bool)e2,
			ChooseShips = o["chooseShips"] is { } cs && (bool)cs,
			TurnTimerSeconds = o["turnTimer"] is { } t ? (int)t : null,
			PlacementTimerSeconds = o["placementTimer"] is { } p ? (int)p : null,
		};
		foreach ( var n in o["fleet"]!.AsArray() )
		{
			var e = n!.AsObject();
			rules.Fleet.Add( new FleetEntry( new ShipClassDef( (string)e["id"]!, (int)e["length"]! ), (int)e["count"]! ) );
		}

		return rules;
	}

	private static JsonObject WriteMap( GridShape g )
	{
		var land = new JsonArray();
		foreach ( var c in g.LandCells )
		{
			land.Add( WriteCoord( c ) );
		}

		return new JsonObject { ["width"] = g.Width, ["height"] = g.Height, ["land"] = land };
	}

	private static GridShape ReadMap( JsonObject o )
	{
		var land = new List<Coord>();
		foreach ( var n in o["land"]!.AsArray() )
		{
			land.Add( ReadCoord( n! ) );
		}

		return new GridShape( (int)o["width"]!, (int)o["height"]!, land );
	}

	private static JsonArray WriteCoord( Coord c ) => new( c.X, c.Y );

	private static Coord ReadCoord( JsonNode n )
	{
		var a = n.AsArray();
		return new Coord( (int)a[0]!, (int)a[1]! );
	}

	private static JsonArray WriteCoords( Coord[] cells )
	{
		var a = new JsonArray();
		foreach ( var c in cells )
		{
			a.Add( WriteCoord( c ) );
		}

		return a;
	}

	private static Coord[] ReadCoords( JsonNode node )
	{
		var list = new List<Coord>();
		foreach ( var n in node.AsArray() )
		{
			list.Add( ReadCoord( n! ) );
		}

		return list.ToArray();
	}

	private static JsonObject WriteCommand( MatchCommand command )
	{
		switch ( command )
		{
			case StartCommand:
				return new JsonObject { ["t"] = "start" };
			case CommitFleetCommand c:
				return new JsonObject { ["t"] = "commit", ["seat"] = c.Seat, ["ships"] = c.ShipCount };
			case SetStartingSeatCommand c:
				return new JsonObject { ["t"] = "first", ["seat"] = c.Seat };
			case FireCommand c:
				return new JsonObject { ["t"] = "fire", ["seat"] = c.Seat, ["targets"] = WriteCoords( c.Targets ) };
			case GiveOrderCommand c:
				var order = new JsonObject
				{
					["t"] = "order",
					["seat"] = c.Seat,
					["kind"] = c.Order.Kind.ToString(),
					["aim"] = WriteCoord( c.Order.Aim ),
					["rotation"] = c.Order.Rotation,
					["targets"] = WriteCoords( c.Order.Targets ),
					["strength"] = c.Strength,
				};
				if ( c.Quarter is { } quarter )
				{
					order["quarter"] = quarter;
				}

				if ( c.Jammer is { } jammer )
				{
					order["jammer"] = WriteCoord( jammer );
				}

				return order;
			case ResolveScanCommand c:
				var scan = new JsonObject { ["t"] = "scan", ["seat"] = c.Seat, ["count"] = c.Count };
				if ( c.Sites is { Length: > 0 } sites )
				{
					scan["sites"] = WriteCoords( sites );
				}

				return scan;
			case ResolveSonarCommand c:
				var distances = new JsonArray();
				foreach ( var d in c.Distances )
				{
					distances.Add( d );
				}

				return new JsonObject { ["t"] = "sonar", ["seat"] = c.Seat, ["distances"] = distances };
			case DefendCommand c:
				var acting = new JsonArray();
				foreach ( var a in c.Acting )
				{
					acting.Add( new JsonObject { ["kind"] = a.Kind.ToString(), ["cell"] = WriteCoord( a.Cell ) } );
				}

				return new JsonObject { ["t"] = "defend", ["seat"] = c.Seat, ["acting"] = acting };
			case GiveAwayCommand c:
				return new JsonObject { ["t"] = "area", ["seat"] = c.Seat, ["area"] = c.Area };
			case ResolveCommand c:
				var o = new JsonObject { ["t"] = "resolve", ["seat"] = c.Seat, ["target"] = WriteCoord( c.Target ), ["outcome"] = c.Result.Outcome.ToString() };
				if ( c.Result.SunkClass is { } id )
				{
					o["class"] = id.Value;
				}

				if ( c.Result.SunkPlacement is { } p )
				{
					o["placement"] = new JsonObject
					{
						["origin"] = WriteCoord( p.Origin ),
						["orientation"] = p.Orientation.ToString(),
						["length"] = p.Length,
					};
				}

				if ( c.Result.Emplacement is { } e )
				{
					o["emplacement"] = e.ToString();
				}

				if ( c.ShipsAfloat is { } n )
				{
					o["afloat"] = n;
				}

				return o;
			case ForfeitCommand c:
				return new JsonObject { ["t"] = "forfeit", ["seat"] = c.Seat };
			case TimeOutCommand c:
				return new JsonObject { ["t"] = "timeout", ["seat"] = c.Seat };
			case AdminCommand c:
				var tool = new JsonObject { ["t"] = "admin", ["seat"] = c.Seat, ["action"] = c.Action.ToString(), ["afloat"] = c.ShipsAfloat };
				if ( c.Cells is { } touched )
				{
					tool["cells"] = WriteCoords( touched );
				}

				if ( c.Ship is { } moved )
				{
					tool["ship"] = moved.Value;
				}

				if ( c.Result is { } r )
				{
					tool["result"] = WriteCommand( new ResolveCommand( c.Seat, c.Cells![0], r ) );
				}

				return tool;
			default:
				throw new ArgumentException( "unknown command", nameof( command ) );
		}
	}

	private static MatchCommand ReadCommand( JsonObject o )
	{
		var type = (string)o["t"]!;
		switch ( type )
		{
			case "start":
				return new StartCommand();
			case "commit":
				return new CommitFleetCommand( (int)o["seat"]!, (int)o["ships"]! );
			case "first":
				return new SetStartingSeatCommand( (int)o["seat"]! );
			case "fire":
				return new FireCommand( (int)o["seat"]!, ReadCoords( o["targets"]! ) );
			case "order":
				var order = new FleetOrder( ParseEnum<OrderKind>( (string)o["kind"]! ), ReadCoord( o["aim"]! ), (int)o["rotation"]!, ReadCoords( o["targets"]! ) );
				return new GiveOrderCommand( (int)o["seat"]!, order, (int)o["strength"]!, o["quarter"] is { } q ? (int)q : null, o["jammer"] is { } jn ? ReadCoord( jn ) : null );
			case "scan":
				return new ResolveScanCommand( (int)o["seat"]!, (int)o["count"]!, o["sites"] is { } sn ? ReadCoords( sn ) : null );
			case "sonar":
				var distances = new List<int>();
				foreach ( var n in o["distances"]!.AsArray() )
				{
					distances.Add( (int)n! );
				}

				return new ResolveSonarCommand( (int)o["seat"]!, distances.ToArray() );
			case "defend":
				var acting = new List<Emplacement>();
				foreach ( var n in o["acting"]!.AsArray() )
				{
					var a = n!.AsObject();
					acting.Add( new Emplacement( ParseEnum<EmplacementKind>( (string)a["kind"]! ), ReadCoord( a["cell"]! ) ) );
				}

				return new DefendCommand( (int)o["seat"]!, acting.ToArray() );
			case "area":
				return new GiveAwayCommand( (int)o["seat"]!, (int)o["area"]! );
			case "resolve":
				var outcome = ParseEnum<ShotOutcome>( (string)o["outcome"]! );
				ShipClassId? cls = o["class"] is { } cn ? new ShipClassId( (string)cn! ) : null;
				ShipPlacement? placement = null;
				if ( o["placement"] is { } pn && cls is { } pc )
				{
					var po = pn.AsObject();
					placement = new ShipPlacement( pc, ReadCoord( po["origin"]! ), ParseEnum<Orientation>( (string)po["orientation"]! ), (int)po["length"]! );
				}

				return new ResolveCommand( (int)o["seat"]!, ReadCoord( o["target"]! ), new ShotResult( outcome, cls, placement, o["emplacement"] is { } em ? ParseEnum<EmplacementKind>( (string)em! ) : null ), o["afloat"] is { } an ? (int)an : null );
			case "forfeit":
				return new ForfeitCommand( (int)o["seat"]! );
			case "timeout":
				return new TimeOutCommand( (int)o["seat"]! );
			case "admin":
				return new AdminCommand( (int)o["seat"]!, ParseEnum<AdminAction>( (string)o["action"]! ), o["cells"] is { } touched ? ReadCoords( touched ) : null,
					o["result"] is { } rn ? ((ResolveCommand)ReadCommand( rn.AsObject() )).Result : null, (int)o["afloat"]!, o["ship"] is { } mn ? new ShipClassId( (string)mn! ) : null );
			default:
				throw new FormatException( $"unknown command type '{type}'" );
		}
	}

	private static T ParseEnum<T>( string s ) where T : struct, Enum
	{
		if ( !Enum.TryParse<T>( s, out var v ) )
		{
			throw new FormatException( $"unknown {typeof( T ).Name} '{s}'" );
		}

		return v;
	}
}

/// <summary>Result of a replay.</summary>
/// <param name="Match">The match in the state the replay reached (also after a failure).</param>
/// <param name="FailedIndex">Index of the first rejected command, or -1.</param>
/// <param name="Rejection">Why it was rejected.</param>
/// <param name="OutcomeMatches">True when winner and reason equal the recorded ones.</param>
public sealed record ReplayResult( Match Match, int FailedIndex, RejectReason? Rejection, bool OutcomeMatches )
{
	/// <summary>True when every command was accepted and the outcome matches.</summary>
	public bool Success => FailedIndex < 0 && OutcomeMatches;
}

/// <summary>Replays a <see cref="MatchRecord"/> into a fresh <see cref="Match"/>.</summary>
public static class MatchReplayer
{
	/// <summary>Executes all recorded commands; stops at the first rejection.</summary>
	public static ReplayResult Replay( MatchRecord record )
	{
		var match = new Match( record.Settings );
		for ( var i = 0; i < record.Commands.Count; i++ )
		{
			var r = match.Execute( record.Commands[i] );
			if ( !r.IsAccepted )
			{
				return new ReplayResult( match, i, r.Reason, false );
			}
		}

		var finished = match.Phase == MatchPhase.Finished;
		var same = finished
			? record.Winner == match.Winner && record.Reason == match.Reason
			: record.Winner is null && record.Reason is null;
		return new ReplayResult( match, -1, null, same );
	}
}
