#nullable enable

using System.Collections.Generic;

namespace Schiffe.Game;

/// <summary>One line of the credits screen: a name (never translated) and what it is credited for (a localization token).</summary>
/// <param name="Name">Person, studio or product, exactly as written in <c>CREDITS.md</c>.</param>
/// <param name="DetailToken">Token of the line under the name.</param>
public sealed record CreditEntry( string Name, string DetailToken );

/// <summary>A section of the credits screen, mirroring a <c>## Heading</c> of <c>CREDITS.md</c>.</summary>
/// <param name="HeadingToken">Token of the heading shown in the game.</param>
/// <param name="MarkdownHeading">The <c>## </c> heading in <c>CREDITS.md</c> this section mirrors.</param>
/// <param name="Entries">The lines; empty shows "none yet".</param>
public sealed record CreditSection( string HeadingToken, string MarkdownHeading, IReadOnlyList<CreditEntry> Entries );

/// <summary>
/// The credits screen's content (GDD menus): a hand-kept copy of <c>CREDITS.md</c>, which stays the source of truth (it is
/// outside the game's mounted files and has links and licence prose that don't belong on screen). <c>CreditsTests</c> fails
/// when a <c>CREDITS.md</c> section has no counterpart here, or a name here isn't in its section there.
/// </summary>
public static class Credits
{
	/// <summary>Sections in screen order (built on each call: a static list would survive the editor's hotload unchanged).</summary>
	public static IReadOnlyList<CreditSection> Sections => new[]
	{
		new CreditSection( "credits.section.code", "Code", new[]
		{
			new CreditEntry( "EXPAndMore", "credits.code.rights" ),
		} ),
		new CreditSection( "credits.section.engine", "Engine (s&box by Facepunch)", new[]
		{
			new CreditEntry( "s&box", "credits.engine.sbox" ),
			new CreditEntry( "game.minimal", "credits.engine.template" ),
		} ),
		new CreditSection( "credits.section.art", "Art", System.Array.Empty<CreditEntry>() ),
		new CreditSection( "credits.section.audio", "Audio", new[]
		{
			new CreditEntry( "Qwen3-TTS", "credits.audio.voices" ),
			new CreditEntry( "Kevin MacLeod", "credits.audio.music" ),
			new CreditEntry( "Sonniss #GameAudioGDC", "credits.audio.sonniss" ),
			new CreditEntry( "Glaneur de sons", "credits.audio.campfire" ),
			new CreditEntry( "Wikimedia Commons", "credits.audio.fireworks" ),
		} ),
		new CreditSection( "credits.section.fonts", "Fonts", new[]
		{
			new CreditEntry( "Poppins", "credits.fonts.poppins" ),
			new CreditEntry( "Roboto Mono", "credits.fonts.robotomono" ),
		} ),
	};
}
