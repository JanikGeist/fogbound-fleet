#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Schiffe.Core.Flags;
using Schiffe.Core.Online;
using Schiffe.Core.Progress;

namespace Schiffe.Game;

/// <summary>A row of the lobby's match setup.</summary>
public enum LobbyRow
{
	/// <summary>Rule set.</summary>
	Rules,

	/// <summary>Map.</summary>
	Map,

	/// <summary>Time of day.</summary>
	Time,

	/// <summary>Weather.</summary>
	Weather,
}

/// <summary>
/// The room two players wait in before and after a match, engine-free (<c>LobbySync</c> carries its messages): the setup the host is
/// choosing, who is there, the guest's Ready and the countdown.
/// <para>
/// Each side repeatedly sends its <b>whole</b> state (<see cref="Encode"/>), so a lost message, a late join or a scene change needs no
/// special case. The host owns the setup, its revision and the countdown. The guest owns its Ready, which names the revision it was
/// given for: a Ready that crosses a change on the wire counts for nothing (ADR-0046).
/// </para>
/// </summary>
public sealed class LobbyRoom
{
	/// <summary>Seconds between Start and the match.</summary>
	public const double CountdownSeconds = 3;

	private const int MaxStateLength = 2048;

	private readonly IClock _clock;
	private readonly List<LobbyRow> _changed = new();
	private MatchSetup? _seen; // guest: the setup the player last agreed to or first saw
	private int _readyRevision; // the revision the guest is ready for, 0 = not ready (both sides)
	private int _sent;
	private int _received = -1;
	private double? _startsAt;

	private LobbyRoom( bool isHost, IClock clock )
	{
		IsHost = isHost;
		_clock = clock;
	}

	/// <summary>The room of the player who opened the lobby.</summary>
	public static LobbyRoom ForHost( MatchSetup setup, bool friendsOnly, IClock clock ) => new( true, clock ) { Setup = setup, Revision = 1, FriendsOnly = friendsOnly };

	/// <summary>The room of a player who joined; <see cref="Setup"/> is null until the host's first state arrives.</summary>
	public static LobbyRoom ForGuest( IClock clock ) => new( false, clock ) { PeerPresent = true };

	/// <summary>True for the player who opened the lobby.</summary>
	public bool IsHost { get; }

	/// <summary>What the host has chosen, or null on a guest that hasn't heard from the host yet.</summary>
	public MatchSetup? Setup { get; private set; }

	/// <summary>Counts the host's changes of the setup (and the matches started).</summary>
	public int Revision { get; private set; }

	/// <summary>Only the host's Steam friends can join.</summary>
	public bool FriendsOnly { get; private set; }

	/// <summary>The other seat is taken.</summary>
	public bool PeerPresent { get; private set; }

	/// <summary>The other player looks at the lobby (false: still at the results of the last match, or loading).</summary>
	public bool PeerInLobby { get; private set; }

	/// <summary>Host: the guest was heard and is not in the lobby, so it runs the battle scene (a guest that is still joining was not heard yet).</summary>
	public bool PeerInBattle => PeerPresent && _received >= 0 && !PeerInLobby;

	/// <summary>This player looks at the lobby. Set by the game layer.</summary>
	public bool InLobby { get; set; } = true;

	/// <summary>Id of this player's title, or empty. Set by the game layer.</summary>
	public string Title { get; set; } = "";

	/// <summary>This player's flag. Set by the game layer.</summary>
	public FlagDesign Flag { get; set; } = FlagDesign.Default;

	/// <summary>Id of the other player's title, or empty.</summary>
	public string PeerTitle { get; private set; } = "";

	/// <summary>The other player's flag, or null until they were heard. An older build sends none: that is the default flag, as in a match.</summary>
	public FlagDesign? PeerFlag { get; private set; }

	/// <summary>Guest: the host's match is being set up or played.</summary>
	public bool HostInMatch { get; private set; }

