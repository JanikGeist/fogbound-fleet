using System.Linq;
using Sandbox.UI;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>A sample of a camouflage in one of its colours, as one ship class wears it.</summary>
public sealed class CamoSwatch : Panel
{
	/// <summary>Ship class id (each class has its own layout of a pattern).</summary>
	public string ClassId { get; set; }

	/// <summary>The camouflage and its colour.</summary>
	public ShipPaint Paint { get; set; }

	private static float _drawnAt = -1f; // one new swatch per frame, or opening the shop would stutter

	private (string, ShipPaint) _shown;

	/// <inheritdoc />
	public override void Tick()
	{
		base.Tick();
		if ( ClassId is null || _shown == (ClassId, Paint) )
		{
			return;
		}

		if ( !CamoMath.TryGetSwatch( ClassId, Paint, out _ ) )
		{
			if ( _drawnAt == RealTime.Now )
			{
				return;
			}

			_drawnAt = RealTime.Now;
		}

		_shown = (ClassId, Paint);
		Style.SetBackgroundImage( CamoMath.Swatch( ClassId, Paint ) );
	}
}

/// <summary>The free part of the Shipyard screen: dragging turns the ship, the wheel zooms.</summary>
public sealed class OrbitPad : Panel
{
	/// <summary>The view it turns.</summary>
	public ShipyardPreview Target { get; set; }

	private Vector2? _last;

	/// <inheritdoc />
	public override void Tick()
	{
		base.Tick();
		if ( !HasActive || !Target.IsValid() )
		{
			_last = null;
			return;
		}

		var now = PointerInput.Position;
		if ( _last is { } last && now != last )
		{
			var d = (now - last) * (1080f / MathF.Max( 1f, Screen.Height ));
			Target.Turn( -d.x * 0.35f, d.y * 0.3f ); // the ship follows the hand
		}

		_last = now;
	}

	/// <inheritdoc />
	public override void OnMouseWheel( Vector2 value )
	{
		if ( Target.IsValid() )
		{
			Target.Zoom( value.y );
		}
	}
}

/// <summary>Scrolling the Shipyard's lists by code.</summary>
public static class ScrollList
{
	/// <summary>
	/// Brings the selected entry of a list into view, with <paramref name="above"/> pixels of what is over it. Also needed when a list
	/// opens: a new one does not start at the top by itself. <paramref name="mark"/> is the class of the entry.
	/// </summary>
	public static void Reveal( Panel list, float above, string mark = "selected" )
	{
		if ( list?.Descendants.FirstOrDefault( p => p.HasClass( mark ) ) is not { } entry )
		{
			return;
		}

		var (seen, box) = (list.Box.Rect, entry.Box.Rect);
		var by = box.Top < seen.Top + above ? box.Top - seen.Top - above : box.Bottom > seen.Bottom ? box.Bottom - seen.Bottom + 8f : 0f;
		list.ScrollOffset = list.ScrollOffset.WithY( MathF.Max( 0f, list.ScrollOffset.y + by ) );
	}

	/// <summary>Takes back a scroll that leaves empty room at the end: the list got shorter, for example because a category was folded.</summary>
	public static void Settle( Panel list )
	{
		if ( list is null || list.ScrollOffset.y <= 0f || !list.Children.Any( p => p.IsVisible ) )
		{
			return;
		}

		var empty = list.Box.Rect.Bottom - list.Children.Where( p => p.IsVisible ).Max( p => p.Box.Rect.Bottom );
		if ( empty > 1f )
		{
			list.ScrollOffset = list.ScrollOffset.WithY( MathF.Max( 0f, list.ScrollOffset.y - empty ) );
		}
	}
}
