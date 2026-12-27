#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Schiffe.Core.Text;

/// <summary>
/// The game's phrase tables, one per language (ADR-0021). The engine's own <c>Language</c> follows the s&amp;box language and
/// can't be switched by a game, so the in-game language setting looks phrases up here instead. Loading the files is the
/// UI layer's job (<c>Loc</c>); this class only parses, stores and resolves, so it is testable without the engine.
/// </summary>
/// <remarks>
/// Lookup mirrors the engine's: a token missing in the language falls back to <see cref="FallbackLanguage"/>, an unknown
/// token returns the token itself, and <c>{Name}</c> placeholders are filled from the arguments (case-insensitive; an
/// unmatched placeholder stays as written).
/// </remarks>
public sealed class PhraseBook
{
	/// <summary>Language every other one falls back to.</summary>
	public const string FallbackLanguage = "en";

	private readonly Dictionary<string, Dictionary<string, string>> _languages = new( StringComparer.OrdinalIgnoreCase );

	/// <summary>Languages that have at least one phrase.</summary>
	public IEnumerable<string> Languages => _languages.Keys;

	/// <summary>Number of phrases stored for <paramref name="language"/> (0 if unknown).</summary>
	public int Count( string language ) => _languages.TryGetValue( language, out var map ) ? map.Count : 0;

	/// <summary>
	/// Parses one localization file: a flat JSON object of <c>"token": "text"</c>. Entries that aren't strings are skipped;
	/// invalid JSON gives an empty result (never throws).
	/// </summary>
	public static IReadOnlyDictionary<string, string> Parse( string? json )
	{
		var result = new Dictionary<string, string>( StringComparer.Ordinal );
		if ( string.IsNullOrWhiteSpace( json ) )
		{
			return result;
		}

		try
		{
			if ( JsonNode.Parse( json ) is not JsonObject root )
			{
				return result;
			}

			foreach ( var (key, node) in root )
			{
				if ( node is JsonValue v && v.TryGetValue( out string? text ) && text is not null )
				{
					result[key] = text;
				}
			}
		}
		catch ( JsonException )
		{
			// Fall through: a broken file adds nothing, the fallback language still answers.
		}

		return result;
	}

	/// <summary>Adds (or overwrites) phrases of <paramref name="language"/>.</summary>
	public void Add( string language, IReadOnlyDictionary<string, string> phrases )
	{
		ArgumentNullException.ThrowIfNull( language );
		ArgumentNullException.ThrowIfNull( phrases );
		if ( !_languages.TryGetValue( language, out var map ) )
		{
			map = new Dictionary<string, string>( StringComparer.Ordinal );
			_languages[language] = map;
		}

		foreach ( var (token, text) in phrases )
		{
			map[token] = text;
		}
	}

	/// <summary>True if <paramref name="language"/> itself (no fallback) has <paramref name="token"/>.</summary>
	public bool Has( string language, string token ) => _languages.TryGetValue( language, out var map ) && map.ContainsKey( token );

	/// <summary>
	/// The phrase of <paramref name="token"/> in <paramref name="language"/>, else in <see cref="FallbackLanguage"/>, else the token.
	/// A leading <c>#</c> (the Razor token marker) is ignored. Placeholders are filled from <paramref name="args"/>.
	/// </summary>
	public string Get( string language, string token, IReadOnlyDictionary<string, object?>? args = null )
	{
		if ( string.IsNullOrEmpty( token ) )
		{
			return token ?? "";
		}

		var key = token[0] == '#' ? token[1..] : token;
		if ( !TryGet( language, key, out var text ) && !TryGet( FallbackLanguage, key, out text ) )
		{
			return key;
		}

		return args is null || args.Count == 0 ? text : Format( text, args );
	}

	private bool TryGet( string language, string key, out string text )
	{
		text = "";
		return language is not null && _languages.TryGetValue( language, out var map ) && map.TryGetValue( key, out text! );
	}

	/// <summary>Replaces each <c>{Name}</c> with the matching argument (invariant formatting for numbers).</summary>
	public static string Format( string text, IReadOnlyDictionary<string, object?> args )
	{
		ArgumentNullException.ThrowIfNull( text );
		ArgumentNullException.ThrowIfNull( args );
		var sb = new StringBuilder( text.Length + 16 );
		var i = 0;
		while ( i < text.Length )
		{
			var open = text.IndexOf( '{', i );
			var close = open < 0 ? -1 : text.IndexOf( '}', open + 1 );
			if ( close < 0 )
			{
				sb.Append( text, i, text.Length - i );
				break;
			}

			sb.Append( text, i, open - i );
			var name = text.Substring( open + 1, close - open - 1 );
			if ( Lookup( args, name, out var value ) )
			{
				sb.Append( value is IFormattable f ? f.ToString( null, CultureInfo.InvariantCulture ) : value?.ToString() );
			}
			else
			{
				sb.Append( text, open, close - open + 1 );
			}

			i = close + 1;
		}

		return sb.ToString();
	}

	private static bool Lookup( IReadOnlyDictionary<string, object?> args, string name, out object? value )
	{
		if ( args.TryGetValue( name, out value ) )
		{
			return true;
		}

		foreach ( var (key, v) in args )
		{
			if ( string.Equals( key, name, StringComparison.OrdinalIgnoreCase ) )
			{
				value = v;
				return true;
			}
		}

		value = null;
		return false;
	}
}
