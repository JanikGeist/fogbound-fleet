using System.Threading.Tasks;
using Sandbox.Services;
using Schiffe.Core.Progress;

namespace Schiffe.Game;

/// <summary>
/// The author's changes to players (<see cref="AccountChanges"/>) in the s&amp;box database: one public record per player, in the group named after the
/// player's Steam ID (ADR-0058). Anybody can add records to a group, but the backend names each one's owner and lets nobody else change it, so only the
/// author's record counts. Nothing here throws.
/// </summary>
public static class AccountChangesTable
{
	/// <summary>A player's changes, and the record they are in (null: there is none yet).</summary>
	public sealed record Entry( AccountChanges Changes, Database.Record Record );

	private const string TableName = "account_changes";
	private const int PageSize = 100;
	private const int MaxPages = 20; // somebody else could fill the group

	/// <summary>Why the last call failed, for the author's panel.</summary>
	public static string Error { get; private set; }

	/// <summary>Reads a player's changes. Null if the backend didn't answer.</summary>
	public static async Task<Entry> ReadAsync( long steamId )
	{
		try
		{
			var table = Database.GetTable( TableName );
			long? cursor = 0;
			for ( var i = 0; i < MaxPages && cursor is { } from; i++ )
			{
				var page = await table.List( steamId.ToString(), from, PageSize );
				var mine = page.Records.FirstOrDefault( r => AdminAccess.Is( (long)r.OwnerSteamId ) && r.Key == steamId.ToString() );
				if ( mine is not null )
				{
					return new Entry( AccountChanges.Deserialize( mine.Value ) ?? AccountChanges.None, mine );
				}

				cursor = page.NextCursor;
			}

			if ( cursor is null )
			{
				return new Entry( AccountChanges.None, null );
			}

			Error = "too many records of other players in the way";
		}
		catch ( Exception e )
		{
			Error = e.Message;
		}

		Log.Info( $"Account changes could not be read ({Error})" );
		return null;
	}

	/// <summary>Author only: saves a player's changes. Null if that failed, for example because they were changed elsewhere since <paramref name="entry"/> was read.</summary>
	public static async Task<Entry> SaveAsync( long steamId, Entry entry, AccountChanges changes )
	{
		if ( !AdminAccess.Local )
		{
			return null;
		}

		try
		{
			var record = entry.Record is { } old
				? await old.Update( changes.Serialize() )
				: await Database.GetTable( TableName ).Create( steamId.ToString(), changes.Serialize(), steamId.ToString(), true );
			return new Entry( changes, record );
		}
		catch ( Exception e )
		{
			Error = e.Message;
			Log.Warning( $"Account changes could not be saved: {e.Message}" );
			return null;
		}
	}
}
