using Schiffe.Core.Fleets;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>How a shot gets to its cell.</summary>
public enum ShotDelivery
{
	/// <summary>A gun fires a shell.</summary>
	Shell,

	/// <summary>A bomb or a torpedo of a fleet order brings it (<see cref="OrderStep"/> shows the way there); the sequence starts with the impact.</summary>
	Carried,
}

/// <summary>
/// One shot on screen: fire (muzzle flash) → flight (ballistic shell) → impact (splash or explosion) → marker
/// (grid mark, fire, sunk reveal) → sinking hold. It only <i>shows</i> a result the rules already decided; with
/// cinematics Off every beat takes no time and the marker appears at once.
/// </summary>
public sealed class ShotSequence
{
	private enum Beat
	{
		Waiting,
		Fire,
		Flight,
		Impact,
		Sinking,
		Done,
	}

	private readonly BattlefieldView _view;
	private readonly CinematicsMode _mode;
	private readonly int _volleyIndex;
	private readonly int _generation;
	private BattlefieldView.ShotLaunch _launch;
	private Beat _beat = Beat.Waiting;
	private float _t;
	private Vector3 _from;
	private Vector3 _to;
	private float _flight;
	private Projectile _shell;
	private bool _applied;
	private EmplacementView _battery;
	private ShipView _sinking;
	private int _nextSinkEvent;
	private IReadOnlyList<SinkEvent> _sinkEvents = System.Array.Empty<SinkEvent>();

	/// <summary>Creates the sequence for a resolved shot; <paramref name="revealed"/> is the sunk ship's placement if the rules reveal it.</summary>
	public ShotSequence( BattlefieldView view, ShotResolved shot, ShipPlacement revealed, CinematicsMode mode, int volleyIndex, float delay )
	{
		_view = view;
		_generation = view?.Generation ?? 0;
		Shot = shot;
		Revealed = revealed;
		_mode = mode;
		_volleyIndex = volleyIndex;
		Delay = delay;
	}

	/// <summary>The shot shown.</summary>
	public ShotResolved Shot { get; }

	/// <summary>Whether the shot belongs to a fleet order: the radio then reports sinkings only.</summary>
	public bool OfOrder { get; set; }

	/// <summary>The revealed ship, if this shot sank one and the rules show where it was.</summary>
	public ShipPlacement Revealed { get; set; }

	/// <summary>Seconds before the sequence starts (the stagger of a volley, the way of a bomb).</summary>
	public float Delay { get; set; }

	/// <summary>How the shot gets there.</summary>
	public ShotDelivery Delivery { get; set; }

	/// <summary>The gun to use instead of the view's own choice (a broadside comes from one ship).</summary>
	public BattlefieldView.ShotLaunch? Gun { get; set; }

	/// <summary>True for a shot of a coastal battery: it comes from the battery, not from a ship. The turret starts to turn for it after <see cref="Delay"/>.</summary>
	public bool FromBattery { get; set; }

	/// <summary>True for a cell a torpedo only passes: marked, but without a splash and its sound.</summary>
	public bool Silent { get; set; }

	/// <summary>Whose shell this is, for the sound: the player's own, or the enemy's coming in.</summary>
	public ShotRole Role => Shot.Attacker == MatchSession.HumanSeat ? ShotRole.Outgoing : ShotRole.Incoming;

	/// <summary>True if the shot sinks a ship (longer timeout and a hold).</summary>
	public bool Sinks => Shot.Result.Outcome == ShotOutcome.Sunk;

	/// <summary>True once the marker has been applied and the beats are over.</summary>
	public bool IsDone => _beat == Beat.Done;

