#nullable enable

using Schiffe.Core.Grid;
using Schiffe.Core.Match;

namespace Schiffe.Core.Orders;

/// <summary>
/// The shells of a bracket (<see cref="OrderKind.Bracket"/>) one by one. The first falls on the aimed cell if that is still open, the others walk
/// outwards by turns on both sides, over cells that were hit before. A side ends at its first miss, at a cell known to be empty and at the edge.
/// Where a shell goes depends on the one before, so the match and the AI ask here after every answer.
/// </summary>
public sealed class BracketRun
{
	private static readonly (int X, int Y)[] Directions = { (1, 0), (0, 1), (-1, 0), (0, -1) };

	private readonly Coord[] _at;
	private readonly bool[] _open;
	private readonly (int X, int Y) _step;
	private readonly Coord _aim;
	private bool _started;
	private int _side;
	private int _last = -1;

	/// <summary>A run that has not fired yet. The rotation is the direction of the first shell beside the aimed cell: east, south, west, north.</summary>
	public BracketRun( FleetOrder order, int strength )
	{
		_aim = order.Aim;
		_at = new[] { order.Aim, order.Aim };
		_open = new[] { true, true };
		_step = Directions[order.Rotation & 3];
		ShellsLeft = OrderPattern.Size( OrderKind.Bracket, strength, 0 );
	}

	private BracketRun( BracketRun other )
	{
		_aim = other._aim;
		_at = new[] { other._at[0], other._at[1] };
		_open = new[] { other._open[0], other._open[1] };
		_step = other._step;
		_started = other._started;
		_side = other._side;
		_last = other._last;
		ShellsLeft = other.ShellsLeft;
	}

	/// <summary>Shells that have not been answered yet.</summary>
	public int ShellsLeft { get; private set; }

	/// <summary>An independent copy (for AI look-ahead).</summary>
	public BracketRun Copy() => new( this );

	/// <summary>The cell of the next shell, or null when the run is over. The board has the answers to all earlier ones.</summary>
	public Coord? Next( TargetBoard board )
	{
		if ( ShellsLeft <= 0 )
		{
			return null;
		}

		if ( !_started )
		{
			_started = true;
			if ( board.CanShell( _aim ) )
			{
				return _aim;
			}
		}

		for ( var tries = 0; tries < 2; tries++ )
		{
			var side = _side;
			_side = 1 - side;
			if ( !_open[side] )
			{
				continue;
			}

			var sign = side == 0 ? 1 : -1;
			do
			{
				_at[side] = _at[side].Offset( _step.X * sign, _step.Y * sign );
			}
			while ( board.Shape.Contains( _at[side] ) && board.StateAt( _at[side] ) is CellState.Hit or CellState.Sunk );

			if ( board.CanShell( _at[side] ) )
			{
				_last = side;
				return _at[side];
			}

			_open[side] = false;
		}

		return null;
	}

	/// <summary>The last shell was answered. Empty land, a mine and a decoy hulk are misses; an emplacement destroyed on land is not.</summary>
	public void Landed( ShotResult result )
	{
		ShellsLeft--;
		if ( _last >= 0 && (result.Outcome is ShotOutcome.Miss or ShotOutcome.Mine || result.Emplacement == EmplacementKind.DecoyHulk) )
		{
			_open[_last] = false;
		}
	}
}
