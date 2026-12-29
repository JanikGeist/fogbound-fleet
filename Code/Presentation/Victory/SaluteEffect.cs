namespace Schiffe.Presentation;

/// <summary>
/// The victory salute: the ships still afloat fire blank shots in turn, a flash and powder smoke that rolls out over the water, no shell.
/// The shots come from the guns the ships are modelled with: turrets fore and aft, the carrier's twin mounts, the submarine's deck gun.
/// </summary>
public sealed class SaluteEffect : VictoryEffect
{
	private const int MostShots = 9;
	private const float LastShot = 4.3f;
	private const float Reload = 1.1f;

	private static readonly Color Flame = Glowing( "#ffc46b" );
	private static readonly Color Powder = Glowing( "#d9dde0" );

	/// <summary>A gun in ship space, and the way it points.</summary>
	private readonly record struct Gun( Vector3 Muzzle, float Way );

	/// <inheritdoc/>
	public override float Seconds => 6f;

	/// <inheritdoc/>
	protected override void Begin()
	{
		// One lone gun can't keep up the rate of a fleet.
		var guns = Stage.Ships.Count == 0 ? MostShots : Stage.Ships.Sum( s => s.IsValid() ? GunsOf( s ).Length : 0 );
		var shots = Math.Clamp( (int)(guns * LastShot / Reload), 4, MostShots );
		for ( var i = 0; i < shots; i++ )
		{
			var n = i;
			At( 0.1f + (i * LastShot / (shots - 1)), () => Fire( n ) );
		}
	}

	private static string ClassOf( ShipView ship ) => ShipModels.ClassOf( ship.Placement.ClassId.Value, ship.Placement.Length );

	// The after turrets are only here: the shots of a match come from the bow (ShipAssets.Muzzles).
	private static Gun[] GunsOf( ShipView ship )
	{
		var id = ClassOf( ship );
		var fore = ShipModels.Get( id ).Muzzles.Select( m => new Gun( m, 1f ) );
		return (id switch
		{
			"battleship" => fore.Take( 1 ).Append( new Gun( new Vector3( -2700, 0, 342 ), -1f ) ).Concat( fore.Skip( 1 ) ),
			"battlecruiser" => fore.Take( 1 ).Append( new Gun( new Vector3( -2374, 0, 322 ), -1f ) ).Concat( fore.Skip( 1 ) ),
			"frigate" => fore.Append( new Gun( new Vector3( -1252, 0, 298 ), -1f ) ),
			"cruiser" => fore.Take( 1 ).Append( new Gun( new Vector3( -1800, 0, 255 ), -1f ) ).Concat( fore.Skip( 1 ) ),
			_ => fore,
		}).ToArray();
	}

	private void Fire( int n )
	{
		var at = DeckPoint( n );
		var way = Vector3.Forward;
		var k = ShipScale;
		if ( Ship( n ) is { } ship && GunsOf( ship ) is { Length: > 0 } guns )
		{
			var gun = guns[n / Stage.Ships.Count % guns.Length];
			at = ship.PointToWorld( gun.Muzzle );
			way = ship.WorldRotation.Forward.WithZ( 0f ).Normal * gun.Way;
			k *= 0.95f + (0.35f * VfxMath.MuzzleSize( ShotMix.GunFor( ClassOf( ship ) ) ));
		}

		var fire = k * MathX.Remap( ShipScale, 0.6f, 1f, 0.5f, 1f ); // the shipyard's camera is close: there the flash would hide the bow
		Vfx.Spawn( GameObject, "Salute flash", at + (way * 260f * fire), new Vfx.Spec
		{
			LifeMin = 0.16f,
			LifeMax = 0.34f,
			Size = 1300f * fire,
			SizeCurve = new[] { (0f, 0.5f), (0.35f, 1f), (1f, 1.3f) },
			AlphaCurve = new[] { (0f, Calm ? 0.45f : 0.9f), (0.4f, Calm ? 0.35f : 0.7f), (1f, 0f) },
			Colors = new[] { Flame * 9f, Flame * 4f },
			Speed = 900f * fire,
			Burst = 8,
			Radius = 100f * fire,
			Max = 10,
		} );
		BurstLight.Spawn( Stage, GameObject, at + (way * 200f * k), Flame, 3000f * fire, 1.4f, 0.5f );

		// Two layers, so the cloud has a shaded underside: from far above one tone of white is a disc.
		Smoke( at, way, k, 0f, LitSmoke( Powder, 0.3f ) * 0.42f, 0.5f );
		Smoke( at, way, k, 170f, LitSmoke( Powder, 0.3f ) * 0.95f, 0.42f );
		Cue( "salute", at, 0.8f );
	}

	private void Smoke( Vector3 at, Vector3 way, float k, float lift, Color color, float alpha )
	{
		var smoke = Vfx.Spawn( GameObject, "Salute smoke", at, new Vfx.Spec
		{
			LifeMin = 1.5f,
			LifeMax = 2.8f,
			Size = 430f * k,
			SizeCurve = new[] { (0f, 0.35f), (0.2f, 1f), (1f, 2.6f) },
			AlphaCurve = new[] { (0f, 0f), (0.05f, alpha), (0.4f, alpha * 0.6f), (1f, 0f) },
			Colors = new[] { Color.Lerp( color, Flame, 0.25f ), color, color },
			Push = (Wind.Way * 420f * Wind.Strength) + (Vector3.Up * 160f * k),
			Drag = 8.3f,
			Loop = true,
			Max = 30,
		} );
		var puffs = (int)MathF.Ceiling( 26f * Vfx.ParticleScale );
		var side = Vector3.Cross( way, Vector3.Up );
		for ( var i = 0; i < puffs; i++ )
		{
			// Fast ones make the tongue, slow ones the cloud that stays at the gun; the further out, the wider it rolls.
			var reach = i / (float)puffs;
			var speed = MathX.Lerp( 500f, 6400f, reach ) * k;
			var wide = Sandbox.Game.Random.Float( -0.34f, 0.34f );
			var up = Sandbox.Game.Random.Float( -0.02f, 0.2f );
			Vfx.Throw( smoke, at + (way * 90f * k) + (Vector3.Up * lift * k * reach), ((way * (1f - MathF.Abs( wide ))) + (side * wide) + (Vector3.Up * up)) * speed );
		}

		LetFade( smoke, 3.2f );
	}
}
