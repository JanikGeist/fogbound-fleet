namespace Schiffe.Presentation;

/// <summary>
/// The coin toss at the start of a battle: a coin with a player's flag on each side lands on the one who fires first. It only shows what
/// <c>Match.TossCoin</c> or the online <c>CoinToss</c> has decided. Drawn by <c>CoinFlipPanel</c>, which reads <see cref="Current"/>;
/// a click or the space bar skips it like a shot.
/// </summary>
public sealed class CoinFlipStep : IPresentationStep
{
	private const float SpinSeconds = 1.7f;
	private const float ShowSeconds = 1.6f;
	private const float Turns = 5.5f; // half a turn at the end: the coin starts on the other side

	private readonly float _spin;
	private bool _landed;

	/// <summary>The toss on screen, or null.</summary>
	public static CoinFlipStep Current { get; private set; }

	/// <summary>Creates the toss; <paramref name="ownStarts"/> is its result. With <paramref name="still"/> (Reduce motion) the coin just lies there.</summary>
	public CoinFlipStep( bool ownStarts, bool still )
	{
		OwnStarts = ownStarts;
		_spin = still ? 0f : SpinSeconds;
	}

	/// <summary>The local player fires first.</summary>
	public bool OwnStarts { get; }

	/// <summary>Seconds since the toss.</summary>
	public float Age { get; private set; }

	/// <summary>The coin lies still and shows the result.</summary>
	public bool Landed => Age >= _spin;

	/// <summary>How far the coin has turned, in radians before it lies on its result (0).</summary>
	public float Angle => Landed ? 0f : MathF.Pow( 1f - (Age / _spin), 1.6f ) * Turns * MathF.Tau;

	/// <summary>Height of the throw, 0 to 1.</summary>
	public float Height => Landed ? 0f : MathF.Sin( Age / _spin * MathF.PI );

	/// <summary>The side facing the player right now: true for the local player's flag.</summary>
	public bool OwnSideUp => MathF.Cos( Angle ) >= 0f == OwnStarts;

	/// <inheritdoc />
	public float Timeout => SpinSeconds + ShowSeconds + 1f;

	/// <inheritdoc />
	public bool Update( float dt )
	{
		Current = this;
		Age += dt;
		if ( Landed && !_landed )
		{
			_landed = true;
			UiSounds.Drop();
		}

		return Age >= _spin + ShowSeconds;
	}

	/// <inheritdoc />
	public void Complete()
	{
		if ( Current == this )
		{
			Current = null;
		}
	}
}
