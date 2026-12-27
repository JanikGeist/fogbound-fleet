#nullable enable

namespace Schiffe.Core.Online;

/// <summary>Injected monotonic time source, in seconds. Core never reads the system clock.</summary>
public interface IClock
{
	/// <summary>Seconds since an arbitrary fixed point; never goes backwards.</summary>
	double Seconds { get; }
}

/// <summary>A clock that only moves when told to. For tests and replays.</summary>
public sealed class ManualClock : IClock
{
	/// <inheritdoc />
	public double Seconds { get; private set; }

	/// <summary>Moves time forward.</summary>
	public void Advance( double seconds )
	{
		if ( seconds < 0 )
		{
			throw new System.ArgumentOutOfRangeException( nameof( seconds ), "time can't go backwards" );
		}

		Seconds += seconds;
	}
}
