#nullable enable

using System;
using System.Collections.Generic;

namespace Schiffe.Presentation;

/// <summary>
/// The sea as the engine's water mesh draws it for one camera, engine-free (engine 26.12.18, WaterBody.MeshDetail.cs and the
/// clipmap part of water.shader_ocean.shader). The mesh is a clipmap of square levels around the camera whose cells double per
/// level, and whose base cell grows with the camera's height: from the tactical camera (about 24,000 inches up) every cell is
/// 1,024 inches wide. Waves shorter than about four cells fade out of such a mesh, and the long ones are cut into facets, so the
/// drawn water differs from <see cref="OceanMath.Sea.Height"/> by hundreds of inches. Small floats (the grid's beads and buoys)
/// sit on this surface instead, or the drawn water swallows them.
/// <para><see cref="SetView"/> once per frame, then <see cref="Height"/> per point. Vertices are cached while the sea and the
/// view stay the same, so floats sharing a cell share its work.</para>
/// </summary>
public sealed class WaterMesh
{
	/// <summary>Where the shader starts and ends fading a component out of the mesh, in radians per cell (WATER_MESH_FADE).</summary>
	public const float FadeStart = 1.5708f;

	/// <summary>See <see cref="FadeStart"/>.</summary>
	public const float FadeEnd = 3.1416f;

	private const int MaxLevels = 20;
	private const float ShiftHysteresis = 0.2f;

	private readonly Dictionary<(int Level, int X, int Y), (float RestX, float RestY, float X, float Y, float Z)> _vertices = new();
	private OceanMath.SeaState _cachedState;
	private int _quality = -1;
	private int _shift = -1;
	private float _cameraX;
	private float _cameraY;

	/// <summary>Cells across the finest level's half-width × 2 (16 at low quality, 64 at great).</summary>
	public int Cells { get; private set; } = 64;

	/// <summary>Width of the finest level's cells in inches.</summary>
	public float BaseCell { get; private set; } = 4f;

	/// <summary>How much of a component a mesh vertex keeps (1 = all, 0 = faded out), from its phase change across the cell.</summary>
	public static float Resolved( float radiansPerCell )
	{
		var t = Math.Clamp( (radiansPerCell - FadeStart) / (FadeEnd - FadeStart), 0f, 1f );
		return 1f - (t * t * (3f - (2f * t)));
	}

	/// <summary>
	/// The camera the mesh is laid out around, in water-surface coordinates (<paramref name="height"/> above the surface), and the
	/// engine's mesh quality (r.water.detail, 0..2). The base cell keeps its size near a boundary as the engine does.
	/// </summary>
	public void SetView( int quality, float x, float y, float height )
	{
		quality = Math.Clamp( quality, 0, 2 );
		var cells = 16 << quality;
		var baseCell = (float)(16 >> quality);
		if ( quality != _quality )
		{
			_shift = -1;
		}

		var octaves = MathF.Log2( MathF.Max( MathF.Abs( height ), 1f ) / (cells / 2 * baseCell) );
		var shift = Math.Clamp( (int)MathF.Ceiling( octaves ), 0, 30 );
		if ( _shift >= 0 && octaves > _shift - 1 - ShiftHysteresis && octaves <= _shift + ShiftHysteresis )
		{
			shift = _shift;
		}

		var cell = baseCell * MathF.Pow( 2f, shift );
		if ( quality != _quality || shift != _shift || x != _cameraX || y != _cameraY )
		{
			_vertices.Clear();
		}

		(_quality, _shift, Cells, BaseCell, _cameraX, _cameraY) = (quality, shift, cells, cell, x, y);
	}

