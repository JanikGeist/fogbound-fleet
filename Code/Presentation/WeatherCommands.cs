namespace Schiffe.Presentation;

/// <summary>Console commands for judging the sea in a running battle: switch or cycle the weather (keeps the time of day).</summary>
public static class WeatherCommands
{
	/// <summary>Blends the running battle to another weather: <c>schiffe_weather storm</c>.</summary>
	[ConCmd( "schiffe_weather" )]
	public static void SetWeather( string weatherId )
	{
		var director = Sandbox.Game.ActiveScene?.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		if ( director is null || !director.Blend( director.TimeOfDay?.Id ?? "midday", weatherId ) )
		{
			Log.Warning( $"schiffe_weather: no battle running or no weather '{weatherId}' ({string.Join( ", ", Schiffe.Data.ContentCatalog.Weathers().Select( w => w.Id ) )})" );
		}
	}

	/// <summary>Cycles the running battle through every weather, <paramref name="seconds"/> each (0 stops): <c>schiffe_weather_cycle 30</c>.</summary>
	[ConCmd( "schiffe_weather_cycle" )]
	public static void CycleWeather( float seconds ) => ConditionsDirector.CycleSeconds = MathF.Max( seconds, 0f );
}
