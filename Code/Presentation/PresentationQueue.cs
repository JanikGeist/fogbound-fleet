namespace Schiffe.Presentation;

/// <summary>One thing the presentation shows, in order. It must be able to jump to its end state at any time.</summary>
public interface IPresentationStep
{
	/// <summary>Hard limit in seconds; the queue completes the step when it is exceeded.</summary>
	float Timeout { get; }

	/// <summary>Advances by <paramref name="dt"/> seconds; true when finished.</summary>
	bool Update( float dt );

	/// <summary>Jumps to the end state (markers applied, transient objects removed). Called exactly once.</summary>
	void Complete();
}

/// <summary>
/// Plays presentation steps one after another (architecture §5.4). The <c>MatchDirector</c> only unlocks the next
/// input while the queue <see cref="IsIdle"/> ("presented"). Every step has a hard timeout (3 s, 8 s for a sinking),
/// so presentation can delay the match but never block it, and it never decides an outcome.
/// </summary>
public sealed class PresentationQueue : Component
{
	private const int MaxStepsPerFrame = 32;

	private readonly Queue<IPresentationStep> _queue = new();
	private IPresentationStep _current;
	private float _elapsed;

	/// <summary>True when nothing is waiting to be shown.</summary>
	public bool IsIdle => _current is null && _queue.Count == 0;

	/// <summary>Steps waiting or playing.</summary>
	public int Pending => _queue.Count + (_current is null ? 0 : 1);

	/// <summary>Steps that hit their hard timeout (should stay 0; the smoke test reports it).</summary>
	public int TimedOut { get; private set; }

	/// <summary>Raised when the queue runs empty after playing something.</summary>
	public event Action Presented;

	/// <summary>Queues a step.</summary>
	public void Enqueue( IPresentationStep step )
	{
		_queue.Enqueue( step );
	}

	/// <summary>Completes everything at once (e.g. leaving the scene or rebuilding from the boards).</summary>
	public void Flush()
	{
		_current?.Complete();
		_current = null;
		while ( _queue.TryDequeue( out var s ) )
		{
			s.Complete();
		}
	}

	/// <summary>Skips what is playing now (the player pressed skip): the current step jumps to its end state; later steps still play.</summary>
	public void Skip()
	{
		if ( _current is null )
		{
			return;
		}

		_current.Complete();
		_current = null;
	}

	/// <summary>Advances the queue; called by the director every frame with its (possibly scaled) frame time.</summary>
	public void Advance( float dt )
	{
		var played = false;
		for ( var i = 0; i < MaxStepsPerFrame; i++ )
		{
			if ( _current is null )
			{
				if ( !_queue.TryDequeue( out _current ) )
				{
					break;
				}

				_elapsed = 0f;
			}

			played = true;
			_elapsed += dt;
			var done = _current.Update( dt );
			if ( !done && _elapsed > _current.Timeout )
			{
				TimedOut++;
				Log.Warning( $"Presentation step {_current.GetType().Name} hit its {_current.Timeout:0.#} s timeout" );
				done = true;
			}

			if ( !done )
			{
				break;
			}

			_current.Complete();
			_current = null;
			dt = 0f; // later steps this frame only get to finish if they take no time (cinematics Off)
		}

		if ( played && IsIdle )
		{
			Presented?.Invoke();
		}
	}

	protected override void OnDestroy()
	{
		Flush();
	}
}
