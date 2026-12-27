using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// Where a victory effect plays: the winner's ships still afloat, the middle and the size of the water around them, and the object everything
/// is created under. The same effect runs after a match and in the menu's preview.
/// </summary>
/// <param name="Root">Parent of everything the effect creates.</param>
/// <param name="Ships">The winner's ships afloat; can be empty (a win by surrender or disconnect leaves them all).</param>
/// <param name="Centre">Middle of the winner's water at sea level.</param>
/// <param name="Radius">Half the width of that water, in units.</param>
/// <param name="Fog">The sea fog over that water, or null: lights glow in it.</param>
public sealed record VictoryStage( GameObject Root, IReadOnlyList<ShipView> Ships, Vector3 Centre, float Radius, SeaFog Fog = null );

/// <summary>
/// One playing victory effect. It removes its own objects when it is over or destroyed: everything it makes is a child of its own object.
/// An effect plans its run in <see cref="Begin"/> with <see cref="At"/> and moves things in <see cref="Tick"/>. All sizes are for a
/// battlefield zone and go through <see cref="Scale"/>, so the preview over a single ship is the same picture, only smaller.
/// </summary>
public abstract class VictoryEffect : Component
{
	private readonly List<(float At, Action Do)> _plan = new();
	private ConditionsDirector _conditions;
	private BattlefieldView _view;

	/// <summary>Where it plays.</summary>
	public VictoryStage Stage { get; set; }

	/// <summary>How long one run takes, in seconds.</summary>
	public abstract float Seconds { get; }

	/// <summary>Seconds the last smoke and sparks get to fade after <see cref="Seconds"/>.</summary>
	protected virtual float Tail => 2.5f;

	/// <summary>Seconds since it started.</summary>
	public float Age { get; private set; }

	/// <summary>Factor on every size and speed: 1 on a 10 × 10 battlefield zone.</summary>
	protected float Scale => Stage.Radius / 8000f;

	/// <summary>
	/// Factor on things that belong to a ship (gun smoke, boats, birds): the ship on show in the preview is a real one, so they shrink much less
	/// than <see cref="Scale"/>. 1 on a battlefield, where they are a little larger than life to read from the tactical camera.
	/// </summary>
	protected float ShipScale => MathX.Remap( Stage.Radius, 3000f, 8000f, 0.6f, 1f );

	/// <summary>True with <i>Reduce motion</i>: no flicker, slower sweeps.</summary>
	protected static bool Calm => SettingsStore.Current.ReduceMotion;

	/// <summary>How bright the scene is, 0 (black) to 1 (clear midday).</summary>
	protected float Daylight => _conditions?.Daylight ?? 1f;

	/// <summary>The way the wind blows, level, and how hard: 0 calm to 1 gale.</summary>
	protected (Vector3 Way, float Strength) Wind
	{
		get
		{
			var heading = (_conditions?.WindDirection ?? 30f).DegreeToRadian();
			return (new Vector3( MathF.Cos( heading ), MathF.Sin( heading ), 0f ), Math.Clamp( (_conditions?.WindSpeed ?? 6f) / 18f, 0.05f, 1f ));
		}
	}

	/// <summary>1 while it runs, falling to 0 over the last <paramref name="seconds"/> of <see cref="Seconds"/>.</summary>
	protected float FadeOut( float seconds = 1f ) => Math.Clamp( (Seconds - Age) / seconds, 0f, 1f );

	/// <summary>Does something once, that many seconds into the run.</summary>
	protected void At( float seconds, Action what ) => _plan.Add( (seconds, what) );

	/// <summary>Plans the run.</summary>
	protected abstract void Begin();

	/// <summary>Runs every frame.</summary>
	protected virtual void Tick() { }

