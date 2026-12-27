#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>
/// The shape of a map's islands, engine-free so it is unit tested (<c>IslandShapeTests</c>). Everything is in <b>cell space</b>:
/// <c>col</c> and <c>row</c> are fractional cell coordinates (cell (i, j) covers [i, i+1] × [j, j+1]); heights are in world units.
/// The land cells are the footprint (PoC finding F6): the signed distance says how far a point lies inside it, and the height
/// profile keeps land above the water only inside the footprint (≤ 0.02 cell of beach beyond it), with the rest of the slope below sea level.
/// </summary>
public sealed class IslandShape
{
	/// <summary>Depth the sea floor around an island is modelled at (hidden below the water).</summary>
	public const float Floor = -300f;

	/// <summary>
	/// Height of the ground at the coastline (world units above the still sea): low, so the swell washes up the beach and drains
	/// again (the ocean shader's surf follows it) while the beach behind still rises to 50 units.
	/// </summary>
	public const float ShoreHeight = 8f;

	/// <summary>How far outside the footprint the slope reaches, in cells.</summary>
	public const float Skirt = 0.25f;

	/// <summary>How far from the coast the islands still shelter the sea, in cells.</summary>
	public const float ShelterReach = 1.5f;

	/// <summary>World units <see cref="Shelter"/> falls per cell past the foot of the slope.</summary>
	public const float ShelterFall = 4000f;

	private readonly GridShape _grid;
	private readonly int[,] _clusterOf;
	private readonly Profile[] _profiles;
	private readonly List<List<Coord>> _cells;
	private readonly bool[] _floes;

	/// <summary>Creates the shape of <paramref name="grid"/>'s land. <paramref name="reef"/> makes it a low ring reef, <paramref name="ice"/> icebergs.</summary>
	public IslandShape( GridShape grid, bool reef, int seed = 0, bool ice = false )
	{
		_grid = grid;
		Reef = reef;
		Ice = ice;
		Seed = seed;
		BeachWidth = reef ? 0.2f : 0.12f;

		// Every island gets its own character (height, summits, crags, sea cliffs), so no two read alike.
		_clusterOf = new int[grid.Width, grid.Height];
		var clusters = _cells = Clusters();
		_profiles = new Profile[clusters.Count];
		_floes = new bool[clusters.Count];
		var singles = 0;
		for ( var k = 0; k < clusters.Count; k++ )
		{
			foreach ( var c in clusters[k] )
			{
				_clusterOf[c.X, c.Y] = k;
			}

			_profiles[k] = Profile.Of( clusters[k], seed );
			_floes[k] = clusters[k].Count == 1 && singles++ % 2 == 1;
		}
	}

	// The character of one island: how tall it is, where its summits stand, how craggy it is and how much of its coast is cliff.
	private readonly struct Profile
	{
		public float Scale { get; init; }
		public float PeakCol { get; init; }
		public float PeakRow { get; init; }
		public float PeakRadius { get; init; }
		public float SecondCol { get; init; }
		public float SecondRow { get; init; }
		public float SecondRadius { get; init; }
		public float SecondWeight { get; init; }
		public float Crag { get; init; }
		public float CliffBias { get; init; }
		public float Terraces { get; init; }
		public float Offset { get; init; }

		public static Profile Of( List<Coord> cells, int seed )
		{
			var first = cells[0];
			float H( int salt ) => Hash01( first.X + (salt * 17), first.Y - (salt * 31), seed + 101 );
			var size = cells.Count;
			var a = cells[(int)(H( 1 ) * size) % size];
			var b = cells[(int)(H( 2 ) * size) % size];
			var radius = 0.75f + (0.3f * MathF.Sqrt( size ));
			return new Profile
			{
				// Islands of one map range from low skerries to a high rock; larger islands lean higher.
				Scale = (0.45f + (0.8f * H( 3 ))) * (0.82f + (0.09f * Math.Min( size, 4 ))),
				PeakCol = a.X + 0.25f + (0.5f * H( 4 )),
				PeakRow = a.Y + 0.25f + (0.5f * H( 5 )),
				PeakRadius = radius * (0.8f + (0.4f * H( 6 ))),
				SecondCol = b.X + 0.2f + (0.6f * H( 7 )),
				SecondRow = b.Y + 0.2f + (0.6f * H( 8 )),
				SecondRadius = radius * (0.5f + (0.3f * H( 9 ))),
				SecondWeight = size > 1 ? 0.45f + (0.4f * H( 10 )) : 0f,
				Crag = H( 11 ),
				CliffBias = -0.22f + (0.4f * H( 12 )),
				Terraces = H( 13 ) > 0.55f ? 0.5f + H( 14 ) : 0f,
				Offset = H( 15 ) * 50f,
			};
		}
	}

