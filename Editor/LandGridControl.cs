using Schiffe.Core.Grid;
using Schiffe.Data;

namespace Schiffe.EditorTools;

/// <summary>
/// Grid painter for <see cref="MapResource.Land"/>: shows the map as a grid and toggles land cells on click.
/// Dragging paints: the first cell clicked decides whether the stroke adds land or water.
/// </summary>
[CustomEditor( typeof( string ), NamedEditor = "schiffe.landgrid" )]
public sealed class LandGridControl : ControlWidget
{
	private const float CellSize = 26f;
	private const float Margin = 18f;

	private bool _dragging;
	private bool _paintLand;
	private Coord _lastCell = new( -1, -1 );

	public LandGridControl( SerializedProperty property ) : base( property )
	{
		Cursor = CursorShape.Finger;
		MouseTracking = true;
		UpdateSize();
	}

	public override bool IsWideMode => true;

	public override bool IncludeLabel => false;

	private MapResource Map => SerializedProperty.Parent?.Targets.FirstOrDefault() as MapResource;

	private int GridWidth => Map?.Width ?? 10;

	private int GridHeight => Map?.Height ?? 10;

	private void UpdateSize()
	{
		MinimumSize = new Vector2( (GridWidth * CellSize) + (Margin * 2), (GridHeight * CellSize) + (Margin * 2) + 18f );
	}

	protected override void OnPaint()
	{
		UpdateSize();
		var land = LandMask.Parse( GridWidth, GridHeight, SerializedProperty.GetValue<string>() );
		var set = new HashSet<Coord>( land );

		Paint.ClearPen();
		Paint.SetBrush( Theme.ControlBackground );
		Paint.DrawRect( LocalRect, 4 );

		for ( var y = 0; y < GridHeight; y++ )
		{
			for ( var x = 0; x < GridWidth; x++ )
			{
				var rect = CellRect( x, y );
				var isLand = set.Contains( new Coord( x, y ) );
				Paint.SetBrushAndPen( isLand ? new Color( 0.76f, 0.66f, 0.42f ) : new Color( 0.11f, 0.30f, 0.45f ), Color.White.WithAlpha( 0.25f ), 1 );
				Paint.DrawRect( rect );
			}
		}

		Paint.SetPen( Theme.TextControl.WithAlpha( 0.8f ) );
		Paint.SetDefaultFont( 7 );
		for ( var x = 0; x < GridWidth; x++ )
		{
			Paint.DrawText( CellRect( x, -1 ), ((char)('A' + x)).ToString(), TextFlag.Center );
		}

		for ( var y = 0; y < GridHeight; y++ )
		{
			Paint.DrawText( new Rect( 0, Margin + (y * CellSize), Margin, CellSize ), (y + 1).ToString(), TextFlag.Center );
		}

		Paint.DrawText( new Rect( Margin, Margin + (GridHeight * CellSize) + 2, GridWidth * CellSize, 14 ),
			$"{land.Count} land / {(GridWidth * GridHeight) - land.Count} water cells (click or drag to paint)", TextFlag.LeftCenter );
	}

	private Rect CellRect( int x, int y ) => new( Margin + (x * CellSize), Margin + (y * CellSize), CellSize, CellSize );

	private bool TryCellAt( Vector2 pos, out Coord cell )
	{
		var x = (int)System.MathF.Floor( (pos.x - Margin) / CellSize );
		var y = (int)System.MathF.Floor( (pos.y - Margin) / CellSize );
		cell = new Coord( x, y );
		return x >= 0 && y >= 0 && x < GridWidth && y < GridHeight;
	}

	protected override void OnMousePress( MouseEvent e )
	{
		if ( !e.LeftMouseButton || !TryCellAt( e.LocalPosition, out var cell ) )
		{
			base.OnMousePress( e );
			return;
		}

		var land = new HashSet<Coord>( LandMask.Parse( GridWidth, GridHeight, SerializedProperty.GetValue<string>() ) );
		_paintLand = !land.Contains( cell );
		_dragging = true;
		SerializedProperty.Parent?.NoteStartEdit( SerializedProperty );
		Apply( cell );
		e.Accepted = true;
	}

	protected override void OnMouseMove( MouseEvent e )
	{
		base.OnMouseMove( e );
		if ( _dragging && TryCellAt( e.LocalPosition, out var cell ) )
		{
			Apply( cell );
		}
	}

	protected override void OnMouseReleased( MouseEvent e )
	{
		base.OnMouseReleased( e );
		if ( _dragging )
		{
			_dragging = false;
			_lastCell = new Coord( -1, -1 );
			SerializedProperty.Parent?.NoteFinishEdit( SerializedProperty );
		}
	}

	private void Apply( Coord cell )
	{
		if ( cell == _lastCell )
		{
			return;
		}

		_lastCell = cell;
		var land = new HashSet<Coord>( LandMask.Parse( GridWidth, GridHeight, SerializedProperty.GetValue<string>() ) );
		if ( _paintLand ? !land.Add( cell ) : !land.Remove( cell ) )
		{
			return;
		}

		SerializedProperty.SetValue( LandMask.Format( GridWidth, GridHeight, land ) );
		Update();
	}
}