	/// <summary>
	/// A point on the deck of the winner's ships, going round the fleet with <paramref name="index"/>; without ships a point on the water
	/// around the middle.
	/// </summary>
	protected Vector3 DeckPoint( int index )
	{
		if ( Ship( index ) is { } ship )
		{
			return ship.WorldPosition + (Vector3.Up * 260f);
		}

		var angle = index * 2.4f; // golden angle: never two next to each other
		return Stage.Centre + (new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0f ) * (Stage.Radius * (0.3f + (0.15f * (index % 3)))));
	}

	/// <summary>One of the winner's ships, going round the fleet with <paramref name="index"/>, or null if none is left to show.</summary>
	protected ShipView Ship( int index )
	{
		var count = Stage.Ships.Count;
		return count > 0 && Stage.Ships[index % count] is { } ship && ship.IsValid() ? ship : null;
	}

	/// <summary>True where nothing lies within <paramref name="room"/> units: no ship, wreck or island of the battlefield.</summary>
	protected bool IsOpenWater( Vector3 at, float room )
	{
		var ships = _view.IsValid() ? _view.OwnShips.Concat( _view.EnemyShips ) : Stage.Ships;
		foreach ( var ship in ships )
		{
			if ( !ship.IsValid() )
			{
				continue;
			}

			var bow = ship.WorldRotation.Forward.WithZ( 0f ) * (ship.Float.Length * 0.5f);
			var off = (at - ship.WorldPosition).WithZ( 0f );
			var along = Math.Clamp( Vector3.Dot( off, bow ) / bow.LengthSquared, -1f, 1f );
			if ( (off - (bow * along)).Length < room + (ship.Float.Beam * 0.5f) )
			{
				return false;
			}
		}

		return !_view.IsValid() || !(_view.IsLandAt( at ) || _view.IsLandAt( at + (Vector3.Forward * room) ) || _view.IsLandAt( at - (Vector3.Forward * room) )
			|| _view.IsLandAt( at + (Vector3.Left * room) ) || _view.IsLandAt( at - (Vector3.Left * room) ));
	}

	/// <summary>A sky point over the winner's water: <paramref name="x"/> and <paramref name="y"/> from -1 to 1 across it, <paramref name="height"/> in half widths.</summary>
	protected Vector3 Sky( float x, float y, float height ) => Stage.Centre + (new Vector3( x, y, height ) * Stage.Radius);

	/// <summary>
	/// A colour of the design as light: linear and brighter than white, because the picture's tone mapping turns a plain colour pale and grey
	/// against a sunlit sea.
	/// </summary>
	protected internal static Color Glowing( string hex, float power = 1f )
	{
		var c = Color.Parse( hex ) ?? Color.White;
		return new Color( MathF.Pow( c.r, 2.2f ) * power, MathF.Pow( c.g, 2.2f ) * power, MathF.Pow( c.b, 2.2f ) * power );
	}

	/// <summary>White smoke lit by the sky, with a share of a light's colour: under a midday sun plain white would look grey.</summary>
	private protected Color LitSmoke( Color tint, float share ) => Color.Lerp( Vfx.Smoke( 0.9f ), tint * 2f, share ) * (0.9f + (1.3f * Daylight));

	/// <summary>Plays <c>sounds/world/victory_&lt;cue&gt;.sound</c> on the World mixer; silent while there is no such file.</summary>
	protected static void Cue( string cue, Vector3 position, float volume = 1f )
	{
		var id = $"sounds/world/victory_{cue}.sound";
		if ( !ResourceLibrary.TryGet<SoundEvent>( id, out _ ) )
		{
			return;
		}

		if ( BattleAudio.Current is { } audio )
		{
			audio.Play( "victory", id, position, AudioMixers.World, volume );
			return;
		}

		// The menu has no battle audio.
		AudioMixers.Ensure();
		var handle = Sound.Play( id, position );
		if ( handle.IsValid() )
		{
			handle.TargetMixer = AudioMixers.World;
			handle.Volume = volume;
			handle.DistanceAttenuation = false; // like every battle sound: loudness by role, not by distance
		}
	}

	/// <summary>Stops an emitter made with <see cref="Vfx.Spawn"/>; what it has thrown out fades, then the object goes.</summary>
	private protected static void LetFade( GameObject emitter, float seconds )
	{
		if ( emitter.IsValid() && emitter.Components.Get<ParticleEmitter>() is { } e )
		{
			e.Rate = 0f;
			emitter.Components.GetOrCreate<FxLife>().Seconds = seconds;
		}
	}

	protected override void OnStart()
	{
		_conditions = Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		_view = Scene.GetAllComponents<BattlefieldView>().FirstOrDefault();
		Begin();
	}

	protected override void OnUpdate()
	{
		Age += Time.Delta;
		if ( Age >= Seconds + Tail )
		{
			GameObject.Destroy();
			return;
		}

		for ( var i = 0; i < _plan.Count; i++ )
		{
			if ( _plan[i].At <= Age )
			{
				var what = _plan[i].Do;
				_plan.RemoveAt( i-- );
				what();
			}
		}

		Tick();
	}
}

