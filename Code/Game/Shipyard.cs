using Schiffe.Core.Progress;

namespace Schiffe.Game;

/// <summary>
/// The player's fleet paint, chosen per ship class on the Shipyard screen and worn in every match (see <see cref="Camouflages"/>). Saved
/// with each change (<c>paint.txt</c> in <c>FileSystem.Data</c>); a match reads it when it starts. Also remembers which skins were bought
/// (<c>skins.txt</c>), so they stay wearable while s&amp;box can't be reached.
/// </summary>
public static class Shipyard
{
	private const string PaintFile = "paint.txt";

	private const string NoteFile = "skins.txt";

	private static string _paint;
	private static (string Paint, int Version, string Owned) _worn;
	private static HashSet<string> _note;

	/// <summary>The paint of every class, as <see cref="Camouflages"/> text, without anything the player has not bought.</summary>
	public static string Paint
	{
		get
		{
			_paint ??= Load();
			if ( _worn.Owned is null || _worn.Paint != _paint || _worn.Version != AnchorLedger.Version )
			{
				_worn = (_paint, AnchorLedger.Version, Camouflages.OnlyOwned( _paint, Owns ));
			}

			return _worn.Owned;
		}

		set
		{
			_paint = Camouflages.Sanitize( value );
			try
			{
				FileSystem.Data.WriteAllText( PaintFile, _paint );
			}
			catch ( System.Exception e )
			{
				Log.Warning( $"Fleet paint could not be saved: {e.Message}" );
			}
		}
	}

	/// <summary>True when the player has bought a shop item: what the backend says, or the note on this PC while that is unknown.</summary>
	public static bool Owns( string itemId ) => AnchorLedger.Confirmed?.Owns( itemId ) ?? (_note ??= LoadNote()).Contains( itemId );

	/// <summary>Remembers what the backend has confirmed as bought by the signed-in account.</summary>
	public static void Note( IEnumerable<string> owned )
	{
		var now = owned.ToHashSet();
		if ( (_note ??= LoadNote()).SetEquals( now ) )
		{
			return;
		}

		_note = now;
		try
		{
			FileSystem.Data.WriteAllText( NoteFile, $"{Account}:{string.Join( ",", now )}" );
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Bought skins could not be noted: {e.Message}" );
		}
	}

	/// <summary>Forgets the cached choices, so the next read comes from the files (verification).</summary>
	public static void Unload()
	{
		_paint = null;
		_note = null;
		_worn = default;
	}

	private static string Account => ((long)Sandbox.Utility.Steam.SteamId).ToString();

	private static HashSet<string> LoadNote()
	{
		try
		{
			var parts = (FileSystem.Data.FileExists( NoteFile ) ? FileSystem.Data.ReadAllText( NoteFile ) : "").Split( ':' );
			return parts.Length == 2 && parts[0] == Account ? parts[1].Split( ',' ).Where( id => ShopCatalogue.Find( id ) is not null ).ToHashSet() : new HashSet<string>();
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"The note of bought skins could not be read: {e.Message}" );
			return new HashSet<string>();
		}
	}

	private static string Load()
	{
		try
		{
			return Camouflages.Sanitize( FileSystem.Data.FileExists( PaintFile ) ? FileSystem.Data.ReadAllText( PaintFile ) : "" );
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Fleet paint could not be read: {e.Message}" );
			return "";
		}
	}
}
