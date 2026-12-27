using Schiffe.Data;

namespace Schiffe.Presentation;

/// <summary>
/// The quiet world layers on the World mixer (audio direction §3.1, sound list §3): the player's own ships (engine and ventilation hum,
/// water lapping on the hull, now and then a hull creak), the islands of the map (surf on rocks or on the reef, gulls, a faint lighthouse
/// foghorn at dawn) and the bells of the buoys. Everything is a loop or a rare one-shot with loudness by role, never by distance, like the
/// battle sounds. The weather ambience is <see cref="AmbienceLoop"/>, not this.
/// <para>
/// Fairness rule (audio direction §2.6): only ships of the player's own fleet make sound. Hidden enemy ships have no <see cref="ShipView"/>,
/// and the fleet layer reads <see cref="BattlefieldView.OwnShips"/> only.
/// </para>
/// </summary>
public sealed class WorldBeds : Component
{
	private const float CheckEvery = 0.5f;

	private SoundHandle _hum;
	private SoundHandle _lapping;
	private SoundHandle _surf;
	private SoundHandle _gulls;
	private string _islandKey = "";
	private float _check;
	private float _creakIn = 6f;
	private float _buoyIn = 5f;
	private float _foghornIn = 12f;

	/// <summary>True while the own-fleet hum plays.</summary>
	public bool FleetBedPlaying => _hum.IsValid() && !_hum.IsStopped;

	/// <summary>True while the island layers play.</summary>
	public bool IslandBedPlaying => _surf.IsValid() && !_surf.IsStopped;

	/// <summary>The island layers' key (style and landmark), empty without islands.</summary>
	public string IslandKey => _islandKey;

	protected override void OnDisabled()
	{
		foreach ( var h in new[] { _hum, _lapping, _surf, _gulls } )
		{
			if ( h.IsValid() )
			{
				h.Stop( 0.2f );
			}
		}

		_hum = _lapping = _surf = _gulls = default;
		_islandKey = "";
	}

	protected override void OnUpdate()
	{
		var audio = BattleAudio.Current;
		if ( audio is null )
		{
			return;
		}

		_check -= Time.Delta;
		if ( _check <= 0f )
		{
			_check = CheckEvery;
			UpdateFleetBed( audio );
			UpdateIslandBed( audio );
		}

		UpdateOneShots( audio );
	}

	// Own ships afloat: one hum and one lapping loop for the whole fleet (a loop per ship would eat the voice budget), at the own zone.
	private void UpdateFleetBed( BattleAudio audio )
	{
		var view = Scene.GetAllComponents<BattlefieldView>().FirstOrDefault();
		var afloat = view?.OwnShips.Count( s => s.IsValid() && !s.IsSunk ) ?? 0;
		var at = view?.OwnZone?.WorldPosition ?? Vector3.Zero;
		Loop( audio, ref _hum, afloat > 0, "own hum", SoundIds.EngineHum, at, 1f );
		Loop( audio, ref _lapping, afloat > 0, "own lapping", SoundIds.HullLapping, at, 1f );
	}

	// The islands are fixed per map: rocks surf (Archipelago) or reef surf (Atoll), and gulls over both.
	private void UpdateIslandBed( BattleAudio audio )
	{
		var fields = Scene.GetAllComponents<IslandField>().Where( f => f.LandCells > 0 ).ToList();
		var key = fields.Count == 0 ? "" : $"{fields[0].Style}{(fields.Any( f => f.HasLandmark ) ? "+lighthouse" : "")}";
		if ( key != _islandKey )
		{
			StopLoop( ref _surf );
			StopLoop( ref _gulls );
			_islandKey = key;
		}

		var on = fields.Count > 0;
		var at = on ? fields.Aggregate( Vector3.Zero, ( sum, f ) => sum + f.WorldPosition ) / fields.Count : Vector3.Zero;
		var surf = on && fields[0].Style == IslandStyle.Reef ? SoundIds.ReefSurf : SoundIds.SurfRocks;
		Loop( audio, ref _surf, on, "island surf", surf, at, 1f );
		Loop( audio, ref _gulls, on, "island gulls", SoundIds.Gulls, at, 1f );
	}

	private void UpdateOneShots( BattleAudio audio )
	{
		_creakIn -= Time.Delta;
		_buoyIn -= Time.Delta;
		_foghornIn -= Time.Delta;

		if ( _creakIn <= 0f )
		{
			_creakIn = Sandbox.Game.Random.Float( 8f, 18f );
			var ships = Scene.GetAllComponents<BattlefieldView>().FirstOrDefault()?.OwnShips.Where( s => s.IsValid() && !s.IsSunk ).ToList();
			if ( ships is { Count: > 0 } )
			{
				audio.Play( "own creak", SoundIds.HullCreak, ships[Sandbox.Game.Random.Int( 0, ships.Count - 1 )].WorldPosition, AudioMixers.World, 1f );
			}
		}

		if ( _buoyIn <= 0f )
		{
			_buoyIn = Sandbox.Game.Random.Float( 6f, 12f );
			var buoys = Scene.GetAllComponents<BuoyMarker>().ToList();
			if ( buoys.Count > 0 )
			{
				// Gently in calm weather, louder when the wind is up.
				var wind = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault()?.WindSpeed ?? 0f;
				audio.Play( "buoy bell", SoundIds.BuoyBell, buoys[Sandbox.Game.Random.Int( 0, buoys.Count - 1 )].WorldPosition, AudioMixers.World, MathX.Clamp( 0.6f + (wind / 25f), 0.6f, 1f ) );
			}
		}

		if ( _foghornIn <= 0f )
		{
			_foghornIn = Sandbox.Game.Random.Float( 25f, 45f );
			var lighthouse = Scene.GetAllComponents<IslandField>().FirstOrDefault( f => f.HasLandmark );
			var time = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault()?.TimeOfDay?.Id;
			if ( lighthouse is not null && IsFoggyHour( time ) )
			{
				audio.Play( "foghorn", SoundIds.Foghorn, lighthouse.WorldPosition, AudioMixers.World, 1f );
			}
		}
	}

	/// <summary>True at the times of day the lighthouse sounds its foghorn: dawn and the golden hour (the time of day with the low sun).</summary>
	public static bool IsFoggyHour( string timeOfDayId ) => timeOfDayId is "dawn" or "golden_hour";

	private static void Loop( BattleAudio audio, ref SoundHandle handle, bool wanted, string role, string id, Vector3 at, float volume )
	{
		var playing = handle.IsValid() && !handle.IsStopped;
		if ( wanted && !playing )
		{
			handle = audio.Play( role, id, at, AudioMixers.World, volume );
		}
		else if ( !wanted && playing )
		{
			handle.Stop( 1f );
			handle = default;
		}
		else if ( playing )
		{
			handle.Position = at;
		}
	}

	private static void StopLoop( ref SoundHandle handle )
	{
		if ( handle.IsValid() )
		{
			handle.Stop( 1f );
		}

		handle = default;
	}
}
