using System.Text.RegularExpressions;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

/// <summary>The credits screen (<see cref="Credits"/>) must mirror <c>CREDITS.md</c>, and its tokens must exist in EN and DE.</summary>
[TestClass]
public class CreditsTests
{
	private static Dictionary<string, string> MarkdownSections()
	{
		var text = File.ReadAllText( Path.Combine( LocalizationParityTests.RepoRootPath(), "CREDITS.md" ) );
		var sections = new Dictionary<string, string>();
		var parts = Regex.Split( text, @"^## ", RegexOptions.Multiline );
		foreach ( var part in parts.Skip( 1 ) )
		{
			var newline = part.IndexOf( '\n' );
			sections[part[..newline].Trim()] = part[(newline + 1)..];
		}

		return sections;
	}

	[TestMethod]
	public void EveryCreditsMdSectionIsOnScreenInTheSameOrder()
	{
		var md = MarkdownSections().Keys.ToList();

		CollectionAssert.AreEqual( md, Credits.Sections.Select( s => s.MarkdownHeading ).ToList() );
	}

	[TestMethod]
	public void EveryNameOnScreenIsInItsCreditsMdSection()
	{
		var md = MarkdownSections();
		foreach ( var section in Credits.Sections )
		{
			foreach ( var entry in section.Entries )
			{
				StringAssert.Contains( md[section.MarkdownHeading], entry.Name, $"CREDITS.md '{section.MarkdownHeading}'" );
			}
		}
	}

	[TestMethod]
	public void SectionsWithRealEntriesInCreditsMdAreNotEmptyOnScreen()
	{
		// "None yet." sections may be empty on screen; any other section must list something.
		var md = MarkdownSections();
		foreach ( var section in Credits.Sections )
		{
			var none = md[section.MarkdownHeading].Contains( "None yet", StringComparison.Ordinal );
			Assert.AreEqual( none, section.Entries.Count == 0, section.MarkdownHeading );
		}
	}

	[TestMethod]
	public void TokensExistInEnglishAndGerman()
	{
		foreach ( var lang in new[] { "en", "de" } )
		{
			var keys = Directory.GetFiles( Path.Combine( LocalizationParityTests.LocalizationRoot(), lang ), "*.json" )
				.SelectMany( f => System.Text.Json.JsonDocument.Parse( File.ReadAllText( f ) ).RootElement.EnumerateObject().Select( p => p.Name ) )
				.ToHashSet();
			var tokens = Credits.Sections.Select( s => s.HeadingToken ).Concat( Credits.Sections.SelectMany( s => s.Entries ).Select( e => e.DetailToken ) )
				.Append( "credits.title" ).Append( "credits.none_yet" ).Append( "menu.credits" )
				.Append( "credits.privacy.title" ).Append( "credits.privacy.playing" ).Append( "credits.privacy.tools" );
			foreach ( var token in tokens )
			{
				Assert.IsTrue( keys.Contains( token ), $"{lang} lacks '{token}'" );
			}
		}
	}
}
