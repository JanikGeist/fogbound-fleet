using System.Text.Json;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Settings;

namespace Schiffe.Core.Tests;

[TestClass]
public class CalloutsTests
{
	private static readonly string?[] Classes = { "carrier", "battleship", "battlecruiser", "cruiser", "submarine", "frigate", "destroyer", null };

	[TestMethod]
	public void OnlyMoreImportantNewsCutsALineOff()
	{
		Assert.IsTrue( Callouts.Speaks( CalloutKind.YourTurn, null ) );
		Assert.IsTrue( Callouts.Speaks( CalloutKind.Miss, CalloutKind.Incoming ) );
		Assert.IsTrue( Callouts.Speaks( CalloutKind.Sunk, CalloutKind.Hit ) );
		Assert.IsTrue( Callouts.Speaks( CalloutKind.EnemyOrder, CalloutKind.Hit ) );
		Assert.IsFalse( Callouts.Speaks( CalloutKind.Hit, CalloutKind.Hit ) );
		Assert.IsFalse( Callouts.Speaks( CalloutKind.Miss, CalloutKind.Sunk ) );
		Assert.IsFalse( Callouts.Speaks( CalloutKind.YourTurn, CalloutKind.Miss ) );
	}

	[TestMethod]
	public void RoutineLinesHaveTheirOwnCooldownAndNewsHasNone()
	{
		var pacing = new CalloutPacing();
		Assert.IsTrue( pacing.Due( CalloutKind.Miss, true, 0f ) );
		Assert.IsFalse( pacing.Due( CalloutKind.Miss, true, 24f ) );
		Assert.IsTrue( pacing.Due( CalloutKind.Miss, true, 25f ) );
		Assert.IsTrue( pacing.Due( CalloutKind.Miss, false, 32f ), "each side has its own" );
		for ( var i = 0; i < 5; i++ )
		{
			Assert.IsTrue( pacing.Due( CalloutKind.Hit, true, 32f ) );
			Assert.IsTrue( pacing.Due( CalloutKind.Sunk, false, 32f ) );
		}
	}

	/// <summary>An enemy shell every 9 s that always misses: both lines are heard over the match, never on the same shell.</summary>
	[TestMethod]
	public void IncomingAndTheMissNeverShareAShell()
	{
		var pacing = new CalloutPacing();
		int incoming = 0, missed = 0;
		for ( var shell = 0; shell < 40; shell++ )
		{
			var first = pacing.Due( CalloutKind.Incoming, false, shell * 9f );
			var second = pacing.Due( CalloutKind.Miss, false, (shell * 9f) + 2.5f );
			Assert.IsFalse( first && second, $"shell {shell}" );
			incoming += first ? 1 : 0;
			missed += second ? 1 : 0;
		}

		Assert.IsTrue( incoming is >= 5 and <= 10, $"incoming {incoming}" );
		Assert.IsTrue( missed is >= 5 and <= 12, $"missed {missed}" );
	}

	/// <summary>Every callout has a phrase and a recording with existing takes in every language. The orders of the new ships have none yet: no rule set of the game has them.</summary>
	[TestMethod]
	public void EveryCalloutIsWrittenAndRecorded()
	{
		var root = LocalizationParityTests.RepoRootPath();
		foreach ( var lang in GameSettings.SupportedLanguages )
		{
			var phrases = File.ReadAllText( Path.Combine( root, "Assets", "localization", lang, "audio.json" ) );
			foreach ( var kind in Enum.GetValues<CalloutKind>() )
			{
				foreach ( var (own, order) in FleetOrders.All.SelectMany( o => new[] { (true, o), (false, o) } ) )
				{
					StringAssert.Contains( phrases, $"\"{Callouts.Token( kind, own, order )}\"" );
					foreach ( var ship in Classes )
					{
						var sound = Path.Combine( root, "Assets", Callouts.Sound( kind, own, ship, lang, order ) );
						Assert.IsTrue( File.Exists( sound ), $"no recording: {sound}" );
						using var json = JsonDocument.Parse( File.ReadAllText( sound ) );
						foreach ( var take in json.RootElement.GetProperty( "Sounds" ).EnumerateArray() )
						{
							var wav = Path.Combine( root, "Assets", Path.ChangeExtension( take.GetString()!, ".wav" ) );
							Assert.IsTrue( File.Exists( wav ), $"no take: {wav}" );
						}
					}
				}
			}
		}
	}

	[TestMethod]
	public void TheShotTimeReminderComesOncePerTurn()
	{
		var warning = new ShotTimeWarning();
		Assert.IsFalse( warning.Update( null, false ), "no timer offline" );
		Assert.IsFalse( warning.Update( 45, true ) );
		Assert.IsFalse( warning.Update( 10.1, true ) );
		Assert.IsTrue( warning.Update( 10, true ) );
		Assert.IsFalse( warning.Update( 9, true ), "said already" );
		Assert.IsFalse( warning.Update( null, true ), "the answer to a scout is on its way" );
		Assert.IsFalse( warning.Update( 8, true ), "still the same turn" );
		Assert.IsFalse( warning.Update( 5, false ), "the enemy's time" );
		Assert.IsFalse( warning.Update( 45, true ) );
		Assert.IsTrue( warning.Update( 9.9, true ), "the next turn" );
	}
}
