using Schiffe.Core.Fleets;
using Schiffe.Core.Settings;
using Schiffe.Core.Text;
using Schiffe.Game;

namespace Schiffe.UI;

/// <summary>
/// Localization: every player-facing string goes through a token (EN and DE in <c>Assets/localization/&lt;lang&gt;/*.json</c>).
/// The language is the game's own setting (<see cref="GameSettings.Language"/>), not the engine's: s&amp;box doesn't let a game
/// switch <c>Language.SelectedCode</c>, so phrases are looked up in a <see cref="PhraseBook"/> loaded from the mounted files
/// (ADR-0021). Razor markup uses <c>@Loc.T( "token" )</c>, never the engine's <c>#token</c> shorthand.
/// </summary>
public static class Loc
{
	/// <summary>Folder of the phrase files in the mounted file system (one sub-folder per language).</summary>
	public const string Folder = "localization";

	private static PhraseBook _book;

	/// <summary>The language phrases are shown in (one of <see cref="GameSettings.SupportedLanguages"/>).</summary>
	public static string LanguageCode => SettingsStore.Current.Language;

	private static PhraseBook Book => _book ??= Load();

	/// <summary>The phrase of a token in the current language (English if it has none, the token if English has none either).</summary>
	public static string T( string token ) => Book.Get( LanguageCode, token );

	/// <summary>The phrase with one <c>{name}</c> placeholder filled in.</summary>
	public static string T( string token, string name, object value ) => Book.Get( LanguageCode, token, new Dictionary<string, object> { [name] = value } );

	/// <summary>The phrase with several placeholders filled in.</summary>
	public static string T( string token, params (string Name, object Value)[] args )
	{
		var map = new Dictionary<string, object>();
		foreach ( var (name, value) in args )
		{
			map[name] = value;
		}

		return Book.Get( LanguageCode, token, map );
	}

	/// <summary>The localized name of a ship class.</summary>
	public static string Ship( ShipClassId id ) => T( $"ship.{id.Value}.name" );

	/// <summary>"C7" style coordinate (kept untranslated, shown in a monospaced face).</summary>
	public static string Cell( Schiffe.Core.Grid.Coord? c ) => c?.ToString() ?? "–";

	/// <summary>The name of a language in that language (for the selector: "English", "Deutsch").</summary>
	public static string LanguageName( string code ) => Book.Get( code, "settings.language.self" );

	/// <summary>Drops the loaded phrases; the next lookup reads the files again (after editing them: <c>schiffe_loc_reload</c>).</summary>
	[ConCmd( "schiffe_loc_reload" )]
	public static void Reload() => _book = null;

	/// <summary>In the editor, re-reads the phrase files (called when a scene's UI starts, so edited JSON shows on the next play).</summary>
	public static void ReloadInEditor()
	{
		if ( Application.IsEditor )
		{
			Reload();
		}
	}

	/// <summary>Number of phrases loaded for <paramref name="language"/> (verification).</summary>
	public static int PhraseCount( string language ) => Book.Count( language );

	private static PhraseBook Load()
	{
		var book = new PhraseBook();
		foreach ( var language in GameSettings.SupportedLanguages )
		{
			var dir = $"{Folder}/{language}";
			foreach ( var file in FileSystem.Mounted.FindFile( dir, "*.json" ) )
			{
				try
				{
					book.Add( language, PhraseBook.Parse( FileSystem.Mounted.ReadAllText( $"{dir}/{file}" ) ) );
				}
				catch ( System.Exception e )
				{
					Log.Warning( $"Localization file {dir}/{file} could not be read: {e.Message}" );
				}
			}
		}

		if ( book.Count( PhraseBook.FallbackLanguage ) == 0 )
		{
			Log.Error( $"No phrases found under '{Folder}/{PhraseBook.FallbackLanguage}': the UI shows raw tokens" );
		}

		return book;
	}
}
