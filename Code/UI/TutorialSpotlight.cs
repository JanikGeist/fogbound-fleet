using Sandbox.UI;
using Schiffe.Game;

namespace Schiffe.UI;

/// <summary>
/// Darkens everything but the part of the screen a tutorial card is about. It only draws: clicks go through, and it steps back while the
/// player has a ship, an emplacement or an order in hand or watches a move. It lies above the HUD and below the lesson card.
/// </summary>
public sealed class TutorialSpotlight : Panel
{
	private const float Margin = 8f; // between a part and its frame, in UI pixels

	private readonly List<Panel> _shades = new();
	private readonly List<Panel> _frames = new();

	/// <summary>The match with the tutorial.</summary>
	public MatchDirector Director { get; set; }

	/// <summary>Placement input: what the player has in hand.</summary>
	public PlacementController Controller { get; set; }

	/// <inheritdoc />
	public override void Tick()
	{
		base.Tick();
		var holes = Holes();
		SetClass( "off", holes.Count == 0 );
		if ( holes.Count == 0 )
		{
			return; // the last picture fades out
		}

		Lay( _shades, "shade", Around( Box.Rect, holes ) );
		Lay( _frames, "frame", holes );
	}

	private List<Rect> Holes()
	{
		var holes = new List<Rect>();
		if ( Director?.Tutorial is not { IsWatching: false } guide || Parent is null || Director.SelectedOrder is not null
			|| Controller?.HeldEmplacement is not null || Controller?.Cursor?.IsHolding == true )
		{
			return holes;
		}

		if ( guide.Shown <= TutorialStep.Ready && Director.Phase != Schiffe.Core.Match.MatchPhase.Placement )
		{
			return holes; // read again in the battle
		}

		switch ( guide.Shown )
		{
			case TutorialStep.Fleet:
				Light( holes, "fleet-tray" );
				break;
			case TutorialStep.Emplacements or TutorialStep.Reload:
				Light( holes, "defence-tray" );
				break;
			case TutorialStep.Shields or TutorialStep.Traps:
				Light( holes, TutorialPanel.KindsOf( guide.Shown ).Select( PlacementPanel.RowClass ).ToArray() );
				break;
			case TutorialStep.Ready:
				Light( holes, "actions", "ready" );
				break;
			case TutorialStep.Fleets:
				Light( holes, "own-fleet" );
				Light( holes, "enemy-fleet" );
				Light( holes, "turn" );
				break;
			case TutorialStep.Orders or TutorialStep.Cooldowns:
			case TutorialStep.Spotter or TutorialStep.AirStrike when guide.IsCurrent:
				Light( holes, "cards" );
				break;
		}

		return holes;
	}

	/// <summary>One hole around all panels with these classes; none if they are not on the screen.</summary>
	private void Light( List<Rect> holes, params string[] classes )
	{
		Rect? all = null;
		foreach ( var p in Parent.Descendants )
		{
			if ( p.IsVisible && p.Box.Rect.Width > 0f && classes.Any( p.HasClass ) )
			{
				var r = p.Box.Rect;
				all = all is { } a ? Rect.FromPoints( Vector2.Min( a.TopLeft, r.TopLeft ), Vector2.Max( a.BottomRight, r.BottomRight ) ) : r;
			}
		}

		if ( all is { } found )
		{
			holes.Add( found.Grow( Margin * ScaleToScreen ).SnapToGrid() );
		}
	}

	/// <summary>The screen without the holes, as rectangles: a band between any two edges, cut where a hole crosses it.</summary>
	private static List<Rect> Around( Rect screen, List<Rect> holes )
	{
		var rects = new List<Rect>();
		var ys = holes.SelectMany( h => new[] { h.Top, h.Bottom } ).Append( screen.Top ).Append( screen.Bottom )
			.Select( y => Math.Clamp( y, screen.Top, screen.Bottom ) ).Distinct().OrderBy( y => y ).ToList();
		for ( var i = 0; i + 1 < ys.Count; i++ )
		{
			var (top, bottom) = (ys[i], ys[i + 1]);
			var x = screen.Left;
			foreach ( var h in holes.Where( h => h.Top <= top && h.Bottom >= bottom ).OrderBy( h => h.Left ) )
			{
				if ( h.Left > x )
				{
					rects.Add( new Rect( x, top, h.Left - x, bottom - top ) );
				}

				x = Math.Max( x, h.Right );
			}

			if ( x < screen.Right )
			{
				rects.Add( new Rect( x, top, screen.Right - x, bottom - top ) );
			}
		}

		return rects;
	}

	private void Lay( List<Panel> panels, string name, List<Rect> rects )
	{
		while ( panels.Count < rects.Count )
		{
			panels.Add( AddChild<Panel>( name ) );
		}

		var origin = Box.Rect.Position;
		for ( var i = 0; i < panels.Count; i++ )
		{
			var style = panels[i].Style;
			style.Display = i < rects.Count ? DisplayMode.Flex : DisplayMode.None;
			if ( i < rects.Count )
			{
				var r = rects[i];
				style.Left = Length.Pixels( (r.Left - origin.x) * ScaleFromScreen );
				style.Top = Length.Pixels( (r.Top - origin.y) * ScaleFromScreen );
				style.Width = Length.Pixels( r.Width * ScaleFromScreen );
				style.Height = Length.Pixels( r.Height * ScaleFromScreen );
			}
		}
	}
}
