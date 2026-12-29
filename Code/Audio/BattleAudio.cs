using Schiffe.Core.Settings;
using Sandbox.Audio;
using Schiffe.Core.Fleets;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>One sound the battle audio started (kept for verification and the debug overlay).</summary>
/// <param name="Time">Scene time it was started at.</param>
/// <param name="Role">Beat name: fire, flight, miss, hit, sunk, groan, steam, gurgle.</param>
/// <param name="Sound">Sound event id.</param>
/// <param name="Mixer">Name of the target mixer.</param>
/// <param name="Played">False if the engine returned no voice for it.</param>
/// <param name="Volume">The volume it was started with (loudness by role, audio direction §2.4).</param>
public readonly record struct AudioLogEntry( float Time, string Role, string Sound, string Mixer, bool Played, float Volume = 1f );

/// <summary>
/// Plays the beats of a shot (fire → flight → impact → result, audio direction §3.2) with the final sounds on the
/// <see cref="AudioMixers.Battle"/> mixer: the gun voice follows the firing ship's class, the shell rush is timed to the flight,
/// and a sinking plays its beats (or the whole sequence with cinematics Off). The <see cref="ShotSequence"/> calls it at the matching step, so sound follows the
/// visuals and the cinematics setting: Off plays the result only, Short and Full all beats.
/// <para>
/// <b>Loudness by role, not distance</b> (audio direction §2.4): the listener sits at the tactical camera, high above both zones.
/// Every sound is placed at its true spot for direction, with distance attenuation off, and gets its volume from
/// <see cref="ShotMix"/> by role (own fire, the enemy's muzzle far behind its fog, the incoming shell, the results). Callouts and
/// results duck the World mixer briefly; persistent fires are looped by <see cref="FireLoops"/>, the six nearest to the camera.
/// </para>
/// <para>
/// Fairness rule (audio direction §2.6): sounds are placed at the muzzle point of a zone or at the targeted cell, both public.
/// The enemy's gun voice is always the neutral medium one, so its ship class is not given away. Ship hum, creaks and lapping
/// (<see cref="WorldBeds"/>) belong to the player's own ships only.
/// </para>
/// </summary>
public sealed class BattleAudio : Component
{
	private const int HistoryLimit = 64;

	private readonly List<AudioLogEntry> _history = new();
	private readonly List<FlightVoice> _flights = new();
	private readonly List<(float At, Action Do)> _later = new();
	private readonly List<FireMarker> _fires = new();
	private readonly Dictionary<FireMarker, (SoundHandle Handle, bool Large)> _loops = new();
	private float _now;
	private float _loopCheck;
	private float _duckUntil;
	private float _duck = 1f;

	private sealed class FlightVoice
	{
		public SoundHandle Handle;
		public Vector3 From;
		public Vector3 To;
		public float Duration;
		public float Age;
		public ShotRole Role;
	}

	/// <summary>The loop events a fire marker sounds: large for a cluster of burning cells, small for a lone one.</summary>
	public static string FireLoopId( bool large ) => large ? SoundIds.FireLoopLarge : SoundIds.FireLoopSmall;

	/// <summary>The muzzle blast event of a gun voice.</summary>
	public static string FireId( GunSize gun ) => gun switch
	{
		GunSize.Small => SoundIds.FireSmall,
		GunSize.Large => SoundIds.FireLarge,
		GunSize.AntiAir => SoundIds.FireAa,
		_ => SoundIds.FireMedium,
	};

	/// <summary>The audio of the running scene, or null (no battle scene).</summary>
	public static BattleAudio Current { get; private set; }

	/// <summary>The most recent sounds started, oldest first (at most 64).</summary>
	public IReadOnlyList<AudioLogEntry> History => _history;

	/// <summary>Number of sounds started since the scene began.</summary>
	public int TotalPlayed { get; private set; }

	private System.IDisposable _musicDuck;
	private float _musicUntil;

	/// <summary>Fire loops audible right now (at most <see cref="ShotMix.MaxFireLoops"/>).</summary>
	public int FireLoopCount => _loops.Count;

	/// <summary>The World mixer's duck factor right now (1 = not ducked).</summary>
	public float WorldDuck => _duck;

	/// <summary>Write each sound to the console (verification).</summary>
	[Property] public bool LogEvents { get; set; }

