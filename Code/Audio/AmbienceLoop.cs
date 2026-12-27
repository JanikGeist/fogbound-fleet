using Sandbox.Audio;

namespace Schiffe.Presentation;

/// <summary>
/// The sea bed on the World mixer while enabled (menu backdrop and battle scene): one looping bed per weather (audio direction §3.1,
/// <see cref="SoundIds.SeaBed"/> by the weather's <c>AmbienceId</c>; the Clear bed without conditions, as in the menu). When the
/// conditions change, the old bed fades out while the new one fades in over the blend time of the <see cref="ConditionsDirector"/>.
/// The beds already carry the wind and rain of their weather, so there are no separate layers. At most two beds play at once.
/// </summary>
public sealed class AmbienceLoop : Component
{
	private sealed class Bed
	{
		public string Id;
		public SoundHandle Handle;
		public float Level;
	}

	private const float DefaultFade = 6f;

	private readonly List<Bed> _beds = new();
	private float _retry;
	private string _wanted = SoundIds.SeaClear;

	/// <summary>True while a bed plays.</summary>
	public bool IsPlaying => _beds.Any( b => b.Handle.IsValid() && !b.Handle.IsStopped );

	/// <summary>The bed that is fading in or at full level (the one the weather wants), "" before the first.</summary>
	public string CurrentBed => _wanted;

	/// <summary>Number of beds playing right now (2 while crossfading).</summary>
	public int BedsPlaying => _beds.Count( b => b.Handle.IsValid() && !b.Handle.IsStopped );

	/// <summary>The level of a bed 0..1 right now (verification); 0 when it does not play.</summary>
	public float LevelOf( string id ) => _beds.FirstOrDefault( b => b.Id == id )?.Level ?? 0f;

	/// <summary>The beds' mixer, for verification.</summary>
	public Mixer Mixer => _beds.Select( b => b.Handle ).FirstOrDefault( h => h.IsValid() )?.TargetMixer;

	/// <summary>Number of beds started (verification).</summary>
	public int Starts { get; private set; }

	protected override void OnEnabled()
	{
		AudioMixers.Ensure();
	}

	protected override void OnUpdate()
	{
		var conditions = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		_wanted = SoundIds.SeaBed( conditions?.AmbienceId );
		var fade = Math.Max( 0.5f, conditions?.BlendSeconds ?? DefaultFade );
		_retry -= Time.Delta;

		if ( _beds.All( b => b.Id != _wanted ) && _retry <= 0f )
		{
			Start( _wanted );
		}

		var step = Time.Delta / fade;
		foreach ( var bed in _beds.ToArray() )
		{
			var target = bed.Id == _wanted ? 1f : 0f;
			bed.Level = bed.Level < target ? Math.Min( target, bed.Level + step ) : Math.Max( target, bed.Level - step );
			var alive = bed.Handle.IsValid() && !bed.Handle.IsStopped;
			if ( alive )
			{
				bed.Handle.Volume = bed.Level;
			}

			if ( !alive || (target == 0f && bed.Level <= 0f) )
			{
				if ( bed.Handle.IsValid() )
				{
					bed.Handle.Stop( 0.1f );
				}

				_beds.Remove( bed );
			}
		}
	}

	private void Start( string id )
	{
		var handle = Sound.Play( id );
		if ( !handle.IsValid() )
		{
			_retry = 2f; // no voice (missing sound, budget): don't retry every frame
			return;
		}

		handle.TargetMixer = AudioMixers.World;
		handle.DistanceAttenuation = false;
		var first = _beds.Count == 0;
		handle.Volume = first ? 1f : 0f; // the first bed (menu, match start) plays at once, a change fades in
		_beds.Add( new Bed { Id = id, Handle = handle, Level = first ? 1f : 0f } );
		Starts++;
	}

	protected override void OnDisabled()
	{
		foreach ( var bed in _beds )
		{
			if ( bed.Handle.IsValid() )
			{
				bed.Handle.Stop( 0.5f );
			}
		}

		_beds.Clear();
	}
}
