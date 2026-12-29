namespace Schiffe.Presentation;

/// <summary>
/// The sound events the game plays, by role: the <c>.sound</c> assets under <c>Assets/sounds/</c> (one per event, its takes as a random
/// list; list and intent in <c>docs/design/sound-list.md</c>). Each event names its mixer as the default; the code still sets the target
/// mixer on every handle.
/// </summary>
public static class SoundIds
{
	/// <summary>Muzzle blast of a destroyer or submarine.</summary>
	public const string FireSmall = "sounds/battle/fire_small.sound";

	/// <summary>Muzzle blast of a cruiser (and of a ship whose class is not known).</summary>
	public const string FireMedium = "sounds/battle/fire_medium.sound";

	/// <summary>Muzzle blast of a battleship.</summary>
	public const string FireLarge = "sounds/battle/fire_large.sound";

	/// <summary>Anti-aircraft bursts of a carrier.</summary>
	public const string FireAa = "sounds/battle/fire_aa.sound";

	/// <summary>Shell in flight, outgoing; pitch rises while it flies.</summary>
	public const string ShellRush = "sounds/battle/shell_rush.sound";

	/// <summary>Shell in flight, incoming (heavier).</summary>
	public const string ShellRushIncoming = "sounds/battle/shell_rush_incoming.sound";

	/// <summary>Miss: shell into the water.</summary>
	public const string Miss = "sounds/battle/miss.sound";

	/// <summary>Hit: crunch, explosion, debris.</summary>
	public const string Hit = "sounds/battle/hit.sound";

	/// <summary>Persistent fire on a hit cell, a cluster of burning cells.</summary>
	public const string FireLoopLarge = "sounds/battle/fire_loop_large.sound";

	/// <summary>Persistent fire on a single hit cell. At most six fire loops play at once, the nearest to the camera.</summary>
	public const string FireLoopSmall = "sounds/battle/fire_loop_small.sound";

	/// <summary>Secondary explosion of a sinking ship.</summary>
	public const string SinkExplosion = "sounds/battle/sink_explosion.sound";

	/// <summary>Metal groan of a sinking hull.</summary>
	public const string SinkGroan = "sounds/battle/sink_groan.sound";

	/// <summary>Steam hiss of a sinking ship.</summary>
	public const string SinkSteam = "sounds/battle/sink_steam.sound";

	/// <summary>Air boiling up from a sinking ship.</summary>
	public const string SinkBubbles = "sounds/battle/sink_bubbles.sound";

	/// <summary>The last gurgle of a sinking ship.</summary>
	public const string SinkGurgle = "sounds/battle/sink_gurgle.sound";

	/// <summary>The whole sinking in one 6.5 s sound, for cinematics Off (no beats).</summary>
	public const string SinkSequence = "sounds/battle/sink_sequence.sound";

	/// <summary>Planes of a fleet order passing.</summary>
	public const string PlaneFlyBy = "sounds/battle/plane_flyby.sound";

	/// <summary>Bombs of an air strike falling.</summary>
	public const string BombFall = "sounds/battle/bomb_fall.sound";

	/// <summary>A torpedo leaving its tube.</summary>
	public const string TorpedoLaunch = "sounds/battle/torpedo_launch.sound";

	/// <summary>A torpedo running past.</summary>
	public const string TorpedoRun = "sounds/battle/torpedo_run.sound";

	/// <summary>An anti-air battery: bursts, and its shells going off in the sky.</summary>
	public const string FlakBarrage = "sounds/battle/flak_barrage.sound";

	/// <summary>A plane that was hit going down.</summary>
	public const string PlaneDive = "sounds/battle/plane_dive.sound";

	/// <summary>A plane striking the sea or an island.</summary>
	public const string PlaneCrash = "sounds/battle/plane_crash.sound";

	/// <summary>A torpedo caught in a net: chains, then a dull blast below.</summary>
	public const string NetCatch = "sounds/battle/net_catch.sound";

	/// <summary>A listening post: three pings with their echoes.</summary>
	public const string ListeningPing = "sounds/battle/listening_ping.sound";

	/// <summary>A frigate's sonar: one hard pulse ringing out.</summary>
	public const string SonarPing = "sounds/battle/sonar_ping.sound";

	/// <summary>The sonar pulse coming back from a ship.</summary>
	public const string SonarEcho = "sounds/battle/sonar_echo.sound";

	/// <summary>A sea mine going off.</summary>
	public const string MineBlast = "sounds/battle/mine_blast.sound";

	/// <summary>An emplacement blown up: blast, collapse, scrap.</summary>
	public const string EmplacementDown = "sounds/battle/emplacement_down.sound";