	/// <summary>True for the Atoll's low reef.</summary>
	public bool Reef { get; }

	/// <summary>True for icebergs.</summary>
	public bool Ice { get; }

	/// <summary>Noise seed (the same map always gives the same islands).</summary>
	public int Seed { get; }

	/// <summary>Width of the sandy beach inside the footprint, in cells.</summary>
	public float BeachWidth { get; }

	/// <summary>The grid the shape reads.</summary>
	public GridShape Grid => _grid;

	/// <summary>Index of the island (in <see cref="Clusters"/> order) the cell belongs to, or -1 for water.</summary>
	public int ClusterAt( int col, int row ) => IsLand( col, row ) ? _clusterOf[col, row] : -1;

	/// <summary>True if the cell is land (outside the grid counts as water).</summary>
	public bool IsLand( int col, int row ) => _grid.Contains( new Coord( col, row ) ) && _grid.IsLand( new Coord( col, row ) );

	/// <summary>
	/// Signed distance to the land footprint's coast in cells: positive inside land (at most 1), negative in water. Exact within two
	/// cells of land; farther out it is capped near -2.5 (nothing is drawn there).
	/// </summary>
	public float Signed( float col, float row )
	{
		// The coast sits a little inside the footprint (0.1 cell, wobbling by ±0.06), and convex corners are rounded.
		return Raw( col, row ) - CoastInset + ((Value( col * 2.7f, row * 2.7f ) - 0.5f) * 0.12f);
	}

	/// <summary>How far inside the footprint the coastline runs, in cells (the beach and shallows start there).</summary>
	public const float CoastInset = 0.1f;

	/// <summary>Radius in cells the convex corners of the footprint are rounded with (before the coast inset).</summary>
	public const float CornerRadius = 0.4f;

	private float Raw( float col, float row )
	{
		int ci = (int)MathF.Floor( col ), cj = (int)MathF.Floor( row );
		if ( IsLand( ci, cj ) )
		{
			var fx = col - ci;
			var fy = row - cj;

			// Distance to the nearest water cell (outside the grid counts as water), capped at 1: exact, so the field is continuous
			// across the cells of one island and concave notches come out round by themselves.
			var d = 1f;
			for ( var j = cj - 2; j <= cj + 2; j++ )
			{
				for ( var i = ci - 2; i <= ci + 2; i++ )
				{
					if ( IsLand( i, j ) )
					{
						continue;
					}

					var dx = MathF.Max( MathF.Max( i - col, col - (i + 1) ), 0f );
					var dy = MathF.Max( MathF.Max( j - row, row - (j + 1) ), 0f );
					d = MathF.Min( d, MathF.Sqrt( (dx * dx) + (dy * dy) ) );
				}
			}

			// Convex corners (both orthogonal neighbours water) are rounded with radius CornerRadius, so a lone cell or the end of a
			// strip reads as a rock or an islet, not a tile. The water side below uses the same rounded box, so the field stays continuous.
			var sx = fx < 0.5f ? -1 : 1;
			var sy = fy < 0.5f ? -1 : 1;
			if ( !IsLand( ci + sx, cj ) && !IsLand( ci, cj + sy ) )
			{
				var ex = sx > 0 ? 1f - fx : fx;
				var ey = sy > 0 ? 1f - fy : fy;
				if ( ex < CornerRadius && ey < CornerRadius )
				{
					var ox = CornerRadius - ex;
					var oy = CornerRadius - ey;
					d = MathF.Min( d, CornerRadius - MathF.Sqrt( (ox * ox) + (oy * oy) ) );
				}
			}

			return d;
		}

		var best = 2.5f;
		for ( var j = cj - 2; j <= cj + 2; j++ )
		{
			for ( var i = ci - 2; i <= ci + 2; i++ )
			{
				if ( !IsLand( i, j ) )
				{
					continue;
				}

				best = MathF.Min( best, CellDistance( i, j, col, row ) );
			}
		}

		return -best;
	}

