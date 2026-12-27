namespace Schiffe.Presentation;

/// <summary>
/// The circle a radar scout flies around the area it scans: in and out along the tangent, a quick first lap (the scan), then slower ones
/// until <see cref="Leave"/> sends it home. Times are seconds on the clock of its <see cref="OrderFlyer"/>.
/// </summary>
public sealed class ScoutPatrol
{
	/// <summary>Seconds of a lap while it waits on station.</summary>
	public const float StationLap = 6f;

	private const float SlowDown = 1.5f;

	private readonly Vector3 _centre;
	private readonly Vector3 _run;
	private readonly Vector3 _right;
	private readonly float _radius;
	private readonly float _start;
	private readonly float _lap;
	private float _leave = float.PositiveInfinity;

	/// <summary>A left-hand circle entered along <paramref name="run"/> at <paramref name="start"/>; its first lap takes <paramref name="lap"/> seconds.</summary>
	public ScoutPatrol( Vector3 centre, Vector3 run, float radius, float start, float lap )
	{
		_centre = centre;
		_run = run;
		_right = new Vector3( run.y, -run.x, 0 );
		_radius = radius;
		_start = start;
		_lap = lap;
	}

	/// <summary>Where the circle begins.</summary>
	public Vector3 Entry => _centre + (_right * _radius);

	/// <summary>Speed on the first lap.</summary>
	public float EntrySpeed => MathF.Tau * _radius / _lap;

	/// <summary>When the first lap is closed.</summary>
	public float LapEnd => _start + _lap;

	/// <summary>It breaks off at <paramref name="seconds"/>, not before the first lap is closed. Returns when it is out of sight.</summary>
	public float Leave( float seconds )
	{
		_leave = MathF.Max( seconds, LapEnd );
		return _leave + 5f;
	}

	/// <summary>The position at a time after the entry.</summary>
	public Vector3 At( float seconds )
	{
		var (angle, turn) = Angle( MathF.Min( seconds, _leave ) );
		var (sin, cos) = (MathF.Sin( angle ), MathF.Cos( angle ));
		var on = _centre + (_right * _radius * cos) + (_run * _radius * sin);
		if ( seconds <= _leave )
		{
			return on;
		}

		var away = seconds - _leave;
		var heading = (_run * cos) - (_right * sin);
		return on + (heading * ((_radius * turn * away) + (1500f * away * away))) + new Vector3( 0, 0, 300f * away * away );
	}

	// The angle flown and the turn rate then.
	private (float Angle, float Turn) Angle( float seconds )
	{
		var scan = MathF.Tau / _lap;
		var past = seconds - LapEnd;
		if ( past <= 0f )
		{
			return (scan * (seconds - _start), scan);
		}

		var station = MathF.Tau / StationLap;
		var fade = MathF.Exp( -past / SlowDown );
		return (MathF.Tau + (station * past) + ((scan - station) * SlowDown * (1f - fade)), station + ((scan - station) * fade));
	}
}
