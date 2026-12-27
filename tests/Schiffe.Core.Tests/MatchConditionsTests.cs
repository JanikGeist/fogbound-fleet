using Schiffe.Game;

namespace Schiffe.Core.Tests;

[TestClass]
public class MatchConditionsTests
{
	private static readonly string[] Times = { "midday", "golden_hour" };
	private static readonly string[] Weathers = { "calm", "clear" };

	[TestMethod]
	public void MapDefault_UsesTheMapsPresets()
	{
		var r = new MatchConditions().Resolve( "golden_hour", "calm", Times, Weathers, 1 );
		Assert.AreEqual( ("golden_hour", "calm"), r );
	}

	[TestMethod]
	public void ExplicitChoice_WinsOverTheMapDefault()
	{
		var r = new MatchConditions { TimeOfDayId = "midday", WeatherId = "clear" }.Resolve( "golden_hour", "calm", Times, Weathers, 1 );
		Assert.AreEqual( ("midday", "clear"), r );
	}

	[TestMethod]
	public void Random_IsDeterministicInTheSeed_AndCoversEveryPreset()
	{
		var c = new MatchConditions { TimeOfDayId = MatchConditions.Random, WeatherId = MatchConditions.Random };
		Assert.AreEqual( c.Resolve( "midday", "clear", Times, Weathers, 42 ), c.Resolve( "midday", "clear", Times, Weathers, 42 ) );

		var seen = new HashSet<(string, string)>();
		for ( ulong seed = 1; seed < 200; seed++ )
		{
			seen.Add( c.Resolve( "midday", "clear", Times, Weathers, seed ) );
		}

		Assert.AreEqual( 4, seen.Count );
	}

	[TestMethod]
	public void RandomWeather_DoesNotDependOnTheTimeOfDayChoice()
	{
		for ( ulong seed = 1; seed < 50; seed++ )
		{
			var a = new MatchConditions { TimeOfDayId = MatchConditions.Random, WeatherId = MatchConditions.Random }.Resolve( "midday", "clear", Times, Weathers, seed );
			var b = new MatchConditions { TimeOfDayId = "midday", WeatherId = MatchConditions.Random }.Resolve( "midday", "clear", Times, Weathers, seed );
			Assert.AreEqual( a.Weather, b.Weather );
		}
	}

	[TestMethod]
	public void UnknownIds_FallBackToTheMapDefaultThenTheFirstPreset()
	{
		var c = new MatchConditions { TimeOfDayId = "dusk", WeatherId = "storm" };
		Assert.AreEqual( ("golden_hour", "calm"), c.Resolve( "golden_hour", "calm", Times, Weathers, 1 ) );
		Assert.AreEqual( ("midday", "calm"), c.Resolve( "nope", "nada", Times, Weathers, 1 ) );
	}

	[TestMethod]
	public void SetupDefaultsToTheMapsConditions()
	{
		Assert.AreEqual( MatchConditions.MapDefault, MatchSetup.Default.Conditions.TimeOfDayId );
		Assert.AreEqual( MatchConditions.MapDefault, MatchSetup.Default.Conditions.WeatherId );
	}
}