	/// <summary>Host: a match is being set up or played. Set by the game layer.</summary>
	public bool InMatch { get; set; }

	/// <summary>Test sessions only: asks the guest to press its buttons itself (followed only by a developer's instance).</summary>
	public bool AutoGuest { get; set; }

	/// <summary>The guest agrees to the setup as it is now.</summary>
	public bool GuestReady => PeerPresent && _readyRevision != 0 && _readyRevision == Revision;

	/// <summary>Host: a change took the guest's Ready away, and it hasn't come back since.</summary>
	public bool ReadyWithdrawn { get; private set; }

	/// <summary>Host: a guest was here and left the seat.</summary>
	public bool GuestLeft { get; private set; }

	/// <summary>Whether the local player won the last match against this opponent, or null if there was none.</summary>
	public bool? WonLast { get; private set; }

	/// <summary>Guest: the rows the host changed since the player last agreed.</summary>
	public IReadOnlyList<LobbyRow> Changed => _changed;

	/// <summary>Seconds until the match starts, or null while no countdown runs.</summary>
	public double? SecondsLeft => _startsAt is { } at ? Math.Max( 0, at - _clock.Seconds ) : null;

	/// <summary>Host: Start would work now.</summary>
	public bool CanStart => IsHost && GuestReady && PeerInLobby && InLobby && _startsAt is null;

	/// <summary>Host: changes the setup. Takes the guest's Ready back. Refused while the countdown runs.</summary>
	public bool ChangeSetup( MatchSetup setup )
	{
		if ( !IsHost || _startsAt is not null )
		{
			return false;
		}

		if ( setup == Setup )
		{
			return true;
		}

		ReadyWithdrawn |= GuestReady;
		Setup = setup;
		Revision++;
		return true;
	}

	/// <summary>Host: a guest took the seat or left it. A new guest starts from nothing.</summary>
	public void SetGuest( bool present )
	{
		if ( !IsHost )
		{
			return;
		}

		GuestLeft = PeerPresent && !present;
		PeerPresent = present;
		PeerInLobby = false;
		PeerTitle = "";
		PeerFlag = null;
		ReadyWithdrawn = false;
		WonLast = null;
		_readyRevision = 0;
		_received = -1;
		_startsAt = null;
	}

	/// <summary>Host: starts the countdown.</summary>
	public bool TryStart()
	{
		if ( !CanStart )
		{
			return false;
		}

		_startsAt = _clock.Seconds + CountdownSeconds;
		return true;
	}

	/// <summary>Host: stops the countdown.</summary>
	public void CancelStart()
	{
		if ( IsHost )
		{
			_startsAt = null;
		}
	}

	/// <summary>Host, every frame: true once, when the countdown is over and the match has to start.</summary>
	public bool Tick()
	{
		if ( !IsHost || _startsAt is not { } at )
		{
			return false;
		}

		if ( !GuestReady )
		{
			_startsAt = null; // the guest took its Ready back
			return false;
		}

		if ( _clock.Seconds < at )
		{
			return false;
		}

		_startsAt = null;
		InMatch = true;
		Revision++; // the next match needs a new Ready
		return true;
	}

	/// <summary>Guest: agrees to the setup on screen, or takes that back.</summary>
	public bool SetReady( bool ready )
	{
		if ( IsHost || Setup is null || (ready && HostInMatch) )
		{
			return false; // while a match starts a Ready would count for the next one already
		}

		_readyRevision = ready ? Revision : 0;
		_seen = Setup;
		_changed.Clear();
		return true;
	}

	/// <summary>A match of this room is over.</summary>
	public void MatchEnded( bool won )
	{
		InMatch = false;
		if ( PeerPresent )
		{
			WonLast = won;
		}
	}

