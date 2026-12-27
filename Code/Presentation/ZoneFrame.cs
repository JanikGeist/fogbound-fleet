using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>
/// One sea zone's frame of reference: where its cells are in the world. The <b>only</b> place that converts between
/// <see cref="Coord"/> and world positions (architecture §5.3); the math itself is <see cref="ZoneGridMath"/>.
/// The zone centre is this GameObject's world position; zones are not rotated (both share one orientation, GDD §9).
/// </summary>
public sealed class ZoneFrame : Component
{
	/// <summary>Cells along the letter axis.</summary>
	[Property] public int Columns { get; set; } = 10;

	/// <summary>Cells along the number axis.</summary>
	[Property] public int Rows { get; set; } = 10;

	/// <summary>Cell edge in world units (1,600 = 40 m, ADR-0005).</summary>
	[Property] public float CellSize { get; set; } = 1600f;

	/// <summary>The grid math for the current size.</summary>
	public ZoneGridMath GridMath => new( Columns, Rows, CellSize );

	/// <summary>Zone extent in world units (X along rows, Y along columns).</summary>
	public Vector2 Extent => new( Rows * CellSize, Columns * CellSize );

	/// <summary>World position of a cell centre at water level.</summary>
	public Vector3 CellCentre( Coord c )
	{
		var (x, y) = GridMath.CellCentre( c );
		return WorldPosition + new Vector3( x, y, 0 );
	}

	/// <summary>World centre of a ship lying on <paramref name="origin"/> and the following cells.</summary>
	public Vector3 ShipCentre( Coord origin, Orientation orientation, int length )
	{
		var end = orientation == Orientation.Horizontal ? origin.Offset( length - 1, 0 ) : origin.Offset( 0, length - 1 );
		return (CellCentre( origin ) + CellCentre( end )) * 0.5f;
	}

	/// <summary>Yaw (degrees) of a ship's bow: horizontal ships point to the right (−Y), vertical ones away from the camera (+X).</summary>
	public static float ShipYaw( Orientation orientation ) => orientation == Orientation.Horizontal ? -90f : 0f;

	/// <summary>The cell under a world position (projected onto the zone plane), if it is inside the zone.</summary>
	public bool TryWorldToCell( Vector3 world, out Coord cell )
	{
		var local = world - WorldPosition;
		return GridMath.TryCellAt( local.x, local.y, out cell );
	}

	/// <summary>Intersects a ray with the zone's water plane and returns the cell hit, if any.</summary>
	public bool TryRayToCell( Ray ray, out Coord cell )
	{
		cell = default;
		var dz = ray.Forward.z;
		if ( dz > -0.0001f )
		{
			return false;
		}

		var t = (WorldPosition.z - ray.Position.z) / dz;
		return t > 0 && TryWorldToCell( ray.Position + (ray.Forward * t), out cell );
	}

	protected override void DrawGizmos()
	{
		var e = Extent;
		Gizmo.Draw.Color = Color.Cyan.WithAlpha( 0.5f );
		Gizmo.Draw.LineBBox( new BBox( new Vector3( -e.x * 0.5f, -e.y * 0.5f, 0 ), new Vector3( e.x * 0.5f, e.y * 0.5f, 10 ) ) );
	}
}