	// Distance from a point outside land cell (i, j) to it: a box whose corner on the point's side is rounded if it is convex.
	private float CellDistance( int i, int j, float col, float row )
	{
		var px = col - (i + 0.5f);
		var py = row - (j + 0.5f);
		var sx = px < 0f ? -1 : 1;
		var sy = py < 0f ? -1 : 1;
		var r = !IsLand( i + sx, j ) && !IsLand( i, j + sy ) ? CornerRadius : 0f;
		var qx = MathF.Abs( px ) - (0.5f - r);
		var qy = MathF.Abs( py ) - (0.5f - r);
		var ox = MathF.Max( qx, 0f );
		var oy = MathF.Max( qy, 0f );
		return MathF.Max( 0f, MathF.Sqrt( (ox * ox) + (oy * oy) ) + MathF.Min( MathF.Max( qx, qy ), 0f ) - r );
	}

	/// <summary>
	/// How enclosed a point is by land: the share of eight directions that meet a land cell within six cells (0..1). The atoll's
	/// lagoon is the water with land in most directions.
	/// </summary>
	public float Enclosure( float col, float row )
	{
		var hits = 0;
		for ( var k = 0; k < 8; k++ )
		{
			var a = MathF.Tau * k / 8f;
			float dx = MathF.Cos( a ), dy = MathF.Sin( a );
			for ( var s = 0.5f; s <= 6f; s += 0.5f )
			{
				if ( IsLand( (int)MathF.Floor( col + (dx * s) ), (int)MathF.Floor( row + (dy * s) ) ) )
				{
					hits++;
					break;
				}
			}
		}

		return hits / 8f;
	}

	/// <summary>
	/// The ground as the sea reads it (<c>ShoreFoam</c>): <see cref="Height"/> down to the foot of the slope, then falling evenly
	/// with the distance to the coast, so one height tells the sea both its depth and how far away the shore is.
	/// </summary>
	public float Shelter( float col, float row, float cellSize )
	{
		var d = Signed( col, row );
		return d < -Skirt ? Floor - ((-d - Skirt) * ShelterFall) : Height( col, row, cellSize );
	}

	/// <summary>
	/// Ground height at a point in world units above the sea (negative below it): a sloping skirt under the water, a sandy beach,
	/// then rock with noise and terraced cliffs (Rocks), a low crest (Reef) or an iceberg (Ice). <paramref name="cellSize"/> scales the heights.
	/// </summary>
	public float Height( float col, float row, float cellSize )
	{
		var d = Signed( col, row );
		if ( d < -Skirt )
		{
			return Floor;
		}

		if ( d <= 0f )
		{
			var t = Smooth( (d + Skirt) / Skirt );
			return Lerp( Floor, ShoreHeight, t );
		}

		if ( Ice )
		{
			return Iceberg( col, row, d, cellSize );
		}

		var n2 = Fbm( (col * 4.3f) + 9f, (row * 4.3f) + 3f );
		if ( Reef )
		{
			// A sandy crest rising from the shore (the motus are one cell wide, so d stays near 0.2), high enough that a storm swell
			// does not wash over it, with dunes along it and on each motu its own knoll of old coral rock (0.05 to 0.17 cell).
			var r = _profiles[_clusterOf[(int)MathF.Floor( col ), (int)MathF.Floor( row )]];
			var beachReef = ShoreHeight + ((50f - ShoreHeight) * Smooth( d / BeachWidth ));
			var inland = Smooth( (d - 0.03f) / 0.2f );
			var crest = cellSize * 0.06f * (0.7f + (0.6f * Fbm( col * 1.7f, row * 1.7f ))) * (0.75f + (0.25f * n2));
			var dunes = cellSize * 0.035f * Ridged( (col * 2.6f) + r.Offset, (row * 2.6f) - r.Offset );
			var knoll = cellSize * 0.085f * r.Scale * MathF.Max( Peak( col, row, r.PeakCol, r.PeakRow, r.PeakRadius * 0.6f ),
				r.SecondWeight * Peak( col, row, r.SecondCol, r.SecondRow, r.SecondRadius * 0.7f ) );
			return beachReef + (inland * (crest + dunes + knoll));
		}

		var p = _profiles[_clusterOf[(int)MathF.Floor( col ), (int)MathF.Floor( row )]];

		// Stretches of coast are sea cliff (no beach, a steep wall), others are beaches and coves; each island leans one way.
		var cliff = Smooth( (Fbm( (col * 0.8f) + 17f + p.Offset, (row * 0.8f) + 5f ) - 0.5f + p.CliffBias) / 0.12f );
		var beachWidth = MathF.Max( 0.015f, BeachWidth * (1f - cliff) * (0.45f + (0.8f * Fbm( (col * 1.9f) + 3f, (row * 1.9f) + p.Offset ))) );
		var beach = ShoreHeight + ((50f - ShoreHeight) * Smooth( d / beachWidth ));

		// A warped domain, so ridges and slopes bend instead of following the cell grid.
		var wx = col + ((Fbm( (col * 0.8f) + 3f, (row * 0.8f) + 7f + p.Offset ) - 0.5f) * 0.8f);
		var wy = row + ((Fbm( (col * 0.8f) + 11f + p.Offset, (row * 0.8f) + 2f ) - 0.5f) * 0.8f);
		var n = Fbm( wx * 1.7f, wy * 1.7f );

		// One or two summits per island, falling off towards the coast, plus craggy ridges and knuckles of rock.
		var summit = MathF.Max( Peak( wx, wy, p.PeakCol, p.PeakRow, p.PeakRadius ),
			p.SecondWeight * Peak( wx, wy, p.SecondCol, p.SecondRow, p.SecondRadius ) );
		var amplitude = cellSize * 0.15f * p.Scale;
		var rise = Smooth( (d - (beachWidth * 0.6f)) / Lerp( 0.3f, 0.05f, cliff ) );
		var mass = amplitude * (0.18f + (0.82f * summit)) * (0.7f + (0.6f * n));
		mass += amplitude * 0.55f * p.Crag * Ridged( (wx * 2.3f) + p.Offset, wy * 2.3f ) * Smooth( d / 0.3f );
		mass += amplitude * 0.3f * cliff; // a cliff stands up from the water even far from the summit
		mass += cellSize * 0.05f * Smooth( (n2 - 0.58f) / 0.22f ) * rise; // outcrops
		var z = beach + (rise * mass);
		return Lerp( z, Terrace( z, 40f ), Math.Clamp( p.Terraces, 0f, 1f ) );
	}

