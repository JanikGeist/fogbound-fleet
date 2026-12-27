namespace Schiffe.Presentation;

/// <summary>
/// The height of the drawn sea at a surface point: the project's sea (<see cref="OceanMath.Sea"/>, ADR-0023), which the ocean shader
/// draws instead of the engine's four swell bands (the engine's <see cref="WaterBody.SampleHeight"/> without the ocean shader). Everything that floats asks here, so ships,
/// buoys, effects and hull foam sit on the waves the player sees.
/// </summary>
public static class OceanWaves
{
	/// <summary>Strength of the cross swells (set by <see cref="OceanSurface.Apply"/>; 0 = none).</summary>
	public static float CrossAmount { get; set; }

	/// <summary>Heading of the first cross swell, degrees.</summary>
	public static float CrossAngleA { get; set; } = 120f;

	/// <summary>Heading of the second cross swell, degrees.</summary>
	public static float CrossAngleB { get; set; } = -60f;

	/// <summary>Heading of the wind chop, degrees.</summary>
	public static float WindAngle { get; set; }

	/// <summary>The weather's wave height over <see cref="WaterBody.WaveHeight"/>, which the engine clamps (set by <see cref="OceanSurface.Apply"/>).</summary>
	public static float HeightScale { get; set; } = 1f;

	private static readonly OceanMath.Sea _sea = new();
	private static readonly OceanMath.Sea _ahead = new(); // a second cache, so floats sampling ahead don't rebuild the one for now

	/// <summary>Wave height above the mean water level at a world point (0 without waves), <paramref name="ahead"/> seconds from now.</summary>
	public static float Height( WaterBody water, Vector3 world, float ahead = 0f )
	{
		if ( !water.IsValid() || !water.Waves )
		{
			return 0f;
		}

		var surface = water.ToSurface( world );
		if ( !OceanSurface.Uses( water ) )
		{
			return water.SampleHeight( new Vector2( surface.x, surface.y ) );
		}

		var sea = ahead == 0f ? _sea : _ahead;
		var time = WaveTime( water ) + (ahead * Math.Max( water.WaveSpeed, 0f ));
		sea.Set( new OceanMath.SeaState( water.WaveHeight * HeightScale, water.WaveLength, water.WaveDirection, water.WaveSteepness, CrossAmount,
			CrossAngleA, CrossAngleB, WindAngle, time ) );
		return ShoreFoam.Calm( world, sea.Height( surface.x, surface.y ), out _ ); // calmer over the islands' slopes, as drawn
	}

	private static readonly WaterMesh _mesh = new();

	/// <summary>
	/// Lays the drawn mesh (<see cref="DrawnHeight"/>) out around <paramref name="camera"/>, as the engine does for the camera that
	/// renders the water. Call once per update before sampling.
	/// </summary>
	public static void SetView( WaterBody water, CameraComponent camera )
	{
		if ( !water.IsValid() || !camera.IsValid() )
		{
			return;
		}

		var c = water.ToSurface( camera.WorldPosition );
		var height = camera.Orthographic ? camera.OrthographicHeight * 0.5f : c.z;
		_mesh.SetView( MeshQuality(), c.x, c.y, height );
	}

	/// <summary>
	/// Height of the water as drawn at a world point (0 without waves), and the facet's normal (world space). From far away the
	/// engine's mesh is coarse and drops the short waves (<see cref="WaterMesh"/>): small floats sit on this, not on
	/// <see cref="Height"/>, or the drawn water swallows them. Needs <see cref="SetView"/>.
	/// </summary>
	public static float DrawnHeight( WaterBody water, Vector3 world, out Vector3 normal )
	{
		normal = Vector3.Up;
		if ( !water.IsValid() || !water.Waves )
		{
			return 0f;
		}

		if ( !OceanSurface.Uses( water ) )
		{
			return Height( water, world );
		}

		var surface = water.ToSurface( world );
		_sea.Set( new OceanMath.SeaState( water.WaveHeight * HeightScale, water.WaveLength, water.WaveDirection, water.WaveSteepness, CrossAmount,
			CrossAngleA, CrossAngleB, WindAngle, WaveTime( water ) ) );
		var h = _mesh.Height( _sea, surface.x, surface.y, out var nx, out var ny, out var nz );
		h = ShoreFoam.Calm( world, h, out var tilt ); // calmer over the islands' slopes, as drawn
		normal = ((water.WorldRotation.Forward * nx * tilt) + (water.WorldRotation.Left * ny * tilt) + (water.WorldRotation.Up * nz)).Normal;
		return h;
	}

	/// <summary>
	/// Where a float of the tactical grid sits so that it covers its place <paramref name="p"/> of the steady grid on screen (ADR-0034)
	/// and still touches the drawn water: the drawn surface under the view ray through <paramref name="p"/>. The inverse of the ocean
	/// shader's <c>OceanSteadyPoint</c>: change them together. Needs <see cref="SetView"/>.
	/// <para><paramref name="guess"/> is where the float sat last: the sea moves little between two updates, so one step (one height
	/// sample) from there is enough. A new float starts from <paramref name="p"/> with a few <paramref name="steps"/>. The result is
	/// always exactly on the view ray, so it never strays from its line on screen.</para>
	/// </summary>
	public static Vector3 SteadySeat( WaterBody water, Vector3 p, Vector3 eye, Vector3 guess, int steps, out Vector3 normal )
	{
		if ( !OceanSurface.Uses( water ) )
		{
			return new Vector3( p.x, p.y, DrawnHeight( water, p, out normal ) );
		}

		normal = Vector3.Up;
		var seat = guess;
		for ( var i = 0; i < steps; i++ )
		{
			seat.z = DrawnHeight( water, seat, out normal );
			var drop = eye.z - seat.z;
			if ( drop < 1f )
			{
				return seat;
			}

			var t = Math.Clamp( ((drop / (seat - eye).Length) - 0.12f) / 0.18f, 0f, 1f );
			var steady = OceanSurface.GridSteadiness * t * t * (3f - (2f * t));
			var ray = new Vector3( p.x, p.y, seat.z * (1f - steady) ) - eye;
			// Meet the facet under the last guess; where it (nearly) faces away from the eye, only its height.
			var facing = Vector3.Dot( normal, ray );
			var along = facing < -0.1f * ray.Length ? Vector3.Dot( normal, seat - eye ) / facing : -drop / ray.z;
			seat = eye + (ray * along);
		}

		return seat;
	}

	/// <summary>The engine's water mesh quality (r.water.detail: 0 low, 1 good, 2 great, the default).</summary>
	private static int MeshQuality() => int.TryParse( ConsoleSystem.GetValue( "r.water.detail", "2" ), out var q ) ? q : 2;

	/// <summary>
	/// The water's shared wave clock, as the engine computes it for the shader's WaveTime (engine 26.12.18, WaterBody.Waves.cs):
	/// now × speed + offset. The property is private in the engine; the speed setter keeps the phase by moving the offset.
	/// </summary>
	public static float WaveTime( WaterBody water ) => (float)((Time.NowDouble * Math.Max( water.WaveSpeed, 0f )) + water.WaveTimeOffset);
}