	/// <summary>
	/// Height of the drawn surface above the surface point (<paramref name="x"/>, <paramref name="y"/>) and the facet's normal
	/// (z up). Walks the mesh's triangles, displaced by the sea, to the one over the point.
	/// </summary>
	public float Height( OceanMath.Sea sea, float x, float y, out float nx, out float ny, out float nz )
	{
		nx = ny = 0f;
		nz = 1f;
		if ( !(sea.State.Height > 0f) )
		{
			return 0f;
		}

		if ( sea.State != _cachedState )
		{
			_vertices.Clear();
			_cachedState = sea.State;
		}

		// The rest point the waves carry here, roughly (two fixed-point steps): enough to pick the level and the first cell.
		float rx = x, ry = y;
		for ( var i = 0; i < 2; i++ )
		{
			sea.Evaluate( rx, ry, BaseCell, out var ox, out var oy, out _, out _, out _, out _ );
			(rx, ry) = (x - ox, y - oy);
		}

		var level = Level( rx, ry );
		var cell = Cell( level );
		var cx = (int)MathF.Floor( rx / cell );
		var cy = (int)MathF.Floor( ry / cell );

		var best = float.MaxValue;
		var bestZ = 0f;
		for ( var step = 0; step < 24; step++ )
		{
			// Two triangles per cell, split along (x + 1, y) – (x, y + 1) as the engine's index buffer.
			var v00 = Vertex( sea, level, cx, cy );
			var v10 = Vertex( sea, level, cx + 1, cy );
			var v01 = Vertex( sea, level, cx, cy + 1 );
			var v11 = Vertex( sea, level, cx + 1, cy + 1 );

			var inA = Barycentric( x, y, v00, v10, v01, out var a0, out var a1, out var a2 );
			if ( inA && a0 >= -1e-4f && a1 >= -1e-4f && a2 >= -1e-4f )
			{
				return Surface( v00, v10, v01, a0, a1, a2, out nx, out ny, out nz );
			}

			var inB = Barycentric( x, y, v10, v11, v01, out var b0, out var b1, out var b2 );
			if ( inB && b0 >= -1e-4f && b1 >= -1e-4f && b2 >= -1e-4f )
			{
				return Surface( v10, v11, v01, b0, b1, b2, out nx, out ny, out nz );
			}

			// Not here: keep the nearest guess, step across the edge the point lies beyond.
			if ( inA && -MathF.Min( a0, MathF.Min( a1, a2 ) ) is var missA && missA < best )
			{
				best = missA;
				bestZ = Surface( v00, v10, v01, Math.Max( a0, 0f ), Math.Max( a1, 0f ), Math.Max( a2, 0f ), out nx, out ny, out nz );
			}

			if ( inB && -MathF.Min( b0, MathF.Min( b1, b2 ) ) is var missB && missB < best )
			{
				best = missB;
				bestZ = Surface( v10, v11, v01, Math.Max( b0, 0f ), Math.Max( b1, 0f ), Math.Max( b2, 0f ), out nx, out ny, out nz );
			}

			if ( inA && a0 >= 0f )
			{
				// Beyond the left edge (v00–v01) or the near edge (v00–v10).
				cx += a1 < a2 ? -1 : 0;
				cy += a1 < a2 ? 0 : -1;
			}
			else if ( inB )
			{
				// Beyond the right edge (v10–v11) or the far edge (v11–v01).
				cx += b2 < b0 ? 1 : 0;
				cy += b2 < b0 ? 0 : 1;
			}
			else
			{
				// Degenerate cell (collapsed onto a level boundary): step towards the point.
				var mx = (v00.X + v11.X) * 0.5f;
				var my = (v00.Y + v11.Y) * 0.5f;
				if ( MathF.Abs( x - mx ) > MathF.Abs( y - my ) )
				{
					cx += x > mx ? 1 : -1;
				}
				else
				{
					cy += y > my ? 1 : -1;
				}
			}
		}

		return best < float.MaxValue ? bestZ : sea.Height( x, y );
	}

	private float Cell( int level ) => BaseCell * MathF.Pow( 2f, level );

	private (float X, float Y) Centre( float cell ) => (MathF.Round( _cameraX / (cell * 2f) ) * cell * 2f, MathF.Round( _cameraY / (cell * 2f) ) * cell * 2f);

	private float HoleHalf( float cell ) => ((Cells / 4) + 1) * cell;

