using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Settings;
using Schiffe.Game;

namespace Schiffe.Presentation;

/// <summary>
/// The marks a fleet order puts on the water of one zone (GDD §4.4): what the order being aimed would hit, where a torpedo stopped, and the
/// frame of a scan with the ship cells still unhit in it. Everything here is drawn from public facts the caller passes in.
/// </summary>
public sealed class OrderMarks : Component
{
	private const float StopHold = 3f;
	private const float StopFade = 1f;

	// The aimed sonar: seconds each ring shows, and rings' worth of time without one before the next ping.
	private const float PingStep = 0.28f;
	private const int PingPause = 2;
	private static readonly Color GuideColour = new( 0.6f, 2.4f, 3f, 1f );
	private static readonly Color Brass = new( 2.2f, 1.6f, 0.65f, 1f );

	private readonly List<WaterMark> _aim = new();
	private readonly List<WaterMark> _stop = new();
	private readonly List<TextRenderer> _numbers = new();
	private readonly List<WaterMark> _ping = new();
	private IReadOnlyList<List<Coord>> _rings;
	private Color _pingColour;
	private Coord _pingAim;
	private WaterMark _pingFrame;
	private float _pingAge;
	private int _pingRing = -1;
	private TextRenderer _aimText;
	private TextRenderer _stopText;
	private WaterMark _scan;
	private WaterMark _guide;
	private TextRenderer _scanText;
	private readonly List<WaterMark> _echo = new();
	private int _scanLeft = -1;
	private float _stopAge = -1f;
	private object _shownAim;

	/// <summary>The zone the marks lie in.</summary>
	public ZoneFrame Zone { get; set; }

	/// <summary>
	/// Shows what <paramref name="order"/> would hit. <paramref name="cells"/> is the whole pattern, <paramref name="open"/> the part that is
	/// not shot yet; an order without an open cell is drawn in the blocked colour. A sonar that doesn't reach the whole map gets a frame
	/// around its <paramref name="range"/>, and its <paramref name="rings"/> run outwards one after the other: each is what an answer of that
	/// distance would mark. The <paramref name="reach"/> of a bracket gets chevrons away from the aim. The same lists again cost nothing.
	/// </summary>
	public void ShowAim( FleetOrder order, IReadOnlyList<Coord> cells, IReadOnlyList<Coord> open, int range = 0, IReadOnlyList<Coord> reach = null, IReadOnlyList<List<Coord>> rings = null )
	{
		if ( ReferenceEquals( _shownAim, cells ) )
		{
			return;
		}

		_shownAim = cells;
		var used = 0;
		WaterMark Next()
		{
			if ( used == _aim.Count )
			{
				_aim.Add( WaterMark.Create( Zone, $"Order aim {used}" ) );
			}

			return _aim[used++];
		}

		var color = Bright( PaletteColors.Of( open.Count > 0 ? PaletteRole.Pick : PaletteRole.HoverBlocked ) );
		string text = null;
		Vector3 textAt = default;
		switch ( order.Kind )
		{
			case OrderKind.SpotterPlane when cells.Count > 0:
				var (cx, cy, w, h) = Bounds( cells );
				Next().Show( MarkShape.Frame, cx, cy, color, 0, w, h );
				break;

			case OrderKind.Torpedo:
				foreach ( var c in cells )
				{
					Next().Show( MarkShape.Chevrons, c.X, c.Y, color, order.Rotation );
				}

				if ( cells.Count > 0 )
				{
					text = Schiffe.UI.Loc.T( "order.aim.stop" );
					textAt = WaterMark.At( Zone, cells[^1].X, cells[^1].Y );
				}

				break;

			case OrderKind.Bracket when cells.Count == 0:
				Next().Show( MarkShape.Dashed, order.Aim.X, order.Aim.Y, color );
				break;

			case OrderKind.Bracket:
				foreach ( var c in cells )
				{
					Next().Show( MarkShape.Cell, c.X, c.Y, color );
				}

				foreach ( var c in reach ?? System.Array.Empty<Coord>() )
				{
					var (dx, dy) = (c.X - order.Aim.X, c.Y - order.Aim.Y);
					Next().Show( MarkShape.Chevrons, c.X, c.Y, color.WithAlpha( 0.55f ), dx > 0 ? 0 : dy > 0 ? 1 : dx < 0 ? 2 : 3 );
				}

				break;

			default:
				foreach ( var c in cells )
				{
					Next().Show( open.Contains( c ) ? MarkShape.Cell : MarkShape.Dashed, c.X, c.Y, color );
				}

				break;
		}

		if ( order.Kind == OrderKind.Sonar && open.Count > 0 && range < System.Math.Max( Zone.Columns, Zone.Rows ) - 1 )
		{
			var (fx, fy, fw, fh) = Around( order.Aim, range );
			Next().Show( MarkShape.Frame, fx, fy, color, 0, fw, fh );
		}

		ShowRings( order.Aim, rings, color );
		if ( order.Kind is OrderKind.AirStrike or OrderKind.Torpedo )
		{
			var (column, row) = EdgePoint( order, 1.7f );
			Next().Show( MarkShape.Arrow, column, row, color, order.Rotation );
		}

		for ( var i = used; i < _aim.Count; i++ )
		{
			_aim[i].Hide();
		}

		Text( ref _aimText, "Order aim text", text, textAt, 6f, new Color( 2.6f, 2.4f, 1.8f ) );
	}

