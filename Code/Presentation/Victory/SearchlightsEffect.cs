namespace Schiffe.Presentation;

/// <summary>Searchlights: four beams rise from the winner's ships, sweep the sky across each other and meet above the fleet at the end.</summary>
public sealed class SearchlightsEffect : VictoryEffect
{
	private const int Lights = 4;
	private const float WidthShare = 0.32f; // of the beam's length, at its far end

	private static Texture _beamTexture;

	private static readonly Color[] _colors = { Glowing( "#dff4ff" ), Glowing( "#bfe6ff" ) };

	private readonly List<Beam> _beams = new();

	private sealed class Beam
	{
		public int Index;
		public Color Color;
		public SkyLight Lamp;
		public SpriteRenderer Shaft;
	}

	/// <inheritdoc/>
	public override float Seconds => 6f;

	/// <inheritdoc/>
	protected override float Tail => 0.2f;

	/// <inheritdoc/>
	protected override void Begin()
	{
		for ( var i = 0; i < Lights; i++ )
		{
			var color = _colors[i % 2];
			var at = Foot( i );
			var beam = new Beam
			{
				Index = i,
				Color = color,
				Lamp = SkyLight.Create( Stage, GameObject, at, color, 1500f * Scale, 1900f * Scale ),
				Shaft = Shaft(),
			};
			_beams.Add( beam );
		}

		Cue( "searchlight", _beams[0].Lamp.WorldPosition ); // one take for all of them, as long as the effect
		Tick();
	}

	// Several beams may share a ship: they stand along its deck.
	private Vector3 Foot( int i )
	{
		var count = Stage.Ships.Count;
		if ( Ship( i ) is not { } ship )
		{
			return DeckPoint( i );
		}

		var onShip = count > 0 ? (Lights + count - 1 - (i % count)) / count : 1;
		var along = onShip > 1 ? ((i / count) / (onShip - 1f)) - 0.5f : 0f;
		return ship.WorldPosition + (ship.WorldRotation.Forward * (along * 0.6f * ship.Float.Length)) + (Vector3.Up * 320f);
	}

	private SpriteRenderer Shaft()
	{
		var r = new GameObject( true, "Beam" ) { Parent = GameObject }.AddComponent<SpriteRenderer>();
		r.Sprite = Sprite.FromTexture( _beamTexture ??= MakeBeam() );
		r.Billboard = SpriteRenderer.BillboardMode.None; // turned about the beam by hand
		r.Lighting = false;
		r.Shadows = false;
		r.Opaque = false;
		return r;
	}

	// A shaft of light, foot at the bottom: it widens, its edges are soft, and it thins out along the way.
	private static Texture MakeBeam()
	{
		const int w = 128, h = 256;
		var data = new byte[w * h * 4];
		for ( var y = 0; y < h; y++ )
		{
			var along = 1f - ((y + 0.5f) / h);
			var half = 0.05f + (0.95f * along);
			var strength = MathF.Pow( 1f - along, 1.2f ) * (0.5f + (0.5f * MathF.Exp( -4f * along )));
			for ( var x = 0; x < w; x++ )
			{
				var off = MathF.Min( 1f, MathF.Abs( ((x + 0.5f) / w * 2f) - 1f ) / half );
				var i = ((y * w) + x) * 4;
				data[i] = data[i + 1] = data[i + 2] = 255;
				data[i + 3] = (byte)(255f * strength * (1f - (off * off)) * (1f - (off * off)));
			}
		}

		return Texture.Create( w, h, ImageFormat.RGBA8888 ).WithData( data ).WithName( "schiffe_beam" ).Finish();
	}

	/// <inheritdoc/>
	protected override void Tick()
	{
		var meet = Sky( 0f, 0f, 1.15f );
		var together = Smooth( (Age - (Seconds - 2.2f)) / 1.2f );
		var length = 1.5f * Stage.Radius;
		foreach ( var b in _beams )
		{
			var foot = Foot( b.Index );
			var on = Smooth( (Age - (b.Index * 0.18f)) / 0.5f ) * FadeOut( 0.6f );
			var phase = (Age * (Calm ? 0.35f : 1.1f)) + (b.Index * 1.7f);
			var sweep = new Vector3( 0.25f * MathF.Cos( phase * 0.8f ), 0.62f * MathF.Sin( phase ), 1f ).Normal;
			var aim = Vector3.Lerp( sweep, (meet - foot).Normal, together ).Normal;
			// The sprite lies along the beam and turns its face to the camera.
			var middle = foot + (aim * (length * 0.5f));
			var toCamera = (Scene.Camera?.WorldPosition ?? (middle + Vector3.Up)) - middle;
			toCamera -= aim * Vector3.Dot( toCamera, aim );
			b.Shaft.WorldPosition = middle;
			b.Shaft.WorldRotation = Rotation.LookAt( toCamera.Normal, aim );
			b.Shaft.Size = new Vector2( length * WidthShare, length );
			// By day the haze has to carry the beam against a bright sea.
			b.Shaft.Color = (b.Color * (2.4f + (1.2f * Daylight))).WithAlpha( on * 0.9f );
			b.Lamp.WorldPosition = foot;
			b.Lamp.Level = on;
		}
	}

	private static float Smooth( float t )
	{
		t = Math.Clamp( t, 0f, 1f );
		return t * t * (3f - (2f * t));
	}
}
