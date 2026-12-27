using Schiffe.Core.Match;

namespace Schiffe.Game;

/// <summary>Outcome of one smoke match (returned as JSON by the <c>smoke_match</c> tool).</summary>
public sealed class SmokeMatchResult
{
	public string RuleSet { get; set; }
	public string Map { get; set; }
	public string Difficulty { get; set; }
	public ulong Seed { get; set; }
	public string Cinematics { get; set; }
	public bool Finished { get; set; }
	public int Winner { get; set; } = -1;
	public string Reason { get; set; }
	public int Turns { get; set; }
	public int Shots { get; set; }
	public int ShotsSeat0 { get; set; }
	public int ShotsSeat1 { get; set; }
	public int RejectedCommands { get; set; }
	public int ConsoleErrors { get; set; }
	public int ConsoleWarnings { get; set; }
	public List<string> FirstErrors { get; set; } = new();
	public int PresentationTimeouts { get; set; }
	public int HiddenInfoViolations { get; set; }
	public float RealSeconds { get; set; }
	public string Failure { get; set; }

	/// <summary>Finished cleanly: no rejected command, console error, presentation timeout or hidden-info leak.</summary>
	public bool Passed => Finished && Failure is null && RejectedCommands == 0 && ConsoleErrors == 0 && PresentationTimeouts == 0 && HiddenInfoViolations == 0;
}

/// <summary>Counts console errors and warnings logged in this scene while a smoke run is active.</summary>
public sealed class SmokeLogCounter : Component, Component.ILogListener
{
	public int Errors { get; private set; }
	public int Warnings { get; private set; }
	public List<string> FirstErrors { get; } = new();

	public void ResetCounts()
	{
		Errors = 0;
		Warnings = 0;
		FirstErrors.Clear();
	}

	void Component.ILogListener.OnLog( LogEvent e )
	{
		if ( e.Level == LogLevel.Error )
		{
			Errors++;
			if ( FirstErrors.Count < 5 )
			{
				FirstErrors.Add( e.Message );
			}
		}
		else if ( e.Level == LogLevel.Warn )
		{
			Warnings++;
		}
	}
}

/// <summary>
/// A seeded AI-vs-AI run inside the live battle scene: seat 0 is played by an AI too, the scene runs at an
/// accelerated time scale, and each match is checked for a clean finish. Driven by <see cref="MatchDirector"/> on the
/// main thread; the <c>smoke_match</c> MCP tool only starts it and waits for <see cref="IsDone"/>.
/// </summary>
public sealed class SmokeRun
{
	private const int MaxTurns = 2000;

	private readonly MatchDirector _director;
	private readonly IReadOnlyList<MatchSetup> _matches;
	private readonly float _timeScale;
	private readonly float _timeout;
	private int _index = -1;
	private RealTimeSince _since;
	private SmokeLogCounter _counter;
	private int _timeoutsBefore;
	private int _hiddenViolations;
	private volatile bool _done;

	internal SmokeRun( MatchDirector director, IReadOnlyList<MatchSetup> matches, float timeScale, float timeoutSeconds )
	{
		_director = director;
		_matches = matches;
		_timeScale = timeScale;
		_timeout = timeoutSeconds;
	}

	/// <summary>Results so far (complete once <see cref="IsDone"/>).</summary>
	public List<SmokeMatchResult> Results { get; } = new();

	/// <summary>True when every match has finished, failed or the run was aborted.</summary>
	public bool IsDone => _done;

	/// <summary>Why the run stopped early, if it did.</summary>
	public string AbortReason { get; private set; }

	internal void Begin()
	{
		_counter = _director.Components.GetOrCreate<SmokeLogCounter>();
		_director.Scene.TimeScale = _timeScale;
		StartNext();
	}

	internal void Abort( string reason )
	{
		if ( _done )
		{
			return;
		}

		AbortReason = reason;
		Finish();
	}

	internal void Update()
	{
		if ( _done || _index >= _matches.Count )
		{
			return;
		}

		var session = _director.Session;
		var view = _director.Battlefield;

		// Hidden-information rule: no enemy ship may be on screen that the rules haven't revealed.
		if ( session.Phase != MatchPhase.Finished && view.EnemyShips.Count > session.RevealedTo( MatchSession.HumanSeat ).Count )
		{
			_hiddenViolations++;
		}

		if ( session.Phase == MatchPhase.Finished && _director.Presentation.IsIdle )
		{
			Record( null );
			StartNext();
		}
		else if ( _since > _timeout )
		{
			Record( $"no finish within {_timeout:0} s real time" );
			StartNext();
		}
		else if ( session.Turns > MaxTurns )
		{
			Record( $"more than {MaxTurns} turns" );
			StartNext();
		}
	}

	private void StartNext()
	{
		_index++;
		if ( _index >= _matches.Count )
		{
			Finish();
			return;
		}

		_counter.ResetCounts();
		_hiddenViolations = 0;
		_timeoutsBefore = _director.Presentation.TimedOut;
		_since = 0;
		_director.StartMatch( _matches[_index] );
	}

	private void Record( string failure )
	{
		var m = _matches[_index];
		var s = _director.Session;
		Results.Add( new SmokeMatchResult
		{
			RuleSet = m.RuleSetId,
			Map = m.MapId,
			Difficulty = $"{m.AutoPlayHuman} vs {m.Difficulty}",
			Seed = m.Seed,
			Cinematics = m.Cinematics.ToString(),
			Finished = s.Phase == MatchPhase.Finished,
			Winner = s.Winner,
			Reason = s.Reason?.ToString(),
			Turns = s.Turns,
			ShotsSeat0 = s.ShotsBy( 0 ),
			ShotsSeat1 = s.ShotsBy( 1 ),
			Shots = s.ShotsBy( 0 ) + s.ShotsBy( 1 ),
			RejectedCommands = s.RejectedCommands,
			ConsoleErrors = _counter.Errors,
			ConsoleWarnings = _counter.Warnings,
			FirstErrors = new List<string>( _counter.FirstErrors ),
			PresentationTimeouts = _director.Presentation.TimedOut - _timeoutsBefore,
			HiddenInfoViolations = _hiddenViolations,
			RealSeconds = _since,
			Failure = failure,
		} );
	}

	private void Finish()
	{
		_director.Scene.TimeScale = 1f;
		_director.EndSmoke( this );
		_done = true;
	}
}