	// The rings that run outwards from an aimed ping (OnUpdate).
	private void ShowRings( Coord aim, IReadOnlyList<List<Coord>> rings, Color color )
	{
		if ( rings is null || _rings is null )
		{
			_pingAge = 0f; // moving the aim lets the ping run on: it would never get far otherwise
		}

		_rings = rings;
		_pingAim = aim;
		_pingColour = color;
		_pingRing = -1;
		RunPing();
	}

	private void RunPing()
	{
		var count = _rings?.Count ?? 0;
		var ring = count == 0 || SettingsStore.Current.ReduceMotion ? count : (int)(_pingAge / PingStep) % (count + PingPause);
		if ( ring == _pingRing )
		{
			return;
		}

		_pingRing = ring;
		ShowArea( _ping, "Ping", ring < count ? _rings[ring] : System.Array.Empty<Coord>(), _pingColour );
		if ( ring >= count )
		{
			_pingFrame?.Hide();
			return;
		}

		// The frame keeps the ring in one piece where shot cells and land are missing from it.
		var (x, y, w, h) = Around( _pingAim, ring + 1 );
		_pingFrame ??= WaterMark.Create( Zone, "Ping frame" );
		_pingFrame.Show( MarkShape.Frame, x, y, _pingColour, 0, w, h );
	}

	// One outlined area of any shape.
	private void ShowArea( List<WaterMark> marks, string name, IReadOnlyList<Coord> cells, Color color )
	{
		for ( var i = 0; i < System.Math.Max( cells.Count, marks.Count ); i++ )
		{
			if ( i >= cells.Count )
			{
				marks[i].Hide();
				continue;
			}

			if ( i == marks.Count )
			{
				marks.Add( WaterMark.Create( Zone, $"{name} {i}" ) );
			}

			var c = cells[i];
			var sides = (Has( 0, -1 ) ? 0 : 1) | (Has( -1, 0 ) ? 0 : 2) | (Has( 0, 1 ) ? 0 : 4) | (Has( 1, 0 ) ? 0 : 8);
			marks[i].Show( MarkShape.Area, c.X, c.Y, color, sides );
			bool Has( int x, int y ) => cells.Contains( c.Offset( x, y ) );
		}
	}

	/// <summary>Takes the aiming marks away.</summary>
	public void HideAim()
	{
		if ( _shownAim is null )
		{
			return;
		}

		_shownAim = null;
		_aim.ForEach( m => m.Hide() );
		ShowRings( default, null, default );
		Text( ref _aimText, "", null, default, 1f, default );
	}

	/// <summary>Numbers the marked cells of a rapid fire (an empty list takes the numbers away).</summary>
	public void ShowNumbers( IReadOnlyList<Coord> cells )
	{
		for ( var i = 0; i < System.Math.Max( cells.Count, _numbers.Count ); i++ )
		{
			var known = i < _numbers.Count ? _numbers[i] : null;
			if ( i < cells.Count )
			{
				Text( ref known, $"Order mark {i + 1}", (i + 1).ToString(), WaterMark.At( Zone, cells[i].X, cells[i].Y ), 9f, new Color( 3f, 3f, 3f ), 350f );
				if ( i == _numbers.Count )
				{
					_numbers.Add( known );
				}
			}
			else
			{
				known.Enabled = false;
			}
		}
	}

	/// <summary>A torpedo stopped at <paramref name="hit"/>: a bar behind the hit, the cells it never reached dashed. Fades after a few seconds.</summary>
	public void ShowStop( FleetOrder order, Coord hit, IReadOnlyList<Coord> unreached )
	{
		ClearStop();
		var along = WaterMark.Along( order.Rotation );
		var bar = WaterMark.Create( Zone, "Torpedo stop" );
		bar.Show( MarkShape.Bar, hit.X - (along.y * 0.5f), hit.Y - (along.x * 0.5f), Brass, order.Rotation );
		_stop.Add( bar );
		foreach ( var c in unreached )
		{
			var mark = WaterMark.Create( Zone, $"Not reached {c}" );
			mark.Show( MarkShape.Dashed, c.X, c.Y, Brass );
			_stop.Add( mark );
		}

		Text( ref _stopText, "Torpedo stop text", Schiffe.UI.Loc.T( "order.aim.stopped" ), WaterMark.At( Zone, hit.X - along.y, hit.Y - along.x ), 5.5f, Brass );
		_stopAge = 0f;
	}

