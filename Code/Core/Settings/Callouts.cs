#nullable enable

using Schiffe.Core.Orders;

namespace Schiffe.Core.Settings;

/// <summary>What a radio callout reports (audio direction §3.4).</summary>
public enum CalloutKind
{
	/// <summary>The turn is back with the player.</summary>
	YourTurn = 0,

	/// <summary>An enemy shell is on its way.</summary>
	Incoming = 1,

	/// <summary>The shell fell in the water.</summary>
	Miss = 2,

	/// <summary>The shell hit a ship.</summary>
	Hit = 3,

	/// <summary>The enemy gave a fleet order.</summary>
	EnemyOrder = 4,

	/// <summary>A ship went down.</summary>
	Sunk = 5,

	/// <summary>A whole fleet is gone: the enemy's (own report) or the player's.</summary>
	FleetLost = 6,

	/// <summary>Online: the time to shoot is nearly over. Ranks above everything, because the player can still do something about it.</summary>
	TimeRunningOut = 7,
}

/// <summary>Text, recording and rank of the radio callouts. Engine-free so the rules are unit tested.</summary>
public static class Callouts
{
	/// <summary>
	/// The localization token of a callout. <paramref name="own"/>: a report of the player's own fire, else of the enemy's.
	/// <paramref name="order"/>: the enemy's order, for <see cref="CalloutKind.EnemyOrder"/>.
	/// </summary>
	public static string Token( CalloutKind kind, bool own, OrderKind order = default ) => "audio.callout." + kind switch
	{
		CalloutKind.YourTurn => "your_turn",
		CalloutKind.Incoming => "incoming",
		CalloutKind.Miss => own ? "miss" : "enemy_miss",
		CalloutKind.Hit => own ? "hit" : "enemy_hit",
		CalloutKind.EnemyOrder => OrderLine( order ),
		CalloutKind.Sunk => own ? "sunk" : "enemy_sunk",
		CalloutKind.TimeRunningOut => "time_running_out",
		_ => own ? "victory" : "defeat",
	};

	/// <summary>
	/// The sound event with the recorded line in <paramref name="language"/>. <paramref name="shipClass"/> is the class that went down, null
	/// if it isn't known.
	/// </summary>
	public static string Sound( CalloutKind kind, bool own, string? shipClass, string language, OrderKind order = default )
	{
		var side = own ? "own" : "enemy";
		var line = kind switch
		{
			CalloutKind.YourTurn => "your_turn",
			CalloutKind.Incoming => "incoming",
			CalloutKind.Miss => $"{side}_miss",
			CalloutKind.Hit => $"{side}_hit",
			CalloutKind.EnemyOrder => OrderLine( order ),
			CalloutKind.Sunk => $"{side}_sunk_{shipClass ?? "ship"}",
			CalloutKind.TimeRunningOut => "time_running_out",
			_ => own ? "victory" : "defeat",
		};
		return $"sounds/voice/{language}/{line}.sound";
	}

	private static string OrderLine( OrderKind order ) => $"enemy_{order.ToString().ToLowerInvariant()}";

	/// <summary>
	/// Whether a new line is said while <paramref name="speaking"/> is still being spoken (null: silence). Only more important news cuts a line
	/// off; the rest is dropped, so the shells of one order don't talk over each other.
	/// </summary>
	public static bool Speaks( CalloutKind next, CalloutKind? speaking ) => speaking is not { } now || next > now;
}

/// <summary>Decides when the player is reminded that the time to shoot runs out: once per turn timer.</summary>
public sealed class ShotTimeWarning
{
	/// <summary>Seconds left when the reminder comes; the timer on screen turns to its warning colour at the same moment.</summary>
	public const double Seconds = 10;

	private bool _said;

	/// <summary>
	/// Every frame: true once, when the reminder is due. <paramref name="secondsLeft"/> is the turn timer, null while it doesn't run;
	/// <paramref name="canShoot"/>: it is the player's turn and a shot is awaited.
	/// </summary>
	public bool Update( double? secondsLeft, bool canShoot )
	{
		if ( secondsLeft is not { } left )
		{
			return false; // answers are on their way: the same turn may go on
		}

		if ( left > Seconds || !canShoot )
		{
			_said = false;
			return false;
		}

		var due = !_said;
		_said = true;
		return due;
	}
}

/// <summary>
/// Thins out the routine lines: "incoming" and the misses come with nearly every shot. Each has a cooldown of its own, and two routine lines
/// never come within <see cref="Gap"/> seconds, so a shot gets one of them at most. Everything else is always due.
/// </summary>
public sealed class CalloutPacing
{
	/// <summary>Seconds of quiet between any two routine lines: longer than a shot from muzzle to splash.</summary>
	public const float Gap = 6f;

	private readonly System.Collections.Generic.Dictionary<(CalloutKind Kind, bool Own), float> _readyAt = new();
	private float _quietUntil = float.MinValue;

	/// <summary>Seconds before the same line is said again; 0 for news, which is always said.</summary>
	public static float Cooldown( CalloutKind kind, bool own ) => kind switch
	{
		CalloutKind.Incoming => 40f,
		CalloutKind.Miss => own ? 25f : 32f,
		_ => 0f,
	};

	/// <summary>Whether the line may be said at <paramref name="now"/> (seconds); if so, its cooldown starts.</summary>
	public bool Due( CalloutKind kind, bool own, float now )
	{
		var cooldown = Cooldown( kind, own );
		if ( cooldown <= 0f )
		{
			return true;
		}

		if ( now < _quietUntil || (_readyAt.TryGetValue( (kind, own), out var ready ) && now < ready) )
		{
			return false;
		}

		_readyAt[(kind, own)] = now + cooldown;
		_quietUntil = now + Gap;
		return true;
	}
}