	/// <summary>A jamming station: static and a warbling carrier over the radio.</summary>
	public const string Jamming = "sounds/battle/jamming.sound";

	/// <summary>A coastal battery answers a broadside: its siren.</summary>
	public const string BatteryAlarm = "sounds/battle/battery_alarm.sound";

	/// <summary>A coastal battery turns its turret to the target.</summary>
	public const string BatteryTraverse = "sounds/battle/battery_traverse.sound";

	/// <summary>The gun of a coastal battery: heavier than any ship's.</summary>
	public const string BatteryFire = "sounds/battle/battery_fire.sound";

	/// <summary>A decoy hulk blown apart: dry timber, a dull blast, water.</summary>
	public const string HulkDown = "sounds/battle/hulk_down.sound";

	/// <summary>A shell into an island: a thud, and earth raining down.</summary>
	public const string GroundHit = "sounds/battle/ground_hit.sound";

	/// <summary>Placement: a ship lifted from the tray or the grid.</summary>
	public const string Pickup = "sounds/ui/pickup.sound";

	/// <summary>Placement: a ship put down.</summary>
	public const string Drop = "sounds/ui/drop.sound";

	/// <summary>Placement: a ship turned.</summary>
	public const string Rotate = "sounds/ui/rotate.sound";

	/// <summary>Placement: rejected (low buzzer).</summary>
	public const string Invalid = "sounds/ui/invalid.sound";

	/// <summary>Ready: engine-order telegraph.</summary>
	public const string ReadyTelegraph = "sounds/ui/ready_telegraph.sound";

	/// <summary>Button press.</summary>
	public const string UiClick = "sounds/ui/button_click.sound";

	/// <summary>Button hover.</summary>
	public const string UiHover = "sounds/ui/button_hover.sound";

	/// <summary>Teleprinter tick when a line is added to the shot log.</summary>
	public const string LogTick = "sounds/ui/log_tick.sound";

	/// <summary>Rejected action.</summary>
	public const string UiDeny = Invalid;

	/// <summary>Own ships: engine and ventilation hum (loop).</summary>
	public const string EngineHum = "sounds/ship/engine_hum.sound";

	/// <summary>Own ships: a hull creak.</summary>
	public const string HullCreak = "sounds/ship/hull_creak.sound";

	/// <summary>Own ships: water lapping on the hull (loop).</summary>
	public const string HullLapping = "sounds/ship/hull_lapping.sound";

	/// <summary>Surf on rocks (Archipelago, loop).</summary>
	public const string SurfRocks = "sounds/island/surf_rocks.sound";

	/// <summary>Reef surf (Atoll, loop).</summary>
	public const string ReefSurf = "sounds/island/reef_surf.sound";

	/// <summary>Gulls near the islands (loop).</summary>
	public const string Gulls = "sounds/island/gulls.sound";

	/// <summary>Lighthouse foghorn (Dawn).</summary>
	public const string Foghorn = "sounds/island/foghorn.sound";

	/// <summary>A buoy's bell ringing in the swell.</summary>
	public const string BuoyBell = "sounds/world/buoy_bell.sound";

	/// <summary>Sea bed of the Calm weather (loop, 32 s).</summary>
	public const string SeaCalm = "sounds/ambience/sea_calm_loop.sound";

	/// <summary>Sea bed of the Clear weather (loop).</summary>
	public const string SeaClear = "sounds/ambience/sea_clear_loop.sound";

	/// <summary>Sea bed of the Overcast weather, with wind (loop).</summary>
	public const string SeaOvercast = "sounds/ambience/sea_overcast_loop.sound";

	/// <summary>Sea bed of the Rain weather, rain hissing on the water (loop).</summary>
	public const string SeaRain = "sounds/ambience/sea_rain_loop.sound";

	/// <summary>Sea bed of the Storm weather: wind, rain and breaking whitecaps (loop).</summary>
	public const string SeaStorm = "sounds/ambience/sea_storm_loop.sound";

	/// <summary>Sting: a wave breaking somewhere around the zones.</summary>
	public const string WaveCrash = "sounds/world/wave_crash.sound";

	/// <summary>Sting: a gust of wind passing over the sea.</summary>
	public const string WindGust = "sounds/world/wind_gust.sound";

	/// <summary>The sea bed of a weather's <c>AmbienceId</c> (<c>sea_calm</c> ... <c>sea_storm</c>); an unknown or empty id gets the Clear bed.</summary>
	public static string SeaBed( string ambienceId ) => ambienceId switch
	{
		"sea_calm" => SeaCalm,
		"sea_overcast" => SeaOvercast,
		"sea_rain" => SeaRain,
		"sea_storm" => SeaStorm,
		_ => SeaClear,
	};
}
