using Schiffe.Core.Grid;

namespace Schiffe.Presentation;

/// <summary>
/// Gulls circling the rocky islands (Archipelago): two per island, at 0.35 to 0.5 of a cell above the water, inside the island's
/// footprint so they never cross the open grid for long. They bank and flap, hide in rain and storm, and with <c>Reduce motion</c>
/// they circle slowly without flapping. Pure decoration; nothing depends on them.
/// </summary>
public sealed class IslandGulls : Component
{
	private sealed class Gull
	{
		public GameObject Object;
		public Vector3 Centre;
		public Vector3 AxisA, AxisB;
		public float Radius, Phase, Speed, Height, Flap;
	}

	private readonly List<Gull> _gulls = new();
	private ConditionsDirector _conditions;
	private float _clock;

	/// <summary>Gulls flying right now (verification).</summary>
	public int Visible => _gulls.Count( g => g.Object.IsValid() && g.Object.Enabled );

	/// <summary>Creates the gulls, <paramref name="each"/> over each of the largest <paramref name="islands"/>, and returns how many.</summary>
	public int Setup( IslandField field, IReadOnlyList<List<Coord>> clusters, Func<float, float, float, Vector3> toLocal, float cellSize, int islands = 4, int each = 2 )
	{
		var n = 0;
		foreach ( var cluster in clusters.OrderByDescending( c => c.Count ).Take( islands ) )
		{
			var cx = (float)cluster.Average( c => c.X ) + 0.5f;
			var cy = (float)cluster.Average( c => c.Y ) + 0.5f;
			var radius = Math.Clamp( MathF.Sqrt( cluster.Count ) * 0.42f, 0.55f, 1.6f );
			for ( var k = 0; k < each; k++ )
			{
				var seed = (cluster[0].X * 7) + (cluster[0].Y * 13) + (k * 5);
				var go = new GameObject( true, "Gull" ) { Parent = GameObject };
				BuildModel( go, cellSize );
				_gulls.Add( new Gull
				{
					Object = go,
					Centre = toLocal( cx, cy, 0 ),
					AxisA = toLocal( cx + 1, cy, 0 ) - toLocal( cx, cy, 0 ),
					AxisB = toLocal( cx, cy + 1, 0 ) - toLocal( cx, cy, 0 ),
					Radius = radius * (0.7f + (0.4f * (k % 2)) + (0.1f * (k / 2))),
					Phase = IslandShape.Hash01( seed, 1, 5 ) * MathF.Tau,
					Speed = (k == 0 ? 1f : -1f) * (0.55f + (0.3f * IslandShape.Hash01( seed, 2, 6 ))) / MathF.Max( 0.5f, radius ),
					Height = cellSize * (0.36f + (0.14f * IslandShape.Hash01( seed, 3, 7 ))),
					Flap = IslandShape.Hash01( seed, 4, 8 ) * MathF.Tau,
				} );
				n++;
			}
		}

		return n;
	}

	protected override void OnUpdate()
	{
		_conditions ??= Scene.GetAllComponents<ConditionsDirector>().FirstOrDefault();
		var calm = (_conditions?.Rain ?? 0f) < 0.35f;
		var reduce = Schiffe.Game.SettingsStore.Current.ReduceMotion;
		_clock += Time.Delta * (reduce ? 0.3f : 1f);
		foreach ( var g in _gulls )
		{
			if ( !g.Object.IsValid() )
			{
				continue;
			}

			g.Object.Enabled = calm;
			if ( !calm )
			{
				continue;
			}

			var a = g.Phase + (_clock * g.Speed * 0.35f);
			float c = MathF.Cos( a ), s = MathF.Sin( a );
			var pos = g.Centre + (g.AxisA * (c * g.Radius)) + (g.AxisB * (s * g.Radius)) + (Vector3.Up * (g.Height + (30f * MathF.Sin( (_clock * 0.9f) + g.Flap ))));
			var tangent = ((g.AxisA * -s) + (g.AxisB * c)) * MathF.Sign( g.Speed );
			g.Object.LocalPosition = pos;
			var yaw = MathF.Atan2( tangent.y, tangent.x ) * 180f / MathF.PI;
			var bank = 14f * MathF.Sign( g.Speed );
			g.Object.LocalRotation = Rotation.From( 0, yaw, bank );
			var flap = reduce ? 1f : 0.62f + (0.38f * MathF.Abs( MathF.Sin( (_clock * 4.2f) + g.Flap ) ));
			g.Object.LocalScale = new Vector3( 1f, flap, 1f );
		}
	}

	// A gull seen from above: a body and two swept wings, about 2 m long and 3.6 m across at the game's scale, white with grey tips.
	private static void BuildModel( GameObject go, float cs )
	{
		var u = cs / 1600f * 1.7f;
		var m = new IslandMeshBuilder();
		var white = new Color( 0.96f, 0.96f, 0.94f );
		var tip = new Color( 0.42f, 0.44f, 0.47f );
		var up = Vector3.Up * 6f;
		m.Blob( white, Vector3.Zero, new Vector3( 34f, 9f, 8f ) * u, 6, 3 );
		foreach ( var side in new[] { -1f, 1f } )
		{
			var root = new Vector3( 6f, side * 7f, 0 ) * u;
			var mid = new Vector3( -4f, side * 46f, 8f ) * u;
			var end = new Vector3( -30f, side * 80f, 4f ) * u;
			m.Flat( white, root + (Vector3.Forward * 14f * u), root - (Vector3.Forward * 16f * u), mid, root - up );
			m.Flat( white, root + (Vector3.Forward * 14f * u), mid, mid + (Vector3.Forward * 12f * u), root - up );
			m.Flat( tip, mid, mid + (Vector3.Forward * 12f * u), end, root - up );
		}

		m.Build( go, "Gull model", null, false );
	}
}