	/// <summary>Advances; true when finished. Runs several beats in one call when they take no time.</summary>
	public bool Update( float dt )
	{
		if ( ViewGone )
		{
			Abandon();
			return true;
		}

		_t += dt;
		while ( _beat != Beat.Done )
		{
			switch ( _beat )
			{
				case Beat.Waiting:
					if ( FromBattery && _t >= Delay && _battery is null && _mode != CinematicsMode.Off && _view.BatteryOf( Shot.Attacker ) is { } battery )
					{
						_battery = battery;
						_battery.AimAt( _view.TargetPoint( Shot.Defender, Shot.Target ) );
						BattleAudio.Current?.OrderCue( SoundIds.BatteryTraverse, _battery.WorldPosition, Role, ShotBeat.Miss );
						Delay += ShotTiming.BatteryAim( _mode );
					}

					if ( _t < Delay )
					{
						return false;
					}

					_t -= Delay;
					_to = _view.TargetPoint( Shot.Defender, Shot.Target );
					if ( Delivery == ShotDelivery.Carried )
					{
						Land();
						break;
					}

					var fromShore = _battery.IsValid();
					_launch = fromShore ? new BattlefieldView.ShotLaunch( _battery.FireGun( _to ), null, true ) : Gun ?? _view.Launch( Shot.Attacker, _volleyIndex );
					_from = _launch.Point;
					_flight = ShotTiming.Flight( _mode, Vector3.DistanceBetween( _from, _to ) );
					if ( _launch.Visible && _mode != CinematicsMode.Off )
					{
						// Our own ship fires: flash, smoke and recoil. An enemy shell has no visible gun: it comes out of the fog.
						_view.Fx.Muzzle( _from, _to - _from, ShotTiming.Fire( _mode ) + 0.15f, fromShore ? GunSize.Large : ShotMix.GunFor( _launch.Ship is { } shooter ? ShipModels.ClassOf( shooter.Placement.ClassId.Value, shooter.Placement.Length ) : null ) );
						_launch.Ship?.Float.Kick( 0.6f );
						if ( fromShore && Role == ShotRole.Incoming )
						{
							_view.FogFlash( _from, 0.7f, 3.2f );
						}
					}

					BattleAudio.Current?.Fire( _from, _mode, Role, _launch.Ship is { } gunShip ? ShipModels.ClassOf( gunShip.Placement.ClassId.Value, gunShip.Placement.Length ) : null, OfOrder, fromShore );
					_beat = Beat.Fire;
					break;

				case Beat.Fire:
					if ( !Step( ShotTiming.Fire( _mode ) ) )
					{
						return false;
					}

					if ( _flight > 0f )
					{
						_shell = _view.Fx.Shell( _from, _to, fromFog: !_launch.Visible );
						BattleAudio.Current?.StartFlight( _from, _to, _flight, _mode, Role );
					}

					_beat = Beat.Flight;
					break;

				case Beat.Flight:
					if ( _shell is not null )
					{
						_shell.Progress = _flight > 0f ? _t / _flight : 1f;
					}

					if ( !Step( _flight ) )
					{
						return false;
					}

					Land();
					break;

				case Beat.Impact:
					PlaySinkEvents( _t );
					if ( !Step( ShotTiming.Impact( _mode ) ) )
					{
						return false;
					}

					_beat = Sinks ? Beat.Sinking : Beat.Done;
					break;

				case Beat.Sinking:
					PlaySinkEvents( ShotTiming.Impact( _mode ) + _t );
					if ( !Step( ShotTiming.Sinking( _mode ) ) )
					{
						return false;
					}

					PlaySinkEvents( float.MaxValue );

					_beat = Beat.Done;
					break;
			}
		}

		return true;
	}

	// The impact: marker, picture and sound.
	private void Land()
	{
		DestroyShell();
		ApplyMarker();
		_beat = Beat.Impact;
		if ( Silent && Shot.Result.Outcome == ShotOutcome.Miss )
		{
			return;
		}

		Impacted();
		BattleAudio.Current?.Result( _to, Shot.Result.Outcome, _mode, Role, Revealed?.ClassId, _view.IsLandAt( _to ), OfOrder );
		if ( _mode == CinematicsMode.Off )
		{
			return;
		}

		switch ( Shot.Result.Outcome )
		{
			case ShotOutcome.Miss when _view.IsLandAt( _to ):
				_view.Fx.Explosion( _to, 0.3f );
				_view.Fx.GroundBurst( _to, _view.IceLand );
				break;
			case ShotOutcome.Miss:
				_view.Fx.WaterColumn( _to );
				break;
			case ShotOutcome.Mine:
				_view.Fx.MineBlast( _to );
				break;
			case ShotOutcome.Destroyed when !_view.IsLandAt( _to ): // a decoy hulk
				_view.Fx.WaterColumn( _to );
				_view.Fx.Explosion( _to, 0.6f );
				_view.Fx.Splinters( _to );
				break;
			case ShotOutcome.Destroyed:
				var stand = _view.StandOf( Shot.Defender, Shot.Target );
				_view.Fx.Explosion( stand, 1f );
				_view.Fx.GroundBurst( stand, _view.IceLand, 1.3f );
				_view.Fx.Smoulder( stand );
				break;
			default:
				_view.Fx.Explosion( _to );
				break;
		}
	}

