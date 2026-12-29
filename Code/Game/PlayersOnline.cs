using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Sandbox.Services;

namespace Schiffe.Game;

/// <summary>Somebody who is playing the game right now.</summary>
/// <param name="Doing">What they are doing: <c>menu</c>, <c>vs AI</c> or <c>online</c>.</param>
public sealed record OnlinePlayer( long SteamId, string Name, string Doing );

/// <summary>
/// Who is playing right now, for the author's panel (ADR-0060). s&amp;box only tells how many play a game, so every game keeps one public record per day in the
/// s&amp;box database and touches it every few minutes: the Steam name and what the player is doing. The backend adds whose it is and when it was touched.
/// Yesterday's record is deleted when a new one is made. Nothing here throws.
/// </summary>
public static class PlayersOnline
{
	private const string TableName = "players_online";
	private const string RecordFile = "online.txt"; // id of the record, to delete it on another day
	private const float FirstBeatSeconds = 10f;
	private const float BeatSeconds = 240f;
	private const double FreshMinutes = 5; // a bit more than a beat
	private const int PageSize = 100;
	private const int MaxPages = 20;
	private const int MaxFailures = 3;
	private const int MaxName = 40;

	private static float _nextBeat = -1f;
	private static Database.Record _record;
	private static bool _busy;
	private static int _failures;

	private static string DayOf( DateTimeOffset time ) => time.UtcDateTime.ToString( "yyyyMMdd" );

	/// <summary>Every frame, in the menu and in a match. The editor and test accounts don't report.</summary>
	public static void Tick( string doing )
	{
		if ( _nextBeat < 0f )
		{
			_nextBeat = RealTime.Now + FirstBeatSeconds;
		}

		if ( Application.IsEditor || OnlineDebug.Allowed || _busy || _failures >= MaxFailures || RealTime.Now < _nextBeat )
		{
			return;
		}

		_nextBeat = RealTime.Now + BeatSeconds;
		_ = BeatAsync( doing );
	}

	private static async Task BeatAsync( string doing )
	{
		_busy = true;
		try
		{
			var day = DayOf( DateTimeOffset.UtcNow );
			var value = new JsonObject { ["name"] = Sandbox.Utility.Steam.PersonaName, ["doing"] = doing }.ToJsonString();
			var table = Database.GetTable( TableName );
			if ( _record?.Group != day )
			{
				_record = (await table.ListOwned( day, 0, 1 )).Records.FirstOrDefault(); // from an earlier start today
			}

			if ( _record is not null )
			{
				_record = await _record.Update( value );
			}
			else
			{
				await DeleteLastAsync( table );
				_record = await table.Create( day, value, day, true );
				FileSystem.Data.WriteAllText( RecordFile, _record.Id.ToString() );
			}

			_failures = 0;
		}
		catch ( Exception e )
		{
			_record = null; // read it again
			_failures++;
			Log.Info( $"Players online: not reported ({e.Message})" );
		}

		_busy = false;
	}

	private static async Task DeleteLastAsync( Database.Table table )
	{
		try
		{
			if ( FileSystem.Data.FileExists( RecordFile ) && long.TryParse( FileSystem.Data.ReadAllText( RecordFile ), out var id ) )
			{
				var last = await table.Get( id );
				if ( (long)last.OwnerSteamId == (long)Sandbox.Utility.Steam.SteamId )
				{
					await last.Delete();
				}
			}
		}
		catch ( Exception e )
		{
			Log.Info( $"Players online: the last record is gone already ({e.Message})" );
		}
	}

	/// <summary>Everybody who is playing, by name. Null if the backend didn't answer.</summary>
	public static async Task<IReadOnlyList<OnlinePlayer>> ListAsync()
	{
		try
		{
			var now = DateTimeOffset.UtcNow;
			var table = Database.GetTable( TableName );
			var found = new Dictionary<long, OnlinePlayer>();
			foreach ( var day in new[] { DayOf( now.AddMinutes( -FreshMinutes ) ), DayOf( now ) }.Distinct() )
			{
				long? cursor = 0;
				for ( var i = 0; i < MaxPages && cursor is { } from; i++ )
				{
					var page = await table.List( day, from, PageSize );
					foreach ( var r in page.Records.Where( r => (now - r.UpdatedAt).TotalMinutes < FreshMinutes ) )
					{
						found[(long)r.OwnerSteamId] = Read( (long)r.OwnerSteamId, r.Value );
					}

					cursor = page.NextCursor;
				}
			}

			return found.Values.OrderBy( p => p.Name, StringComparer.OrdinalIgnoreCase ).ToList();
		}
		catch ( Exception e )
		{
			Log.Info( $"Players online: could not be read ({e.Message})" );
			return null;
		}
	}

	private static OnlinePlayer Read( long steamId, string value )
	{
		string Text( JsonObject o, string key ) => o?[key] is JsonValue v && v.TryGetValue<string>( out var s ) ? s[..Math.Min( s.Length, MaxName )] : "";
		JsonObject o = null;
		try
		{
			o = JsonNode.Parse( value ) as JsonObject;
		}
		catch ( System.Text.Json.JsonException )
		{
			// anybody can write anything into their own record
		}

		return new OnlinePlayer( steamId, Text( o, "name" ) is { Length: > 0 } name ? name : steamId.ToString(), Text( o, "doing" ) );
	}
}