	// Ice, one island at a time. A floe is a flat sheet with low pressure ridges. An iceberg is a tilted slab of snow with walls that stand
	// up from a narrow ledge the sea has cut, a lower step where a piece broke off, and sharp pinnacles (pyramids of flat faces) near its
	// edges, so the middle of every cell stays flat enough to build on.
	private float Iceberg( float col, float row, float d, float cellSize )
	{
		var c = _clusterOf[(int)MathF.Floor( col ), (int)MathF.Floor( row )];
		var p = _profiles[c];
		var cells = _cells[c];
		float H( int salt ) => Hash01( c, salt, Seed + 211 );
		var ledge = ShoreHeight + (14f * Smooth( d / 0.03f ));
		var gully = 0.035f * Ridged( (col * 5f) + p.Offset, row * 5f ); // the edge is notched, not a smooth ring
		if ( IsFloe( c ) )
		{
			var ridge = Smooth( (Ridged( (col * 1.6f) + p.Offset, row * 1.6f ) - 0.72f) / 0.2f ) * Smooth( (d - 0.05f) / 0.1f );
			return Lerp( ledge, 44f + (16f * Fbm( col * 4f, row * 4f )) + (34f * ridge), Smooth( (d - 0.01f - gully) / 0.04f ) );
		}

		float mc = MathF.Floor( p.PeakCol ) + 0.5f, mr = MathF.Floor( p.PeakRow ) + 0.5f;
		var lean = H( 1 ) * MathF.Tau;
		var tilt = (0.04f + (0.12f * H( 2 ))) / cells.Count * (((col - mc) * MathF.Cos( lean )) + ((row - mr) * MathF.Sin( lean )));
		var top = 0.11f + (0.08f * H( 3 )) + tilt + (0.02f * Fbm( (col * 3f) + p.Offset, row * 3f ));
		var broken = H( 4 ) * MathF.Tau;
		var side = ((col - mc) * MathF.Cos( broken )) + ((row - mr) * MathF.Sin( broken )) + (0.08f * (Fbm( col * 5f, row * 5f ) - 0.5f));
		top *= 1f - (0.45f * Smooth( (side - 0.2f) / 0.05f ));

		for ( var n = 0; n < cells.Count; n++ )
		{
			var at = H( 30 + n ) * MathF.Tau;
			var pc = cells[n].X + 0.5f + (0.28f * MathF.Cos( at ));
			var pr = cells[n].Y + 0.5f + (0.28f * MathF.Sin( at ));
			var face = 0f;
			for ( var k = 0; k < 5; k++ )
			{
				var a = MathF.Tau * (k + (0.5f * H( 40 + (n * 10) + k ))) / 5f;
				face = MathF.Max( face, (((col - pc) * MathF.Cos( a )) + ((row - pr) * MathF.Sin( a ))) * (0.8f + (0.7f * H( 80 + (n * 10) + k ))) );
			}

			top = MathF.Max( top, 0.24f + (0.14f * H( 60 + n )) - face );
		}

		return Lerp( ledge, cellSize * MathF.Max( top, 0.05f ), Smooth( (d - 0.025f - gully) / 0.07f ) );
	}