	/// <summary>Jumps to the end: shell removed, marker applied.</summary>
	public void Complete()
	{
		if ( ViewGone )
		{
			Abandon();
			return;
		}

		DestroyShell();
		ApplyMarker();
		if ( _sinking.IsValid() )
		{
			_sinking.FinishSinking(); // skipped: the ship is down at once, the remaining beats are dropped
		}

		_beat = Beat.Done;
	}

	// The match was restarted or the scene torn down while this shot was still queued: the view (and its grids) is gone or going,
	// so nothing may touch it any more. The sequence just ends.
	private bool ViewGone => _view is null || !_view.IsValid() || _view.TornDown || _view.Generation != _generation;

	private void Abandon()
	{
		_applied = true;
		_sinking = null;
		_shell = null; // destroyed with the view's effects root
		_beat = Beat.Done;
	}

	// The shell landed: a hit shakes the camera (Full only; reduce motion silences it in the rig).
	private void Impacted()
	{
		if ( _mode == CinematicsMode.Full && Shot.Result.Outcome != ShotOutcome.Miss )
		{
			TacticalCamera.Current?.Shake( Sinks ? 0.75f : Shot.Result.Outcome == ShotOutcome.Mine ? 0.6f : 0.4f );
		}
	}

	private bool Step( float duration )
	{
		if ( _t < duration )
		{
			return false;
		}

		_t -= duration;
		return true;
	}

	private void ApplyMarker()
	{
		if ( _applied )
		{
			return;
		}

		_applied = true;
		_sinking = _view.ApplyShot( Shot, Revealed, Sinks ? ShotTiming.SinkSequence( _mode ) : 0f );
		_sinkEvents = Sinks && _mode != CinematicsMode.Off ? ShotTiming.SinkEvents( _mode ) : System.Array.Empty<SinkEvent>();
		_nextSinkEvent = 0;
	}

	// The beats inside a sinking (secondary explosions, groans, steam, the last boil) come from one list in ShotTiming, so the picture
	// and the sound stay together. They run in the order of the list as time passes; a skip drops what is left.
	private void PlaySinkEvents( float sinceImpact )
	{
		while ( _nextSinkEvent < _sinkEvents.Count && _sinkEvents[_nextSinkEvent].At <= sinceImpact )
		{
			var e = _sinkEvents[_nextSinkEvent++];
			var at = SinkPoint( _nextSinkEvent );
			switch ( e.Beat )
			{
				case SinkBeat.Secondary:
					_view.Fx.Secondary( at );
					break;
				case SinkBeat.Steam:
					_view.Fx.Steam( at );
					break;
				case SinkBeat.Gurgle:
					_view.Fx.Boil( at );
					break;
			}

			BattleAudio.Current?.PlaySinkBeat( at, e.Beat, Role );
		}
	}

	// A point along the sinking ship (its centre while the ship is not known).
	private Vector3 SinkPoint( int salt )
	{
		var cells = Revealed?.Cells ?? _view.OwnShips.FirstOrDefault( s => s.Placement.Covers( Shot.Target ) )?.Placement.Cells;
		if ( cells is null || cells.Count == 0 )
		{
			return _to;
		}

		return _view.CellWorld( Shot.Defender, cells[(salt * 7) % cells.Count] );
	}

	private void DestroyShell()
	{
		if ( _shell is not null && _shell.IsValid() )
		{
			_shell.GameObject.Destroy();
		}

		_shell = null;
	}
}

/// <summary>
/// A volley (one shot, or a whole salvo) as one queue step: the shots start staggered and play in parallel.
/// Timeout: 3 s, or 8 s if a ship sinks, plus the stagger.
/// </summary>
public sealed class VolleyStep : IPresentationStep
{
	private readonly List<ShotSequence> _shots;

	/// <summary>Creates the step.</summary>
	public VolleyStep( List<ShotSequence> shots, float stagger )
	{
		_shots = shots;
		var sinks = shots.Any( s => s.Sinks );
		Timeout = (sinks ? ShotTiming.SinkingTimeout : ShotTiming.Timeout) + (stagger * MathF.Max( 0, shots.Count - 1 ))
			+ (shots.Count( s => s.FromBattery ) * ShotTiming.BatteryPace( CinematicsMode.Full ));
	}

	/// <summary>The shots of the volley.</summary>
	public IReadOnlyList<ShotSequence> Shots => _shots;

	/// <inheritdoc />
	public float Timeout { get; }

	/// <inheritdoc />
	public bool Update( float dt )
	{
		var done = true;
		foreach ( var s in _shots )
		{
			done &= s.Update( dt );
		}

		return done;
	}

	/// <inheritdoc />
	public void Complete()
	{
		foreach ( var s in _shots )
		{
			s.Complete();
		}
	}
}