	/// <summary>This side's whole state for the other one.</summary>
	public string Encode()
	{
		var o = new JsonObject { ["n"] = ++_sent, ["here"] = InLobby, ["title"] = Title, ["flag"] = Flag.Encode() };
		if ( !IsHost )
		{
			o["ready"] = _readyRevision;
			return o.ToJsonString();
		}

		var setup = Setup!;
		o["rev"] = Revision;
		o["rules"] = setup.RuleSetId;
		o["map"] = setup.MapId;
		o["tod"] = setup.Conditions.TimeOfDayId;
		o["weather"] = setup.Conditions.WeatherId;
		o["friends"] = FriendsOnly;
		o["match"] = InMatch;
		o["auto"] = AutoGuest;
		if ( SecondsLeft is { } left )
		{
			o["start"] = left;
		}

		return o.ToJsonString();
	}

	/// <summary>Takes the other side's state. False (and no change) for anything malformed or older than what is known. Never throws.</summary>
	public bool Receive( string state )
	{
		if ( string.IsNullOrEmpty( state ) || state.Length > MaxStateLength )
		{
			return false;
		}

		try
		{
			if ( JsonNode.Parse( state ) is not JsonObject o || (int?)o["n"] is not { } n || n <= _received )
			{
				return false;
			}

			var here = (bool?)o["here"] ?? false;
			if ( !(IsHost ? ReceiveGuest( o, n, here ) : ReceiveHost( o, n, here )) )
			{
				return false;
			}

			// Cosmetic, so whatever is missing or wrong never costs the rest of the message.
			string Text( string key ) => o[key] is JsonValue v && v.TryGetValue<string>( out var t ) ? t : "";
			PeerTitle = Rewards.Sanitize( Text( "title" ), RewardKind.Title );
			FlagDesign.TryParse( Text( "flag" ), out var flag );
			PeerFlag = flag;
			return true;
		}
		catch ( Exception e ) when ( e is FormatException or InvalidOperationException or System.Text.Json.JsonException or ArgumentException )
		{
			return false;
		}
	}

	private bool ReceiveGuest( JsonObject o, int n, bool here )
	{
		var ready = (int?)o["ready"] ?? 0;
		if ( !PeerPresent )
		{
			return false;
		}

		_received = n;
		PeerInLobby = here;
		_readyRevision = ready;
		ReadyWithdrawn &= !GuestReady;
		return true;
	}

	private bool ReceiveHost( JsonObject o, int n, bool here )
	{
		if ( (int?)o["rev"] is not { } revision || (string?)o["rules"] is not { Length: > 0 } rules || (string?)o["map"] is not { Length: > 0 } map )
		{
			return false;
		}

		var setup = new MatchSetup
		{
			RuleSetId = rules,
			MapId = map,
			Conditions = new MatchConditions
			{
				TimeOfDayId = (string?)o["tod"] ?? MatchConditions.MapDefault,
				WeatherId = (string?)o["weather"] ?? MatchConditions.MapDefault,
			},
		};
		var friends = (bool?)o["friends"] ?? false;
		var match = (bool?)o["match"] ?? false;
		var auto = (bool?)o["auto"] ?? false;
		var start = (double?)o["start"];

		_received = n;
		PeerInLobby = here;
		HostInMatch = match;
		AutoGuest = auto;
		FriendsOnly = friends;
		Revision = revision;
		Setup = setup;
		_startsAt = start is { } left ? _clock.Seconds + Math.Clamp( left, 0, CountdownSeconds ) : null;

		_seen ??= setup;
		_changed.Clear();
		if ( !GuestReady )
		{
			_readyRevision = 0;
			AddChanged( LobbyRow.Rules, _seen.RuleSetId != setup.RuleSetId );
			AddChanged( LobbyRow.Map, _seen.MapId != setup.MapId );
			AddChanged( LobbyRow.Time, _seen.Conditions.TimeOfDayId != setup.Conditions.TimeOfDayId );
			AddChanged( LobbyRow.Weather, _seen.Conditions.WeatherId != setup.Conditions.WeatherId );
		}

		return true;
	}

	private void AddChanged( LobbyRow row, bool changed )
	{
		if ( changed )
		{
			_changed.Add( row );
		}
	}
}
