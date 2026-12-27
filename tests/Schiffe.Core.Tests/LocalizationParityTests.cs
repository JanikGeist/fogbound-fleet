using System.Text.Json;

namespace Schiffe.Core.Tests;

/// <summary>Every English localization file needs a German twin with the same keys and no empty values.</summary>
[TestClass]
public class LocalizationParityTests
{
	public static string RepoRootPath()
	{
		var dir = new DirectoryInfo( AppContext.BaseDirectory );
		while ( dir is not null && !File.Exists( Path.Combine( dir.FullName, "schiffe_versenken.sbproj" ) ) )
		{
			dir = dir.Parent;
		}

		Assert.IsNotNull( dir, "repo root (schiffe_versenken.sbproj) not found above " + AppContext.BaseDirectory );
		return dir.FullName;
	}

	/// <summary>The localization folder (<c>Assets/localization</c>, ADR-0021): one sub-folder per language.</summary>
	public static string LocalizationRoot() => Path.Combine( RepoRootPath(), "Assets", "localization" );

	private static Dictionary<string, string> Load( string path )
	{
		using var doc = JsonDocument.Parse( File.ReadAllText( path ) );
		Assert.AreEqual( JsonValueKind.Object, doc.RootElement.ValueKind, $"{path} must be a flat object" );
		var map = new Dictionary<string, string>();
		foreach ( var p in doc.RootElement.EnumerateObject() )
		{
			Assert.AreEqual( JsonValueKind.String, p.Value.ValueKind, $"{path}: '{p.Name}' must be a string" );
			Assert.IsTrue( map.TryAdd( p.Name, p.Value.GetString()! ), $"{path}: duplicate key '{p.Name}'" );
		}

		return map;
	}

	[TestMethod]
	public void EnAndDe_HaveSameFilesKeysAndNoEmptyValues()
	{
		var root = LocalizationRoot();
		var en = Directory.GetFiles( Path.Combine( root, "en" ), "*.json" ).Select( Path.GetFileName ).Order().ToArray();
		var de = Directory.GetFiles( Path.Combine( root, "de" ), "*.json" ).Select( Path.GetFileName ).Order().ToArray();
		Assert.IsTrue( en.Length > 0, "no English localization files" );
		CollectionAssert.AreEqual( en, de, "en/ and de/ must contain the same file names" );

		foreach ( var file in en )
		{
			var e = Load( Path.Combine( root, "en", file! ) );
			var d = Load( Path.Combine( root, "de", file! ) );
			CollectionAssert.AreEquivalent( e.Keys.ToList(), d.Keys.ToList(), $"key sets differ in {file}" );
			foreach ( var (lang, map) in new[] { ("en", e), ("de", d) } )
			{
				foreach ( var (key, value) in map )
				{
					Assert.IsFalse( string.IsNullOrWhiteSpace( value ), $"{lang}/{file}: '{key}' is empty" );
				}
			}
		}
	}
}