	/// <summary>True if an island (index in <see cref="Clusters"/>) is a flat floe: every other single cell. The rest are icebergs.</summary>
	public bool IsFloe( int cluster ) => Ice && _floes[cluster];

	// A rounded summit: 1 at the peak, 0 at the radius (cells).
	private static float Peak( float col, float row, float peakCol, float peakRow, float radius )
	{
		var dx = col - peakCol;
		var dy = row - peakRow;
		var t = 1f - (MathF.Sqrt( (dx * dx) + (dy * dy) ) / radius);
		return t <= 0f ? 0f : Smooth( t );
	}

	/// <summary>Ridged 0..1 noise (sharp crests along the noise's mid-line), for craggy ridges.</summary>
	public float Ridged( float x, float y )
	{
		float R( float v ) => (1f - MathF.Abs( (2f * v) - 1f )) * (1f - MathF.Abs( (2f * v) - 1f ));
		return (R( Value( x, y ) ) * 0.6f) + (R( Value( (x * 2.2f) + 5f, (y * 2.2f) + 1f ) ) * 0.3f) + (R( Value( x * 4.6f, y * 4.6f ) ) * 0.1f);
	}

	/// <summary>Smooth 0..1 value noise sum (3 octaves) that is the same for the same seed.</summary>
	public float Fbm( float x, float y )
		=> ((Value( x, y ) * 0.55f) + (Value( x * 2.1f, y * 2.1f ) * 0.3f) + (Value( x * 4.3f, y * 4.3f ) * 0.15f));

	/// <summary>Connected islands (4-neighbour clusters of land cells), in scan order.</summary>
	public List<List<Coord>> Clusters()
	{
		var seen = new HashSet<Coord>();
		var result = new List<List<Coord>>();
		for ( var y = 0; y < _grid.Height; y++ )
		{
			for ( var x = 0; x < _grid.Width; x++ )
			{
				var start = new Coord( x, y );
				if ( !_grid.IsLand( start ) || !seen.Add( start ) )
				{
					continue;
				}

				var cluster = new List<Coord>();
				var stack = new Stack<Coord>();
				stack.Push( start );
				while ( stack.Count > 0 )
				{
					var c = stack.Pop();
					cluster.Add( c );
					foreach ( var n in new[] { c.Offset( 1, 0 ), c.Offset( -1, 0 ), c.Offset( 0, 1 ), c.Offset( 0, -1 ) } )
					{
						if ( _grid.Contains( n ) && _grid.IsLand( n ) && seen.Add( n ) )
						{
							stack.Push( n );
						}
					}
				}

				result.Add( cluster );
			}
		}

		return result;
	}

	/// <summary>A stable 0..1 value per integer pair and salt (decisions such as where a tree stands).</summary>
	public static float Hash01( int x, int y, int salt )
	{
		unchecked
		{
			var h = (x * 73856093) ^ (y * 19349663) ^ (salt * 83492791);
			h = (h ^ (h >> 13)) * 1274126177;
			h ^= h >> 16;
			return (h & 0xffff) / 65535f;
		}
	}

	/// <summary>Smoothstep of a value clamped to 0..1.</summary>
	public static float Smooth( float t )
	{
		t = Math.Clamp( t, 0f, 1f );
		return t * t * (3f - (2f * t));
	}

	private static float Lerp( float a, float b, float t ) => a + ((b - a) * t);

	// Cliff steps: the height snaps towards multiples of the step, so slopes read as ledges.
	private static float Terrace( float z, float step )
	{
		var s = z / step;
		var f = MathF.Floor( s );
		var r = s - f;
		return (f + Lerp( r, Smooth( r ), 0.65f )) * step;
	}

	private float Value( float x, float y )
	{
		int xi = (int)MathF.Floor( x ), yi = (int)MathF.Floor( y );
		float fx = x - xi, fy = y - yi;
		float sx = Smooth( fx ), sy = Smooth( fy );
		var a = Hash01( xi, yi, Seed );
		var b = Hash01( xi + 1, yi, Seed );
		var c = Hash01( xi, yi + 1, Seed );
		var d = Hash01( xi + 1, yi + 1, Seed );
		return Lerp( Lerp( a, b, sx ), Lerp( c, d, sx ), sy );
	}
}
