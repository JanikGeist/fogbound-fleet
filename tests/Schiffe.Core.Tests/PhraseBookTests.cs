using Schiffe.Core.Text;

namespace Schiffe.Core.Tests;

[TestClass]
public class PhraseBookTests
{
	private static PhraseBook Book()
	{
		var book = new PhraseBook();
		book.Add( "en", PhraseBook.Parse( "{\"menu.play\":\"Play\",\"only.en\":\"English only\",\"shots\":\"{n} shots at {Cell}\"}" ) );
		book.Add( "de", PhraseBook.Parse( "{\"menu.play\":\"Spielen\",\"shots\":\"{n} Schüsse auf {Cell}\"}" ) );
		return book;
	}

	[TestMethod]
	public void LooksUpTheLanguageThenEnglishThenTheToken()
	{
		var book = Book();

		Assert.AreEqual( "Spielen", book.Get( "de", "menu.play" ) );
		Assert.AreEqual( "Play", book.Get( "en", "menu.play" ) );
		Assert.AreEqual( "English only", book.Get( "de", "only.en" ), "missing translation falls back to English" );
		Assert.AreEqual( "no.such.token", book.Get( "de", "no.such.token" ) );
		Assert.AreEqual( "Play", book.Get( "fr", "menu.play" ), "unknown language falls back to English" );
	}

	[TestMethod]
	public void RazorHashMarkerIsIgnored()
	{
		Assert.AreEqual( "Spielen", Book().Get( "de", "#menu.play" ) );
		Assert.AreEqual( "missing", Book().Get( "de", "#missing" ) );
	}

	[TestMethod]
	public void EmptyTokenGivesEmptyText()
	{
		Assert.AreEqual( "", Book().Get( "de", "" ) );
		Assert.AreEqual( "", Book().Get( "de", null! ) );
	}

	[TestMethod]
	public void PlaceholdersAreFilledCaseInsensitivelyWithInvariantNumbers()
	{
		var args = new Dictionary<string, object?> { ["N"] = 2.5, ["cell"] = "C7" };

		Assert.AreEqual( "2.5 Schüsse auf C7", Book().Get( "de", "shots", args ) );
	}

	[TestMethod]
	public void UnmatchedOrBrokenPlaceholdersStayAsWritten()
	{
		var args = new Dictionary<string, object?> { ["a"] = 1, ["nothing"] = null };

		Assert.AreEqual( "1 {b} {nothing", PhraseBook.Format( "{a} {b} {nothing", args ) );
		Assert.AreEqual( "x  y", PhraseBook.Format( "x {nothing} y", args ), "a null argument prints as nothing" );
		Assert.AreEqual( "plain", PhraseBook.Format( "plain", args ) );
	}

	[TestMethod]
	public void ParseKeepsStringsAndSurvivesBadInput()
	{
		var map = PhraseBook.Parse( "{\"a\":\"A\",\"n\":3,\"o\":{\"x\":\"y\"},\"b\":\"B\"}" );

		CollectionAssert.AreEquivalent( new[] { "a", "b" }, map.Keys.ToList() );
		Assert.AreEqual( 0, PhraseBook.Parse( "[1,2]" ).Count );
		Assert.AreEqual( 0, PhraseBook.Parse( "{broken" ).Count );
		Assert.AreEqual( 0, PhraseBook.Parse( "  " ).Count );
		Assert.AreEqual( 0, PhraseBook.Parse( null ).Count );
	}

	[TestMethod]
	public void AddMergesAndOverwritesAndCounts()
	{
		var book = Book();
		book.Add( "de", new Dictionary<string, string> { ["menu.play"] = "Los", ["extra"] = "Mehr" } );

		Assert.AreEqual( "Los", book.Get( "de", "menu.play" ) );
		Assert.AreEqual( 3, book.Count( "de" ) );
		Assert.AreEqual( 0, book.Count( "fr" ) );
		Assert.IsTrue( book.Has( "de", "extra" ) );
		Assert.IsFalse( book.Has( "de", "only.en" ) );
		Assert.IsFalse( book.Has( "fr", "extra" ) );
		CollectionAssert.AreEquivalent( new[] { "en", "de" }, book.Languages.ToList() );
	}

	[TestMethod]
	public void ShippedFilesLoadIntoTheBookWithEveryGermanPhrase()
	{
		var book = new PhraseBook();
		foreach ( var lang in new[] { "en", "de" } )
		{
			foreach ( var file in Directory.GetFiles( Path.Combine( LocalizationParityTests.LocalizationRoot(), lang ), "*.json" ) )
			{
				book.Add( lang, PhraseBook.Parse( File.ReadAllText( file ) ) );
			}
		}

		Assert.IsTrue( book.Count( "en" ) > 100 );
		Assert.AreEqual( book.Count( "en" ), book.Count( "de" ) );
		Assert.AreEqual( "Gegen KI spielen", book.Get( "de", "menu.play_vs_ai" ) );
	}
}
