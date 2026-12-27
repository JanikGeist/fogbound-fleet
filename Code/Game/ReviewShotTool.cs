using System.Threading.Tasks;
using Editor.Mcp;
using Schiffe.Core.Ai;
using Schiffe.Core.Match;
using Schiffe.Core.Settings;
using Schiffe.Presentation;

namespace Schiffe.Game;

/// <summary>
/// Project MCP tool for the readability review (M3 exit, <c>tools/review-renders.sh</c>): sets up a seeded mid-battle frame
/// deterministically, so the same arguments always give the same picture.
/// </summary>
[McpToolset( "schiffe_review", "Fogbound Fleet readability review: deterministic mid-battle frames" )]
public static class ReviewShotTool
{
	private static BattlefieldLayout? _layoutBefore;
	private static FogDensity? _fogBefore;
	private static bool? _contrastBefore;
	private static GraphicsQuality? _qualityBefore;
	private static ColourBlindPalette? _paletteBefore;
	private static MatchDirector _paused;

	/// <summary>
	/// Plays a seeded AI-vs-AI match (cinematics off, fast) in the running battle scene until the player has shot
	/// <paramref name="minShots"/> times and sunk at least one ship, lets the presentation settle, frames the camera and
	/// freezes time, so a screenshot can be taken. Settings (layout, fog, high contrast, palette) are overridden in memory, never saved.
	/// Call <c>review_restore</c> afterwards. Requires play mode in scenes/hunting ships in the fog.scene.
	/// </summary>
	/// <param name="map">Map id (open_sea, archipelago, atoll).</param>
	/// <param name="timeOfDay">Time-of-day id (midday, golden_hour).</param>
	/// <param name="weather">Weather id (clear, overcast, rain, storm).</param>
	/// <param name="layout">SideBySide or Stacked.</param>
	/// <param name="fog">Full, Light or Off-equivalent (None is not a setting: use Light/Full).</param>
	/// <param name="highContrast">High-contrast grid.</param>
	/// <param name="view">Camera: Enemy, Own or Overview.</param>
	/// <param name="quality">Graphics quality (Low, Medium, High).</param>
	/// <param name="seed">Match seed.</param>
	/// <param name="minShots">Minimum number of player shots before the frame is taken.</param>
	/// <param name="palette">Colour-blind palette (Off, Protanopia, Deuteranopia, Tritanopia).</param>
	[McpTool( "review_scene" )]
	public static async Task<object> ReviewScene( string map = "open_sea", string timeOfDay = "midday", string weather = "clear",
		string layout = "SideBySide", string fog = "Full", bool highContrast = false, string view = "Enemy", int seed = 7, int minShots = 36, string quality = "Medium", string palette = "Off" )
	{
		var scene = Sandbox.Game.ActiveScene;
		if ( !Sandbox.Game.IsPlaying || scene is null )
		{
			throw new Exception( "Not in play mode. Open scenes/hunting ships in the fog.scene and call play_start first." );
		}

		var director = (_paused.IsValid() && _paused.Scene == scene ? _paused : null) ?? scene.GetAllComponents<MatchDirector>().FirstOrDefault()
			?? throw new Exception( "No MatchDirector in the running scene." );
		var s = SettingsStore.Current;
		_layoutBefore ??= s.BattlefieldLayout;
		_fogBefore ??= s.FogDensity;
		_contrastBefore ??= s.HighContrastGrid;
		_qualityBefore ??= s.GraphicsQuality;
		_paletteBefore ??= s.ColourBlindPalette;
		s.ColourBlindPalette = Enum.Parse<ColourBlindPalette>( palette, true );
		s.GraphicsQuality = Enum.Parse<GraphicsQuality>( quality, true );
		s.BattlefieldLayout = Enum.Parse<BattlefieldLayout>( layout, true );
		s.FogDensity = Enum.Parse<FogDensity>( fog, true );
		s.HighContrastGrid = highContrast;

		var setup = new MatchSetup
		{
			RuleSetId = "classic",
			MapId = map,
			Difficulty = AiDifficulty.Normal,
			AutoPlayHuman = AiDifficulty.Normal,
			Seed = (ulong)Math.Max( 0, seed ),
			Cinematics = CinematicsMode.Off,
			Conditions = new MatchConditions { TimeOfDayId = timeOfDay, WeatherId = weather },
		};
		setup.Resolve( director.ContentSource );
		scene.TimeScale = 1f;
		if ( director.Enabled == false ) director.Enabled = true;
		director.StartMatch( setup );
		scene.TimeScale = 8f;
		var waited = 0f;
		while ( waited < 120f )
		{
			await GameTask.DelayRealtimeSeconds( 0.1f );
			waited += 0.1f;
			var session = director.Session;
			if ( session is null || session.Phase == MatchPhase.Finished )
			{
				break;
			}

			if ( session.Phase == MatchPhase.Battle && session.ShotsBy( MatchSession.HumanSeat ) >= minShots
				&& session.RevealedTo( MatchSession.HumanSeat ).Count > 0 && director.Presentation.IsIdle )
			{
				break;
			}
		}

		await GameTask.MainThread();
		scene.TimeScale = 1f;
		director.Enabled = false; // freeze the match (no more shots, no camera switching); the view keeps running
		_paused = director;
		await GameTask.DelayRealtimeSeconds( 2.2f ); // fog finishes dissolving, ships settle
		var rig = director.CameraRig;
		if ( rig is not null )
		{
			rig.Preset = Enum.Parse<CameraPreset>( view == "Enemy" ? "EnemyZone" : view == "Own" ? "OwnZone" : "Overview", true );
			rig.Snap();
		}

		director.Battlefield.ApplySettings();
		await GameTask.DelayRealtimeSeconds( 1.0f );
		var sess = director.Session;
		return new
		{
			sess.Phase,
			PlayerShots = sess.ShotsBy( MatchSession.HumanSeat ),
			Sunk = sess.RevealedTo( MatchSession.HumanSeat ).Count,
			director.Battlefield.FireCount,
			Layout = director.Battlefield.Layout.ToString(),
		};
	}

	/// <summary>Restores the settings that <c>review_scene</c> overrode and returns time to normal.</summary>
	[McpTool( "review_restore" )]
	public static object ReviewRestore()
	{
		var s = SettingsStore.Current;
		if ( _layoutBefore is { } l ) s.BattlefieldLayout = l;
		if ( _fogBefore is { } f ) s.FogDensity = f;
		if ( _contrastBefore is { } c ) s.HighContrastGrid = c;
		if ( _qualityBefore is { } q ) s.GraphicsQuality = q;
		if ( _paletteBefore is { } p ) s.ColourBlindPalette = p;
		_paletteBefore = null;
		_qualityBefore = null;
		_layoutBefore = null;
		_fogBefore = null;
		_contrastBefore = null;
		if ( _paused.IsValid() )
		{
			_paused.Enabled = true;
		}

		_paused = null;
		if ( Sandbox.Game.ActiveScene is { } scene )
		{
			scene.TimeScale = 1f;
		}

		return "restored";
	}
}