	/// <summary>Frames a scanned area with the number of ship cells in it that are not hit yet; 0 is shown too (empty water is worth knowing). Without cells the frame goes.</summary>
	public void ShowScan( IReadOnlyList<Coord> cells, int left )
	{
		_scanLeft = left;
		if ( cells.Count == 0 )
		{
			_scan?.Hide();
			Text( ref _scanText, "", null, default, 1f, default );
			return;
		}

		var (cx, cy, w, h) = Bounds( cells );
		_scan ??= WaterMark.Create( Zone, "Scan frame" );
		_scan.Show( MarkShape.Frame, cx, cy, Brass, 0, w, h );
		Text( ref _scanText, "Scan count", left.ToString(), WaterMark.At( Zone, cx, cy ), 13f, Brass );
	}

	/// <summary>
	/// The answer to a ping: the cells of which at least one holds a ship, as one outlined area (none if nothing was heard; the message says how
	/// far it is). Null takes it away.
	/// </summary>
	public void ShowEcho( SonarEcho echo )
	{
		ShowArea( _echo, "Echo", echo?.Ring ?? System.Array.Empty<Coord>(), Brass );
	}

	/// <summary>A breathing frame around the cells the tutorial asks for, in the colour of its card. Call it every frame; null or empty hides it.</summary>
	public void ShowGuide( IReadOnlyList<Coord> cells )
	{
		if ( cells is not { Count: > 0 } )
		{
			_guide?.Hide();
			return;
		}

		var (cx, cy, w, h) = Bounds( cells );
		_guide ??= WaterMark.Create( Zone, "Guide frame" );
		_guide.Show( MarkShape.Frame, cx, cy, GuideColour * (0.8f + (0.2f * MathF.Sin( Time.Now * 4f ))), 0, w, h );
	}

	/// <summary>The number on the scan frame, or -1 without a scan (checks).</summary>
	public int ScanLeft => _scanLeft;

	/// <summary>A point <paramref name="outside"/> cells before the first cell of the order's line, in cell units.</summary>
	public (float Column, float Row) EdgePoint( FleetOrder order, float outside ) => (order.Rotation & 3) switch
	{
		0 => (-outside, order.Aim.Y),
		1 => (order.Aim.X, -outside),
		2 => (Zone.Columns - 1 + outside, order.Aim.Y),
		_ => (order.Aim.X, Zone.Rows - 1 + outside),
	};

	protected override void OnUpdate()
	{
		if ( _rings is { Count: > 0 } )
		{
			_pingAge += Time.Delta;
			RunPing();
		}

		if ( _stopAge < 0f )
		{
			return;
		}

		_stopAge += Time.Delta;
		var alpha = System.Math.Clamp( 1f - ((_stopAge - StopHold) / StopFade), 0f, 1f );
		_stop.ForEach( m => m.Color = Brass.WithAlpha( alpha ) );
		_stopText.Color = Brass.WithAlpha( alpha );
		if ( alpha <= 0f )
		{
			ClearStop();
		}
	}

	private void ClearStop()
	{
		_stop.ForEach( m => m.GameObject.Destroy() );
		_stop.Clear();
		_stopAge = -1f;
		if ( _stopText is not null )
		{
			_stopText.Enabled = false;
		}
	}

	// The marks lie under the sea fog, which takes most of their light: brighter than white where it is thin, readable where it is thick.
	private static Color Bright( Color c ) => new( c.r * 2.4f, c.g * 2.4f, c.b * 2.4f, 1f );

	// The part of the grid within a distance of a cell.
	private (float X, float Y, int W, int H) Around( Coord c, int range )
	{
		int x0 = System.Math.Max( 0, c.X - range ), x1 = System.Math.Min( Zone.Columns - 1, c.X + range );
		int y0 = System.Math.Max( 0, c.Y - range ), y1 = System.Math.Min( Zone.Rows - 1, c.Y + range );
		return ((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, x1 - x0 + 1, y1 - y0 + 1);
	}

	internal static (float X, float Y, int W, int H) Bounds( IReadOnlyList<Coord> cells )
	{
		int x0 = cells.Min( c => c.X ), x1 = cells.Max( c => c.X ), y0 = cells.Min( c => c.Y ), y1 = cells.Max( c => c.Y );
		return ((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, x1 - x0 + 1, y1 - y0 + 1);
	}

	private void Text( ref TextRenderer text, string name, string value, Vector3 at, float scale, Color color, float height = 1100f )
	{
		if ( value is null )
		{
			if ( text is not null )
			{
				text.Enabled = false;
			}

			return;
		}

		if ( text is null )
		{
			var go = new GameObject( true, name );
			go.Parent = GameObject;
			text = go.AddComponent<TextRenderer>();
			text.FontSize = 64;
			text.FontWeight = 800;
			text.Billboard = TextRenderer.BillboardMode.Always;
			text.HorizontalAlignment = TextRenderer.HAlignment.Center;
		}

		text.Enabled = true;
		text.Text = value;
		text.Scale = scale;
		text.Color = color;
		text.WorldPosition = at + new Vector3( 0, 0, height );
	}
}