	/// <summary>The finest level that draws a rest point: the one inside whose parent's hole it lies.</summary>
	private int Level( float rx, float ry )
	{
		for ( var level = 0; level < MaxLevels - 1; level++ )
		{
			var parent = Cell( level + 1 );
			var (px, py) = Centre( parent );
			var hole = HoleHalf( parent );
			if ( MathF.Abs( rx - px ) <= hole && MathF.Abs( ry - py ) <= hole )
			{
				return level;
			}
		}

		return MaxLevels - 1;
	}

	/// <summary>A mesh vertex at grid index (<paramref name="ix"/>, <paramref name="iy"/>) of a level: merged towards its even
	/// neighbour near the level's edge (the morph), clamped into the parent's hole, displaced with the waves its footprint keeps.</summary>
	private (float RestX, float RestY, float X, float Y, float Z) Vertex( OceanMath.Sea sea, int level, int ix, int iy )
	{
		if ( _vertices.TryGetValue( (level, ix, iy), out var cached ) )
		{
			return cached;
		}

		var cell = Cell( level );
		float px = ix * cell, py = iy * cell;
		var morph = 0f;
		if ( level < MaxLevels - 1 )
		{
			var range = Cells / 8f;
			var distance = MathF.Max( MathF.Abs( px - _cameraX ), MathF.Abs( py - _cameraY ) ) / cell;
			morph = Math.Clamp( (distance - ((Cells * 0.5f) - range)) / range, 0f, 1f );
			px -= (ix & 1) * cell * morph;
			py -= (iy & 1) * cell * morph;

			var (cx, cy) = Centre( cell * 2f );
			var hole = HoleHalf( cell * 2f );
			px = Math.Clamp( px, cx - hole, cx + hole );
			py = Math.Clamp( py, cy - hole, cy + hole );
		}

		sea.Evaluate( px, py, cell * (1f + morph), out var ox, out var oy, out var oz, out _, out _, out _ );
		var v = (px, py, px + ox, py + oy, oz);
		_vertices[(level, ix, iy)] = v;
		return v;
	}

	private static bool Barycentric( float x, float y, (float RestX, float RestY, float X, float Y, float Z) a,
		(float RestX, float RestY, float X, float Y, float Z) b, (float RestX, float RestY, float X, float Y, float Z) c,
		out float wa, out float wb, out float wc )
	{
		float e1x = b.X - a.X, e1y = b.Y - a.Y, e2x = c.X - a.X, e2y = c.Y - a.Y;
		var det = (e1x * e2y) - (e2x * e1y);
		if ( MathF.Abs( det ) < 1e-3f )
		{
			wa = wb = wc = 0f;
			return false;
		}

		float dx = x - a.X, dy = y - a.Y;
		wb = ((dx * e2y) - (e2x * dy)) / det;
		wc = ((e1x * dy) - (dx * e1y)) / det;
		wa = 1f - wb - wc;
		return true;
	}

	private static float Surface( (float RestX, float RestY, float X, float Y, float Z) a, (float RestX, float RestY, float X, float Y, float Z) b,
		(float RestX, float RestY, float X, float Y, float Z) c, float wa, float wb, float wc, out float nx, out float ny, out float nz )
	{
		float e1x = b.X - a.X, e1y = b.Y - a.Y, e1z = b.Z - a.Z, e2x = c.X - a.X, e2y = c.Y - a.Y, e2z = c.Z - a.Z;
		nx = (e1y * e2z) - (e1z * e2y);
		ny = (e1z * e2x) - (e1x * e2z);
		nz = (e1x * e2y) - (e1y * e2x);
		var length = MathF.Sqrt( (nx * nx) + (ny * ny) + (nz * nz) );
		var sign = nz < 0f ? -1f : 1f;
		if ( length > 1e-6f )
		{
			(nx, ny, nz) = (nx * sign / length, ny * sign / length, nz * sign / length);
		}
		else
		{
			(nx, ny, nz) = (0f, 0f, 1f);
		}

		var sum = MathF.Max( wa + wb + wc, 1e-6f );
		return ((a.Z * wa) + (b.Z * wb) + (c.Z * wc)) / sum;
	}
}