	/// <summary>
	/// Muzzle blast at <paramref name="from"/>, by the gun of the firing ship (<paramref name="shipClass"/> is the model class key, null for
	/// the enemy's hidden ships: they get the neutral medium voice). The enemy's muzzle is soft: it sits behind its fog.
	/// A shell of an <paramref name="order"/> isn't called out. A coastal <paramref name="battery"/> has a gun of its own; the enemy's has shown itself.
	/// </summary>
	public void Fire( Vector3 from, CinematicsMode mode, ShotRole role = ShotRole.Outgoing, string shipClass = null, bool order = false, bool battery = false )
	{
		if ( mode != CinematicsMode.Off )
		{
			var gun = ShotMix.GunFor( role == ShotRole.Outgoing ? shipClass : null );
			Play( battery ? "fire battery" : $"fire {gun}", battery ? SoundIds.BatteryFire : FireId( gun ), from, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Fire ) );
			if ( role == ShotRole.Incoming )
			{
				if ( !order )
				{
					RadioCallouts.Current?.Say( CalloutKind.Incoming, role );
				}

				CaptionBus.Show( CaptionKind.IncomingShell );
			}
		}
	}

	/// <summary>
	/// Starts the shell rush from <paramref name="from"/> to <paramref name="to"/>; pitch rises as it arrives, lower and louder for an
	/// incoming shell. The take starts part-way in when the flight is shorter than the file, so its end lands with the impact
	/// (<see cref="ShotMix.RushSeek"/>).
	/// </summary>
	public void StartFlight( Vector3 from, Vector3 to, float duration, CinematicsMode mode, ShotRole role = ShotRole.Outgoing )
	{
		if ( mode == CinematicsMode.Off || duration <= 0f )
		{
			return;
		}

		var id = role == ShotRole.Incoming ? SoundIds.ShellRushIncoming : SoundIds.ShellRush;
		var handle = Play( "flight", id, from, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Flight ) );
		if ( handle.IsValid() )
		{
			handle.Pitch = ShotMix.FlightPitch( role, 0f );
			var seek = ShotMix.RushSeek( role, duration );
			if ( seek > 0f )
			{
				handle.Time = seek;
			}

			_flights.Add( new FlightVoice { Handle = handle, From = from, To = to, Duration = duration, Role = role } );
		}
	}

	/// <summary>
	/// The impact and result of a shot at <paramref name="at"/>: the water thump for a miss, the crunch for a hit, a hit then the sinking
	/// beats for a sinking (the whole sequence sound when cinematics are Off). Then the radio callout.
	/// A shell on an island (<paramref name="land"/>) throws up earth instead of water; a destroyed emplacement collapses.
	/// During an <paramref name="order"/> only a sinking is called out.
	/// </summary>
	public void Result( Vector3 at, ShotOutcome outcome, CinematicsMode mode, ShotRole role = ShotRole.Outgoing, ShipClassId? sunkClass = null, bool land = false, bool order = false )
	{
		StopFlights();
		Duck( 0.55f, 0.5f );
		switch ( outcome )
		{
			case ShotOutcome.Miss:
				Play( land ? "ground" : "miss", land ? SoundIds.GroundHit : SoundIds.Miss, at, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Miss ) );
				break;
			case ShotOutcome.Destroyed:
				Play( "emplacement", land ? SoundIds.EmplacementDown : SoundIds.HulkDown, at, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Hit ) );
				if ( !land )
				{
					CaptionBus.Show( CaptionKind.DecoyHulk );
				}

				break;
			case ShotOutcome.Mine:
				Play( "mine", SoundIds.MineBlast, at, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Hit ) );
				CaptionBus.Show( CaptionKind.Mine );
				break;
			case ShotOutcome.Hit:
				Play( "hit", SoundIds.Hit, at, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Hit ) );
				break;
			case ShotOutcome.Sunk:
				// With cinematics the beats of the sinking follow (PlaySinkBeat); without them one sound carries the whole sinking.
				if ( mode == CinematicsMode.Off )
				{
					Play( "sunk", SoundIds.SinkSequence, at, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Sunk ) );
				}
				else
				{
					Play( "hit", SoundIds.Hit, at, AudioMixers.Battle, ShotMix.Volume( role, ShotBeat.Hit ) );
				}

				break;
		}

		if ( outcome == ShotOutcome.Sunk )
		{
			CaptionBus.Show( CaptionKind.ShipSunk );
		}
		else if ( outcome == ShotOutcome.Hit && role == ShotRole.Incoming )
		{
			CaptionBus.Show( CaptionKind.HitOnOwnShip );
		}

		if ( outcome is ShotOutcome.Destroyed or ShotOutcome.Mine )
		{
			return; // no callout: "hit" would mean a ship
		}

		if ( order && outcome != ShotOutcome.Sunk )
		{
			return;
		}

		RadioCallouts.Current?.Say( outcome switch
		{
			ShotOutcome.Miss => CalloutKind.Miss,
			ShotOutcome.Hit => CalloutKind.Hit,
			_ => CalloutKind.Sunk,
		}, role, sunkClass );
	}

	/// <summary>A beat inside a sinking (the same list the visuals follow): secondary explosions, a groan with air boiling up, steam, the last gurgle.</summary>
	public void PlaySinkBeat( Vector3 at, SinkBeat beat, ShotRole role )
	{
		DuckMusic( 2f );
		var v = ShotMix.Volume( role, ShotBeat.Sunk );
		switch ( beat )
		{
			case SinkBeat.Secondary:
				Play( "sink explosion", SoundIds.SinkExplosion, at, AudioMixers.Battle, v * 0.9f );
				break;
			case SinkBeat.Groan:
				Play( "groan", SoundIds.SinkGroan, at, AudioMixers.Battle, v * 0.9f );
				Play( "bubbles", SoundIds.SinkBubbles, at, AudioMixers.Battle, v * 0.6f );
				break;
			case SinkBeat.Steam:
				Play( "steam", SoundIds.SinkSteam, at, AudioMixers.Battle, v * 0.8f );
				break;
			case SinkBeat.Gurgle:
				Play( "gurgle", SoundIds.SinkGurgle, at, AudioMixers.Battle, v * 0.8f );
				break;
		}
	}

	/// <summary>Lowers the World mixer to <paramref name="to"/> for <paramref name="seconds"/> (audio direction §4: callouts and impacts duck the ambience).</summary>
	public void Duck( float to, float seconds )
	{
		_duck = MathF.Min( _duck, to );
		_duckUntil = MathF.Max( _duckUntil, _now + seconds );
	}

	/// <summary>Turns the music down for <paramref name="seconds"/>: under a callout or a sinking.</summary>
	public void DuckMusic( float seconds )
	{
		_musicUntil = MathF.Max( _musicUntil, _now + seconds );
		_musicDuck ??= Sandbox.Game.Music.Duck( 0.55f, 0.5f );
	}

	private void EndMusicDuck()
	{
		_musicDuck?.Dispose();
		_musicDuck = null;
	}

	internal void Track( FireMarker fire ) => _fires.Add( fire );

	internal void Untrack( FireMarker fire )
	{
		_fires.Remove( fire );
		if ( _loops.Remove( fire, out var l ) && l.Handle.IsValid() )
		{
			l.Handle.Stop( 0.3f );
		}
	}

	protected override void OnEnabled()
	{
		Current = this;
		AudioMixers.Ensure();
		Components.GetOrCreate<AmbienceLoop>();
		Components.GetOrCreate<RadioCallouts>();
		Components.GetOrCreate<WorldBeds>();
		Components.GetOrCreate<WeatherStings>();
	}

	protected override void OnDisabled()
	{
		if ( Current == this )
		{
			Current = null;
		}

		EndMusicDuck();
		StopFlights();
		foreach ( var (h, _) in _loops.Values )
		{
			if ( h.IsValid() )
			{
				h.Stop( 0.1f );
			}
		}

		_loops.Clear();
		_fires.Clear();
		if ( AudioMixers.World is not null )
		{
			AudioMixers.World.Volume = 1f;
		}
	}

	protected override void OnUpdate()
	{
		_now += Time.Delta;
		if ( _now >= _musicUntil )
		{
			EndMusicDuck();
		}


		// The listener is the tactical camera (audio direction §8): sounds are placed in the world for direction, and the
		// camera is the ear. The engine follows the scene camera; the spike pins it so a missing listener is visible in the log.
		if ( Scene.Camera is { } cam && Sound.Listener.Position != cam.WorldPosition )
		{
			Sound.Listener = cam.WorldTransform;
		}

		for ( var i = _later.Count - 1; i >= 0; i-- )
		{
			if ( _later[i].At <= _now )
			{
				var action = _later[i].Do;
				_later.RemoveAt( i );
				action();
			}
		}

		for ( var i = _flights.Count - 1; i >= 0; i-- )
		{
			var f = _flights[i];
			f.Age += Time.Delta;
			var t = MathF.Min( 1f, f.Age / f.Duration );
			if ( !f.Handle.IsValid() || f.Handle.IsStopped || t >= 1f )
			{
				_flights.RemoveAt( i );
				continue;
			}

			f.Handle.Position = Vector3.Lerp( f.From, f.To, t );
			f.Handle.Pitch = ShotMix.FlightPitch( f.Role, t );
		}

		UpdateDuck();
		_loopCheck -= Time.Delta;
		if ( _loopCheck <= 0f )
		{
			_loopCheck = 0.4f;
			UpdateFireLoops();
		}
	}

	private void UpdateDuck()
	{
		if ( AudioMixers.World is null )
		{
			return;
		}

		var target = _now < _duckUntil ? _duck : 1f;
		if ( target >= 1f && _duck >= 1f )
		{
			return;
		}

		_duck = _duck.LerpTo( target, 1f - MathF.Exp( -Time.Delta * (target < _duck ? 30f : 4f) ) );
		if ( target >= 1f && _duck > 0.995f )
		{
			_duck = 1f;
		}

		AudioMixers.World.Volume = _duck;
	}

	// At most six fire loops are audible, the nearest to the camera first (audio direction §4); the rest are silent. A fire next to two
	// or more other burning cells sounds the large loop, a lone one the small loop; a loop is swapped when its neighbourhood changes.
	private void UpdateFireLoops()
	{
		var pos = Scene.Camera?.WorldPosition ?? Vector3.Zero;
		var live = _fires.Where( f => f.IsValid() && f.Detail == FireDetail.Full ).ToList();
		var chosen = ShotMix.Nearest( live.Select( f => Vector3.DistanceBetween( f.WorldPosition, pos ) ).ToList(), ShotMix.MaxFireLoops )
			.Select( i => live[i] ).ToHashSet();
		foreach ( var f in _loops.Keys.Where( f => !chosen.Contains( f ) ).ToList() )
		{
			StopLoop( f, 0.5f );
		}

		foreach ( var f in chosen )
		{
			var large = ShotMix.IsFireCluster( live.Count( o => o != f && Vector3.DistanceBetween( o.WorldPosition, f.WorldPosition ) < ClusterRadius ) );
			if ( _loops.TryGetValue( f, out var current ) )
			{
				if ( current.Large == large )
				{
					continue;
				}

				StopLoop( f, 0.8f );
			}

			var h = Play( large ? "fire loop large" : "fire loop small", FireLoopId( large ), f.WorldPosition, AudioMixers.World, 1f );
			if ( h.IsValid() )
			{
				h.Parent = f.GameObject;
				_loops[f] = (h, large);
			}
		}
	}

	// Cells are 1600 units wide: neighbours, diagonals and the cell after next count as one burning cluster.
	private const float ClusterRadius = 3300f;

	private void StopLoop( FireMarker f, float fade )
	{
		if ( _loops.Remove( f, out var l ) && l.Handle.IsValid() )
		{
			l.Handle.Stop( fade );
		}
	}

	private void StopFlights()
	{
		foreach ( var f in _flights )
		{
			if ( f.Handle.IsValid() )
			{
				f.Handle.Stop( 0.05f );
			}
		}

		_flights.Clear();
	}

	internal void OrderCue( string id, Vector3 at, ShotRole role, ShotBeat beat = ShotBeat.Fire ) => Play( "order", id, at, AudioMixers.Battle, ShotMix.Volume( role, beat ) );

	internal SoundHandle Play( string role, string id, Vector3 at, Mixer mixer, float volume )
	{
		var handle = Sound.Play( id, at );
		var played = handle.IsValid();
		if ( played )
		{
			handle.TargetMixer = mixer;
			handle.Volume = volume;
			handle.DistanceAttenuation = false; // loudness by role, not by distance to the camera
		}

		TotalPlayed++;
		_history.Add( new AudioLogEntry( _now, role, id, mixer?.Name, played, volume ) );
		if ( _history.Count > HistoryLimit )
		{
			_history.RemoveAt( 0 );
		}

		if ( LogEvents )
		{
			Log.Info( $"[audio] {role}: {id} -> {mixer?.Name} vol {volume:0.##} ({(played ? "playing" : "NO VOICE")})" );
		}

		return handle;
	}
}
