using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>Frames of the author's test tools (ADR-0057).</summary>
public sealed partial class BattlefieldView
{
	private readonly List<WaterMark>[] _testFrames = { new(), new() };

	/// <summary>Frames each group of cells in a seat's zone. Call it every frame; empty hides all.</summary>
	public void ShowTestMarks( IReadOnlyList<(int Seat, IReadOnlyList<Coord> Cells, Color Colour)> marks )
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			var frames = _testFrames[seat];
			frames.RemoveAll( f => !f.IsValid() ); // they go with their zone
			var used = 0;
			foreach ( var (of, cells, colour) in marks )
			{
				if ( of != seat || !ZoneOf( seat ).IsValid() )
				{
					continue;
				}

				if ( used == frames.Count )
				{
					frames.Add( WaterMark.Create( ZoneOf( seat ), "Test frame" ) );
				}

				var (x, y, w, h) = OrderMarks.Bounds( cells );
				frames[used++].Show( MarkShape.Frame, x, y, colour, 0, w, h );
			}

			for ( ; used < frames.Count; used++ )
			{
				frames[used].Hide();
			}
		}
	}
}
