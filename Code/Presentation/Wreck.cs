namespace Schiffe.Presentation;

/// <summary>
/// What a sunk ship leaves on its cells (GDD §6.2): an oil slick on the water and a few pieces of debris bobbing on the swell. It
/// fades in as the ship goes down, and it is rebuilt with the ship from the boards. Both ride the waves (the slick is a
/// <see cref="WaterOverlay"/>, the debris uses <see cref="WaveRider"/>).
/// </summary>
internal sealed class WreckDecor : Component
{
	private static Texture _oil;

	private WaterOverlay _slick;
	private readonly List<(GameObject Go, Vector3 Scale)> _debris = new();

	/// <summary>Centre of the wreck at the mean water level.</summary>
	public Vector3 Centre { get; set; }

	/// <summary>Hull length in world units.</summary>
	public float Length { get; set; } = 3000f;

	/// <summary>Heading in degrees.</summary>
	public float Yaw { get; set; }

	/// <summary>0 hidden .. 1 complete (follows the sinking).</summary>
	public float Amount { get; set; }

	/// <summary>Creates the decor under <paramref name="parent"/>.</summary>
	public static WreckDecor Create( GameObject parent, Vector3 centre, float length, float yaw, string name )
	{
		var go = new GameObject( true, name );
		go.Parent = parent;
		go.WorldPosition = centre;
		var w = go.AddComponent<WreckDecor>();
		w.Centre = centre;
		w.Length = length;
		w.Yaw = yaw;
		return w;
	}

	protected override void OnStart()
	{
		_oil ??= MakeBlob( 128, 11 );
		_slick = GameObject.AddComponent<WaterOverlay>();
		_slick.Texture = _oil;
		_slick.Size = new Vector2( Length * 1.5f, Length * 0.75f );
		_slick.Roughness = 0.05f;
		_slick.Transmission = 0.3f;
		_slick.NormalDistortion = 0f;
		_slick.SortLayer = 5;
		WorldRotation = Rotation.FromYaw( Yaw + 12f );

		var rng = new Random( (int)(Centre.x * 13f) ^ (int)(Centre.y * 7f) );
		var count = 5;
		for ( var i = 0; i < count; i++ )
		{
			var along = ((float)rng.NextDouble() - 0.5f) * Length * 0.9f;
			var across = ((float)rng.NextDouble() - 0.5f) * Length * 0.34f;
			var anchor = Centre + (Rotation.FromYaw( Yaw ) * new Vector3( along, across, 0 ));
			var size = new Vector3( 170f + ((float)rng.NextDouble() * 260f), 60f + ((float)rng.NextDouble() * 70f), 36f );
			var piece = new GameObject( true, $"Debris {i}" );
			piece.Parent = GameObject;
			piece.WorldPosition = anchor;
			var rider = piece.AddComponent<WaveRider>();
			rider.Anchor = anchor;
			rider.Wobble = 20f;
			var model = new GameObject( true, "Piece" );
			model.Parent = piece;
			model.LocalRotation = Rotation.FromYaw( (float)rng.NextDouble() * 360f );
			var scale = size / 50f;
			model.LocalScale = scale;
			var r = model.AddComponent<ModelRenderer>();
			r.Model = Model.Cube;
			r.Tint = i % 2 == 0 ? new Color( 0.16f, 0.1f, 0.07f ) : new Color( 0.1f, 0.1f, 0.11f );
			r.RenderType = ModelRenderer.ShadowRenderType.Off;
			_debris.Add( (model, scale) );
		}

		// What is left of the fires: one thin, pale wisp of smoke per wreck (outside the fire budget: at most one per sunk ship).
		Vfx.Spawn( GameObject, "Wreck smoke", Centre + new Vector3( 0, 0, 120 ), new Vfx.Spec
		{
			LifeMin = 3f,
			LifeMax = 4.5f,
			Size = 380f,
			SizeCurve = new[] { (0f, 0.6f), (1f, 2.2f) },
			AlphaCurve = new[] { (0f, 0f), (0.15f, 0.22f), (1f, 0f) },
			Colors = new[] { new Color( 0.34f, 0.34f, 0.35f ), new Color( 0.5f, 0.5f, 0.52f ) },
			Speed = 60f,
			Push = new Vector3( 120f, 60f, 150f ),
			Damping = 0.6f,
			Rate = 1.2f,
			Loop = true,
			Radius = Length * 0.3f,
			Max = 12,
			PreWarm = 3f,
		} );

		Apply();
	}

	protected override void OnUpdate() => Apply();

	private void Apply()
	{
		var a = System.Math.Clamp( Amount, 0f, 1f );
		if ( _slick is not null )
		{
			_slick.Tint = new Color( 0.03f, 0.03f, 0.035f, 0.8f * a );
		}

		foreach ( var (go, scale) in _debris )
		{
			go.LocalScale = scale * a;
		}
	}

	private static Texture MakeBlob( int size, int seed )
	{
		var rng = new Random( seed );
		var blobs = Enumerable.Range( 0, 9 ).Select( _ => (x: 0.3f + ((float)rng.NextDouble() * 0.4f), y: 0.25f + ((float)rng.NextDouble() * 0.5f), r: 0.12f + ((float)rng.NextDouble() * 0.16f)) ).ToArray();
		var data = new byte[size * size * 4];
		for ( var y = 0; y < size; y++ )
		{
			for ( var x = 0; x < size; x++ )
			{
				float u = x / (float)size, v = y / (float)size, a = 0;
				foreach ( var b in blobs )
				{
					var d = MathF.Sqrt( ((u - b.x) * (u - b.x)) + ((v - b.y) * (v - b.y)) ) / b.r;
					a = MathF.Max( a, System.Math.Clamp( 1.2f - d, 0, 1 ) );
				}

				var i = ((y * size) + x) * 4;
				data[i] = data[i + 1] = data[i + 2] = 255;
				data[i + 3] = (byte)(a * a * 255);
			}
		}

		return Texture.Create( size, size, ImageFormat.RGBA8888 ).WithData( data ).WithName( "schiffe_oil" ).Finish();
	}
}