/// <summary>Starts the victory effects of <see cref="Schiffe.Core.Progress.Rewards"/> by id.</summary>
public static class VictoryEffects
{
	/// <summary>
	/// Every effect there is; null for an unknown id. A new one is a class in <c>Code/Presentation/Victory/</c> and a line here. (Code rather
	/// than a static table: a table would keep its old rows through a hotload.)
	/// </summary>
	private static VictoryEffect Create( GameObject on, string effectId ) => effectId switch
	{
		"effect_fireworks" => on.AddComponent<FireworksEffect>(),
		"effect_star_shells" => on.AddComponent<StarShellsEffect>(),
		"effect_searchlights" => on.AddComponent<SearchlightsEffect>(),
		"effect_signal_flares" => on.AddComponent<SignalFlaresEffect>(),
		"effect_victory_salute" => on.AddComponent<SaluteEffect>(),
		"effect_every_gull_in_harbour" => on.AddComponent<GullsEffect>(),
		"effect_dressed_overall" => on.AddComponent<BuntingEffect>(),
		"effect_fireboats" => on.AddComponent<FireboatsEffect>(),
		"effect_flyover" => on.AddComponent<FlyoverEffect>(),
		_ => null,
	};

	private static VictoryEffect _preview;

	/// <summary>The stage of the menu's preview; the shipyard sets it. Null, or a null result, while no ship is on show.</summary>
	public static Func<VictoryStage> PreviewStage { get; set; }

	/// <summary>
	/// Plays the winner's effect over the winner's fleet at the end of a match. An empty or unknown id does nothing. It lives under the
	/// battlefield, so a new match, a changed layout or leaving the scene ends it.
	/// </summary>
	public static void Play( BattlefieldView view, bool ownWon, string effectId )
	{
		if ( view.IsValid() )
		{
			Start( view.VictoryStage( ownWon ), effectId );
		}
	}

	/// <summary>Starts an effect on a stage; null for an empty or unknown id.</summary>
	public static VictoryEffect Start( VictoryStage stage, string effectId )
	{
		if ( stage is null || !stage.Root.IsValid() )
		{
			return null;
		}

		var go = new GameObject( false, $"Victory {effectId}" ) { Parent = stage.Root };
		var effect = Create( go, effectId );
		if ( effect is null )
		{
			go.Destroy();
			return null;
		}

		effect.Stage = stage;
		go.Enabled = true;
		return effect;
	}

	/// <summary>
	/// Shows an effect over the ship in the menu's shipyard, instead of the one playing there. Null if no ship is on show. It ends by itself,
	/// with <see cref="StopPreview"/>, or when the ship goes.
	/// </summary>
	public static VictoryEffect Preview( string effectId )
	{
		StopPreview();
		return _preview = Start( PreviewStage?.Invoke(), effectId );
	}

	/// <summary>Ends the preview at once.</summary>
	public static void StopPreview()
	{
		if ( _preview.IsValid() )
		{
			_preview.GameObject.Destroy();
		}

		_preview = null;
	}
}
