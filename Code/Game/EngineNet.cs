using System.Security.Cryptography;
using Schiffe.Core.Fairness;
using Schiffe.Core.Online;

namespace Schiffe.Game;

/// <summary>The session clock: monotonic real time in seconds (the protocol's timers are real time, not scaled game time).</summary>
public sealed class EngineClock : IClock
{
	/// <summary>Shared instance.</summary>
	public static EngineClock Instance { get; } = new();

	/// <inheritdoc />
	public double Seconds => RealTime.NowDouble;
}

/// <summary>
/// Unpredictable bytes for salts, nonces and ids (the fairness of the match depends on them). The sandbox bans
/// <c>RandomNumberGenerator</c>, so the bytes are SHA-256 of fresh random GUIDs (version-4 GUIDs come from the operating system's
/// secure random source: 122 random bits each) and a counter, two GUIDs per 32 bytes.
/// </summary>
public sealed class EngineRandomBytes : IRandomBytes
{
	private ulong _counter;

	/// <inheritdoc />
	public void Fill( System.Span<byte> buffer )
	{
		var input = new byte[40];
		var offset = 0;
		while ( offset < buffer.Length )
		{
			System.Guid.NewGuid().TryWriteBytes( input.AsSpan( 0, 16 ) );
			System.Guid.NewGuid().TryWriteBytes( input.AsSpan( 16, 16 ) );
			System.BitConverter.TryWriteBytes( input.AsSpan( 32, 8 ), ++_counter );
			var hash = SHA256.HashData( input );
			var n = System.Math.Min( hash.Length, buffer.Length - offset );
			hash.AsSpan( 0, n ).CopyTo( buffer.Slice( offset, n ) );
			offset += n;
		}
	}
}

/// <summary>
/// Switches for scripted network tests (<c>tools/net-test.sh</c>). They only matter in the host's own session: the host puts them
/// into the match setup, and a guest honours them only if the game session has cheats on (the editor's test lobby does, a normal
/// lobby never).
/// </summary>
public static class OnlineDebug
{
	/// <summary>Host: let an AI of this difficulty (Easy, Normal, Hard) play both sides of the online match. Empty = off.</summary>
	[ConVar( "schiffe_net_autoplay" )] public static string AutoPlay { get; set; } = "";

	/// <summary>Host: the seat that lies once about a hit (<c>host</c> or <c>guest</c>), to test the cheat detection. Empty = nobody.</summary>
	[ConVar( "schiffe_debug_lie_once" )] public static string LieOnce { get; set; } = "";

	/// <summary>Host: time scale for both sides of an automated match.</summary>
	[ConVar( "schiffe_net_timescale" )] public static float TimeScale { get; set; } = 1f;

	/// <summary>
	/// True if this machine is a developer's test setup: the editor, or an instance the editor spawned with
	/// <c>network_spawn_instance</c> (it plays under a local test account, not a real Steam one). It is a property of this machine, never
	/// of what a remote host says, so a normal lobby can't switch it on.
	/// </summary>
	public static bool Allowed => Application.IsEditor || (Connection.Local is { } me && me.SteamId.AccountType.ToString() != "Individual");

	/// <summary>
	/// Appends a line to <c>net-trace-host.log</c> / <c>net-trace-guest.log</c> in the game's data folder (test sessions only), so a
	/// script can see what the second instance did; its console log is not reachable from the editor.
	/// </summary>
	public static void Trace( string line )
	{
		if ( !Allowed )
		{
			return;
		}

		try
		{
			var file = Networking.IsHost ? "net-trace-host.log" : "net-trace-guest.log";
			var old = FileSystem.Data.FileExists( file ) ? FileSystem.Data.ReadAllText( file ) : "";
			FileSystem.Data.WriteAllText( file, old + $"{System.DateTime.Now:HH:mm:ss.fff} {line}\n" );
		}
		catch ( System.Exception )
		{
			// tracing must never break the game
		}
	}

	/// <summary>Deletes both trace files (start of a test).</summary>
	public static void ClearTrace()
	{
		foreach ( var file in new[] { "net-trace-host.log", "net-trace-guest.log" } )
		{
			if ( FileSystem.Data.FileExists( file ) )
			{
				FileSystem.Data.DeleteFile( file );
			}
		}
	}

	/// <summary>The directives the host puts into the setup, from the convars (empty in a normal game).</summary>
	public static OnlineDirectives FromConVars()
	{
		Schiffe.Core.Ai.AiDifficulty? auto = System.Enum.TryParse<Schiffe.Core.Ai.AiDifficulty>( AutoPlay, true, out var d ) ? d : null;
		var liar = LieOnce.Equals( "host", System.StringComparison.OrdinalIgnoreCase ) ? 0 : LieOnce.Equals( "guest", System.StringComparison.OrdinalIgnoreCase ) ? 1 : -1;
		return new OnlineDirectives { AutoPlay = auto, LiarSeat = liar, TimeScale = TimeScale };
	}
}
