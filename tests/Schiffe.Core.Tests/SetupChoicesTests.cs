using Schiffe.Core.Rules;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

[TestClass]
public class SetupChoicesTests
{
	[TestMethod]
	public void PresetsOfferEveryPlayableCombination_InMenuOrder()
	{
		var choices = SetupChoices.FromPresets();
		Assert.AreEqual( 24, choices.Count );
		Assert.AreEqual( ("open_sea", "classic"), (choices[0].MapId, choices[0].RuleId) );
		Assert.AreEqual( "map.three_brothers.name", choices[^1].MapToken );
		Assert.AreEqual( "rules.full_fleet.name", choices[^1].RuleToken );
		CollectionAssert.AreEqual( new[] { "classic", "fleet_orders", "salvo", "full_fleet" }, choices.Take( 4 ).Select( c => c.RuleId ).ToArray() );
		foreach ( var c in choices )
		{
			Assert.IsTrue( Compatibility.IsPlayable( MapPresets.ById( c.MapId )!, PresetContentSource.Instance.FindRuleSet( c.RuleId )! ) );
		}
	}

	[TestMethod]
	public void StartsWithFleetOrdersOnArchipelago()
	{
		var choices = SetupChoices.FromPresets();
		var first = SetupChoices.Preselected( choices );
		Assert.AreEqual( ("fleet_orders", "archipelago"), (first?.RuleId, first?.MapId) );
		Assert.AreEqual( choices[0], SetupChoices.Preselected( choices.Where( c => c.RuleId == "classic" ).ToList() ) );
		Assert.IsNull( SetupChoices.Preselected( new List<SetupChoice>() ) );
	}
}
