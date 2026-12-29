namespace Schiffe.Presentation;

/// <summary>
/// The paint scheme of a fleet: one colour per ship part group (fictional navies, no real insignia, GDD §15). A ship's meshes are
/// built once per class; the livery only tints them, so an online cosmetic scheme costs nothing per ship.
/// </summary>
public readonly record struct ShipLivery( string Id, Color Hull, Color Deck, Color Superstructure, Color Turret, Color Boot, Color Funnel )
{
	/// <summary>The lightest channel a paint may have: brighter whites outshine every other colour on the ship in sunlight.</summary>
	private const float Brightest = 0.8f;

	/// <summary>Camouflage over the paint (default none).</summary>
	public ShipCamo Camo { get; init; }

	/// <summary>The windows' colour (default: a dark tone of the funnel colour).</summary>
	public Color? Windows { get; init; }

	/// <summary>
	/// This scheme with a camouflage pattern in its own colours: a darker tone of the hull and a lighter one of the superstructure, and two
	/// tones of the deck. The contrast stays moderate so the bridge and guns still read; the shop's patterns are fewer, larger shapes
	/// and take a little more. A scheme that brings its own camouflage paints keeps them.
	/// </summary>
	public ShipLivery WithCamo( CamoPattern pattern )
	{
		if ( Camo != default )
		{
			return this with { Camo = Camo with { Pattern = pattern } };
		}

		var (a, b, deckA, deckB) = pattern > CamoPattern.Patches ? (0.62f, 1.36f, 0.66f, 1.7f) : (0.7f, 1.2f, 0.55f, 1.5f);
		return this with { Camo = new ShipCamo( pattern, Shade( Hull, a ), Lighten( Superstructure, b ), Shade( Deck, deckA ), Lighten( Deck, deckB ) ) };
	}

	/// <summary>Nordmark: cool dark grey, steel deck, oxide-red boot topping (the player's default).</summary>
	public static ShipLivery Nordmark => new( "nordmark",
		new Color( 0.30f, 0.35f, 0.41f ), new Color( 0.26f, 0.27f, 0.28f ), new Color( 0.46f, 0.5f, 0.55f ),
		new Color( 0.34f, 0.38f, 0.44f ), new Color( 0.36f, 0.12f, 0.1f ), new Color( 0.12f, 0.12f, 0.13f ) );

	/// <summary>Südwacht: warm light grey, teak deck, dark red boot topping (the opponent's default).</summary>
	public static ShipLivery Suedwacht => new( "suedwacht",
		new Color( 0.52f, 0.5f, 0.44f ), new Color( 0.44f, 0.34f, 0.22f ), new Color( 0.64f, 0.61f, 0.54f ),
		new Color( 0.48f, 0.46f, 0.4f ), new Color( 0.3f, 0.1f, 0.08f ), new Color( 0.15f, 0.14f, 0.12f ) );

	/// <summary>Rust: red-oxide hull, grey superstructure, black boot topping (a Shipyard colour).</summary>
	public static ShipLivery Rust => new( "rust",
		new Color( 0.42f, 0.24f, 0.2f ), new Color( 0.3f, 0.25f, 0.22f ), new Color( 0.55f, 0.5f, 0.46f ),
		new Color( 0.45f, 0.3f, 0.26f ), new Color( 0.13f, 0.12f, 0.11f ), new Color( 0.13f, 0.11f, 0.1f ) );

	/// <summary>Forest: green-grey hull and turrets, light green-grey superstructure (a Shipyard colour).</summary>
	public static ShipLivery Forest => new( "forest",
		new Color( 0.27f, 0.36f, 0.3f ), new Color( 0.25f, 0.27f, 0.24f ), new Color( 0.44f, 0.5f, 0.44f ),
		new Color( 0.3f, 0.4f, 0.33f ), new Color( 0.32f, 0.11f, 0.09f ), new Color( 0.12f, 0.13f, 0.12f ) );

	/// <summary>Looks a scheme up by id, optionally with a camouflage, e.g. <c>rust+dazzle</c> (unknown ids fall back to <see cref="Nordmark"/>).</summary>
	public static ShipLivery ById( string id )
	{
		var f = id.Split( '+' );
		return (f[0] == "suedwacht" ? Suedwacht : ForColour( f[0] )).WithCamo( ShipCamo.Parse( f.ElementAtOrDefault( 1 ) ) );
	}

	/// <summary>
	/// The paint scheme of a colour the player can choose (<see cref="Schiffe.Game.Camouflages"/>): Steel is Nordmark, Sand is Südwacht. Decks
	/// stay mid-toned on every colour, so scorch marks show.
	/// </summary>
	public static ShipLivery ForColour( string colour ) => colour switch
	{
		"rust" => Rust,
		"forest" => Forest,
		"sand" => Suedwacht,

		// The shop's colours, none lighter than Brightest: hull, deck, superstructure, turrets, boot topping, funnel.
		"fogbank" => new ShipLivery( "fogbank", new Color( 0.56f, 0.64f, 0.70f ), new Color( 0.43f, 0.47f, 0.50f ), new Color( 0.67f, 0.73f, 0.77f ), new Color( 0.58f, 0.65f, 0.71f ), new Color( 0.24f, 0.30f, 0.36f ), new Color( 0.20f, 0.22f, 0.24f ) ),
		"deep_water" => new ShipLivery( "deep_water", new Color( 0.13f, 0.23f, 0.42f ), new Color( 0.31f, 0.35f, 0.41f ), new Color( 0.46f, 0.56f, 0.69f ), new Color( 0.19f, 0.31f, 0.51f ), new Color( 0.34f, 0.11f, 0.10f ), new Color( 0.09f, 0.11f, 0.15f ) ),
		"verdigris" => new ShipLivery( "verdigris", new Color( 0.24f, 0.49f, 0.47f ), new Color( 0.38f, 0.32f, 0.26f ), new Color( 0.55f, 0.70f, 0.66f ), new Color( 0.29f, 0.55f, 0.52f ), new Color( 0.26f, 0.14f, 0.10f ), new Color( 0.13f, 0.16f, 0.16f ) ),
		"heather" => new ShipLivery( "heather", new Color( 0.48f, 0.34f, 0.46f ), new Color( 0.36f, 0.31f, 0.34f ), new Color( 0.63f, 0.52f, 0.61f ), new Color( 0.52f, 0.38f, 0.50f ), new Color( 0.21f, 0.14f, 0.20f ), new Color( 0.15f, 0.12f, 0.15f ) ),

		// The shop's schemes bring their camouflage paints along (A and B, then both for the deck).
		"arctic" => new ShipLivery( "arctic", new Color( 0.68f, 0.74f, 0.77f ), new Color( 0.52f, 0.59f, 0.63f ), new Color( 0.71f, 0.76f, 0.78f ), new Color( 0.66f, 0.72f, 0.75f ), new Color( 0.12f, 0.25f, 0.36f ), new Color( 0.34f, 0.41f, 0.46f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.28f, 0.51f, 0.67f ), new Color( 0.45f, 0.68f, 0.62f ), new Color( 0.26f, 0.45f, 0.58f ), new Color( 0.68f, 0.75f, 0.77f ) ) },
		"polar_night" => new ShipLivery( "polar_night", new Color( 0.52f, 0.60f, 0.71f ), new Color( 0.42f, 0.48f, 0.57f ), new Color( 0.58f, 0.65f, 0.74f ), new Color( 0.50f, 0.58f, 0.69f ), new Color( 0.12f, 0.16f, 0.24f ), new Color( 0.22f, 0.26f, 0.32f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.17f, 0.28f, 0.48f ), new Color( 0.71f, 0.76f, 0.80f ), new Color( 0.20f, 0.30f, 0.47f ), new Color( 0.62f, 0.68f, 0.75f ) ) },
		"moss" => new ShipLivery( "moss", new Color( 0.38f, 0.44f, 0.35f ), new Color( 0.35f, 0.39f, 0.32f ), new Color( 0.44f, 0.50f, 0.42f ), new Color( 0.38f, 0.44f, 0.35f ), new Color( 0.20f, 0.13f, 0.10f ), new Color( 0.15f, 0.16f, 0.15f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.19f, 0.31f, 0.20f ), new Color( 0.62f, 0.61f, 0.48f ), new Color( 0.20f, 0.30f, 0.20f ), new Color( 0.55f, 0.54f, 0.43f ) ) },
		"autumn" => new ShipLivery( "autumn", new Color( 0.50f, 0.40f, 0.29f ), new Color( 0.43f, 0.35f, 0.26f ), new Color( 0.56f, 0.48f, 0.37f ), new Color( 0.50f, 0.40f, 0.29f ), new Color( 0.18f, 0.12f, 0.10f ), new Color( 0.16f, 0.14f, 0.13f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.34f, 0.20f, 0.13f ), new Color( 0.66f, 0.57f, 0.41f ), new Color( 0.31f, 0.19f, 0.13f ), new Color( 0.58f, 0.50f, 0.37f ) ) },
		"moonlight" => new ShipLivery( "moonlight", new Color( 0.20f, 0.29f, 0.47f ), new Color( 0.32f, 0.39f, 0.52f ), new Color( 0.31f, 0.41f, 0.59f ), new Color( 0.24f, 0.34f, 0.53f ), new Color( 0.08f, 0.09f, 0.13f ), new Color( 0.10f, 0.11f, 0.15f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.09f, 0.14f, 0.28f ), new Color( 0.58f, 0.67f, 0.78f ), new Color( 0.18f, 0.25f, 0.39f ), new Color( 0.56f, 0.64f, 0.74f ) ) },
		"harbour_blue" => new ShipLivery( "harbour_blue", new Color( 0.70f, 0.72f, 0.71f ), new Color( 0.53f, 0.56f, 0.58f ), new Color( 0.73f, 0.75f, 0.74f ), new Color( 0.67f, 0.70f, 0.70f ), new Color( 0.38f, 0.12f, 0.10f ), new Color( 0.16f, 0.18f, 0.21f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.10f, 0.15f, 0.24f ), new Color( 0.18f, 0.47f, 0.74f ), new Color( 0.14f, 0.19f, 0.28f ), new Color( 0.22f, 0.48f, 0.70f ) ) },
		"parade_white" => new ShipLivery( "parade_white", new Color( 0.71f, 0.71f, 0.68f ), new Color( 0.52f, 0.37f, 0.22f ), new Color( 0.74f, 0.73f, 0.69f ), new Color( 0.69f, 0.69f, 0.66f ), new Color( 0.08f, 0.30f, 0.33f ), new Color( 0.74f, 0.56f, 0.28f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.07f, 0.24f, 0.58f ), new Color( 0.74f, 0.74f, 0.70f ), new Color( 0.08f, 0.26f, 0.58f ), new Color( 0.76f, 0.74f, 0.68f ) ) },
		"sea_green" => new ShipLivery( "sea_green", new Color( 0.30f, 0.46f, 0.43f ), new Color( 0.30f, 0.41f, 0.38f ), new Color( 0.44f, 0.58f, 0.54f ), new Color( 0.34f, 0.49f, 0.46f ), new Color( 0.22f, 0.12f, 0.10f ), new Color( 0.14f, 0.16f, 0.16f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.16f, 0.29f, 0.29f ), new Color( 0.58f, 0.69f, 0.63f ), new Color( 0.16f, 0.27f, 0.27f ), new Color( 0.61f, 0.70f, 0.64f ) ) },
		"open_water" => new ShipLivery( "open_water", new Color( 0.28f, 0.45f, 0.58f ), new Color( 0.27f, 0.40f, 0.50f ), new Color( 0.33f, 0.49f, 0.61f ), new Color( 0.28f, 0.45f, 0.58f ), new Color( 0.16f, 0.17f, 0.20f ), new Color( 0.13f, 0.15f, 0.17f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.10f, 0.18f, 0.29f ), new Color( 0.62f, 0.72f, 0.74f ), new Color( 0.11f, 0.20f, 0.31f ), new Color( 0.62f, 0.70f, 0.72f ) ) },
		"reef" => new ShipLivery( "reef", new Color( 0.18f, 0.47f, 0.46f ), new Color( 0.19f, 0.41f, 0.40f ), new Color( 0.23f, 0.53f, 0.51f ), new Color( 0.18f, 0.47f, 0.46f ), new Color( 0.14f, 0.17f, 0.18f ), new Color( 0.10f, 0.15f, 0.15f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.07f, 0.20f, 0.23f ), new Color( 0.66f, 0.74f, 0.56f ), new Color( 0.08f, 0.20f, 0.23f ), new Color( 0.64f, 0.71f, 0.55f ) ) },
		"black_and_buff" => new ShipLivery( "black_and_buff", new Color( 0.085f, 0.095f, 0.13f ), new Color( 0.54f, 0.40f, 0.25f ), new Color( 0.75f, 0.73f, 0.67f ), new Color( 0.75f, 0.73f, 0.67f ), new Color( 0.46f, 0.10f, 0.08f ), new Color( 0.10f, 0.10f, 0.11f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.80f, 0.55f, 0.20f ), new Color( 0.76f, 0.74f, 0.68f ), new Color( 0.76f, 0.70f, 0.56f ), new Color( 0.13f, 0.13f, 0.16f ) ) },
		"indigo_glaze" => new ShipLivery( "indigo_glaze", new Color( 0.10f, 0.15f, 0.27f ), new Color( 0.25f, 0.30f, 0.40f ), new Color( 0.13f, 0.19f, 0.33f ), new Color( 0.13f, 0.19f, 0.33f ), new Color( 0.07f, 0.08f, 0.13f ), new Color( 0.74f, 0.54f, 0.22f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.80f, 0.58f, 0.20f ), new Color( 0.19f, 0.29f, 0.46f ), new Color( 0.78f, 0.58f, 0.24f ), new Color( 0.32f, 0.39f, 0.50f ) ) },
		"celadon" => new ShipLivery( "celadon", new Color( 0.50f, 0.65f, 0.57f ), new Color( 0.47f, 0.57f, 0.51f ), new Color( 0.58f, 0.71f, 0.63f ), new Color( 0.58f, 0.71f, 0.63f ), new Color( 0.22f, 0.32f, 0.29f ), new Color( 0.74f, 0.54f, 0.22f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.76f, 0.52f, 0.15f ), new Color( 0.70f, 0.77f, 0.70f ), new Color( 0.72f, 0.49f, 0.16f ), new Color( 0.62f, 0.69f, 0.62f ) ) },
		"chart_room" => new ShipLivery( "chart_room", new Color( 0.10f, 0.21f, 0.34f ), new Color( 0.60f, 0.53f, 0.40f ), new Color( 0.72f, 0.67f, 0.55f ), new Color( 0.72f, 0.67f, 0.55f ), new Color( 0.42f, 0.11f, 0.08f ), new Color( 0.12f, 0.13f, 0.16f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.74f, 0.68f, 0.54f ), new Color( 0.60f, 0.15f, 0.10f ), new Color( 0.10f, 0.22f, 0.36f ), new Color( 0.62f, 0.16f, 0.11f ) ) },
		"prussian_blue" => new ShipLivery( "prussian_blue", new Color( 0.74f, 0.69f, 0.57f ), new Color( 0.60f, 0.53f, 0.40f ), new Color( 0.74f, 0.69f, 0.57f ), new Color( 0.74f, 0.69f, 0.57f ), new Color( 0.07f, 0.14f, 0.28f ), new Color( 0.10f, 0.16f, 0.28f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.08f, 0.22f, 0.45f ), new Color( 0.78f, 0.77f, 0.71f ), new Color( 0.14f, 0.28f, 0.48f ), new Color( 0.74f, 0.73f, 0.67f ) ) },
		"burgundy" => new ShipLivery( "burgundy", new Color( 0.31f, 0.055f, 0.085f ), new Color( 0.62f, 0.50f, 0.33f ), new Color( 0.77f, 0.70f, 0.56f ), new Color( 0.77f, 0.70f, 0.56f ), new Color( 0.09f, 0.075f, 0.08f ), new Color( 0.74f, 0.52f, 0.20f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.80f, 0.57f, 0.21f ), new Color( 0.31f, 0.055f, 0.085f ), new Color( 0.36f, 0.08f, 0.10f ), new Color( 0.76f, 0.66f, 0.46f ) ) },
		"bottle_green" => new ShipLivery( "bottle_green", new Color( 0.045f, 0.19f, 0.13f ), new Color( 0.62f, 0.50f, 0.33f ), new Color( 0.77f, 0.72f, 0.60f ), new Color( 0.77f, 0.72f, 0.60f ), new Color( 0.09f, 0.075f, 0.08f ), new Color( 0.74f, 0.52f, 0.20f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.80f, 0.57f, 0.21f ), new Color( 0.045f, 0.19f, 0.13f ), new Color( 0.07f, 0.24f, 0.17f ), new Color( 0.76f, 0.68f, 0.49f ) ) },
		"kohaku" => new ShipLivery( "kohaku", new Color( 0.77f, 0.74f, 0.69f ), new Color( 0.66f, 0.62f, 0.56f ), new Color( 0.77f, 0.74f, 0.69f ), new Color( 0.77f, 0.74f, 0.69f ), new Color( 0.62f, 0.16f, 0.07f ), new Color( 0.13f, 0.12f, 0.13f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.78f, 0.20f, 0.07f ), new Color( 0.10f, 0.10f, 0.12f ), new Color( 0.72f, 0.21f, 0.09f ), new Color( 0.14f, 0.13f, 0.15f ) ) },
		"showa" => new ShipLivery( "showa", new Color( 0.10f, 0.10f, 0.12f ), new Color( 0.27f, 0.27f, 0.29f ), new Color( 0.10f, 0.10f, 0.12f ), new Color( 0.10f, 0.10f, 0.12f ), new Color( 0.45f, 0.10f, 0.06f ), new Color( 0.10f, 0.10f, 0.11f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.76f, 0.17f, 0.07f ), new Color( 0.77f, 0.74f, 0.69f ), new Color( 0.70f, 0.19f, 0.09f ), new Color( 0.72f, 0.69f, 0.64f ) ) },
		"signal_red" => new ShipLivery( "signal_red", new Color( 0.68f, 0.10f, 0.07f ), new Color( 0.40f, 0.43f, 0.41f ), new Color( 0.76f, 0.75f, 0.71f ), new Color( 0.76f, 0.75f, 0.71f ), new Color( 0.09f, 0.12f, 0.15f ), new Color( 0.12f, 0.12f, 0.13f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.68f, 0.10f, 0.07f ), new Color( 0.76f, 0.75f, 0.71f ), new Color( 0.70f, 0.70f, 0.66f ), new Color( 0.62f, 0.13f, 0.09f ) ) },
		"black_and_white" => new ShipLivery( "black_and_white", new Color( 0.075f, 0.085f, 0.11f ), new Color( 0.24f, 0.27f, 0.31f ), new Color( 0.10f, 0.115f, 0.145f ), new Color( 0.10f, 0.115f, 0.145f ), new Color( 0.66f, 0.68f, 0.68f ), new Color( 0.07f, 0.08f, 0.10f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.76f, 0.77f, 0.76f ), new Color( 0.40f, 0.46f, 0.51f ), new Color( 0.70f, 0.72f, 0.72f ), new Color( 0.42f, 0.47f, 0.52f ) ) },
		"reef_night" => new ShipLivery( "reef_night", new Color( 0.70f, 0.72f, 0.71f ), new Color( 0.17f, 0.20f, 0.25f ), new Color( 0.12f, 0.14f, 0.18f ), new Color( 0.12f, 0.14f, 0.18f ), new Color( 0.62f, 0.65f, 0.65f ), new Color( 0.08f, 0.09f, 0.11f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.12f, 0.14f, 0.18f ), new Color( 0.45f, 0.50f, 0.54f ), new Color( 0.72f, 0.74f, 0.73f ), new Color( 0.40f, 0.45f, 0.50f ) ) },
		"bengal" => new ShipLivery( "bengal", new Color( 0.800f, 0.435f, 0.155f ), new Color( 0.800f, 0.435f, 0.155f ), new Color( 0.800f, 0.435f, 0.155f ), new Color( 0.800f, 0.479f, 0.196f ), new Color( 0.106f, 0.082f, 0.071f ), new Color( 0.106f, 0.082f, 0.071f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.106f, 0.082f, 0.071f ), new Color( 0.800f, 0.735f, 0.596f ), new Color( 0.106f, 0.082f, 0.071f ), new Color( 0.800f, 0.735f, 0.596f ) ) { C = new Color( 0.800f, 0.735f, 0.596f ), D = new Color( 0.800f, 0.735f, 0.596f ) } },
		"white_tiger" => new ShipLivery( "white_tiger", new Color( 0.800f, 0.773f, 0.711f ), new Color( 0.800f, 0.773f, 0.711f ), new Color( 0.800f, 0.773f, 0.711f ), new Color( 0.769f, 0.451f, 0.427f ), new Color( 0.122f, 0.114f, 0.125f ), new Color( 0.122f, 0.114f, 0.125f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.122f, 0.114f, 0.125f ), new Color( 0.800f, 0.778f, 0.728f ), new Color( 0.122f, 0.114f, 0.125f ), new Color( 0.800f, 0.778f, 0.728f ) ) { C = new Color( 0.800f, 0.778f, 0.728f ), D = new Color( 0.800f, 0.778f, 0.728f ) } },
		"ember" => new ShipLivery( "ember", new Color( 0.165f, 0.133f, 0.137f ), new Color( 0.165f, 0.133f, 0.137f ), new Color( 0.184f, 0.149f, 0.157f ), new Color( 0.184f, 0.149f, 0.157f ), new Color( 0.357f, 0.102f, 0.102f ), new Color( 0.800f, 0.557f, 0.214f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.427f, 0.122f, 0.122f ), new Color( 0.722f, 0.180f, 0.125f ), new Color( 0.427f, 0.122f, 0.122f ), new Color( 0.722f, 0.180f, 0.125f ) ) { C = new Color( 0.800f, 0.438f, 0.130f ), D = new Color( 0.800f, 0.564f, 0.170f ) } },
		"phosphor" => new ShipLivery( "phosphor", new Color( 0.063f, 0.094f, 0.102f ), new Color( 0.063f, 0.094f, 0.102f ), new Color( 0.290f, 0.333f, 0.322f ), new Color( 0.239f, 0.278f, 0.271f ), new Color( 0.133f, 0.200f, 0.110f ), new Color( 0.373f, 0.541f, 0.220f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.553f, 0.800f, 0.300f ), new Color( 0.750f, 0.800f, 0.653f ), new Color( 0.553f, 0.800f, 0.300f ), new Color( 0.750f, 0.800f, 0.653f ) ) { C = new Color( 0.750f, 0.800f, 0.653f ), D = new Color( 0.750f, 0.800f, 0.653f ) } },
		"amber_scope" => new ShipLivery( "amber_scope", new Color( 0.102f, 0.082f, 0.071f ), new Color( 0.102f, 0.082f, 0.071f ), new Color( 0.353f, 0.302f, 0.259f ), new Color( 0.302f, 0.255f, 0.220f ), new Color( 0.231f, 0.149f, 0.067f ), new Color( 0.580f, 0.404f, 0.165f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.800f, 0.543f, 0.160f ), new Color( 0.800f, 0.753f, 0.640f ), new Color( 0.800f, 0.543f, 0.160f ), new Color( 0.800f, 0.753f, 0.640f ) ) { C = new Color( 0.800f, 0.753f, 0.640f ), D = new Color( 0.800f, 0.753f, 0.640f ) } },
		"courtship" => new ShipLivery( "courtship", new Color( 0.129f, 0.114f, 0.149f ), new Color( 0.129f, 0.114f, 0.149f ), new Color( 0.227f, 0.192f, 0.251f ), new Color( 0.173f, 0.149f, 0.192f ), new Color( 0.553f, 0.416f, 0.271f ), new Color( 0.690f, 0.647f, 0.580f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.671f, 0.510f, 0.333f ), new Color( 0.800f, 0.166f, 0.166f ), new Color( 0.671f, 0.510f, 0.333f ), new Color( 0.800f, 0.166f, 0.166f ) ) { C = new Color( 0.800f, 0.763f, 0.708f ), D = new Color( 0.800f, 0.763f, 0.708f ) } },
		"highland" => new ShipLivery( "highland", new Color( 0.549f, 0.271f, 0.408f ), new Color( 0.549f, 0.271f, 0.408f ), new Color( 0.800f, 0.753f, 0.640f ), new Color( 0.800f, 0.598f, 0.187f ), new Color( 0.212f, 0.157f, 0.122f ), new Color( 0.212f, 0.157f, 0.122f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.212f, 0.282f, 0.184f ), new Color( 0.800f, 0.598f, 0.187f ), new Color( 0.212f, 0.282f, 0.184f ), new Color( 0.800f, 0.598f, 0.187f ) ) { C = new Color( 0.800f, 0.753f, 0.640f ), D = new Color( 0.416f, 0.208f, 0.314f ) } },
		"rose_window" => new ShipLivery( "rose_window", new Color( 0.078f, 0.067f, 0.094f ), new Color( 0.078f, 0.067f, 0.094f ), new Color( 0.165f, 0.137f, 0.192f ), new Color( 0.133f, 0.110f, 0.157f ), new Color( 0.227f, 0.169f, 0.345f ), new Color( 0.753f, 0.541f, 0.227f ) )
			{ Camo = new ShipCamo( CamoPattern.None, new Color( 0.337f, 0.208f, 0.549f ), new Color( 0.647f, 0.125f, 0.247f ), new Color( 0.337f, 0.208f, 0.549f ), new Color( 0.647f, 0.125f, 0.247f ) ) { C = new Color( 0.800f, 0.367f, 0.464f ), D = new Color( 0.800f, 0.540f, 0.170f ) }, Windows = new Color( 0.800f, 0.681f, 0.433f ) },
		_ => Nordmark,
	};

	/// <summary>The paint a player chose for a ship: the colour's scheme under the camouflage.</summary>
	public static ShipLivery ForPaint( Schiffe.Game.ShipPaint paint ) => ForColour( paint.Colour ).WithCamo( ShipCamo.Parse( paint.Camo ) );

	/// <summary>The whole ship in one tone (placement ghost: valid / invalid).</summary>
	public static ShipLivery Ghost( Color c ) => new( "ghost", c, Shade( c, 0.8f ), Shade( c, 1.05f ), c, Shade( c, 0.7f ), Shade( c, 0.6f ) );

	/// <summary>The scorched, sooty variant of a wreck.</summary>
	public ShipLivery Burnt() => new( Id, Shade( Hull, 0.55f ), Shade( Deck, 0.6f ), Shade( Superstructure, 0.55f ), Shade( Turret, 0.55f ), Shade( Boot, 0.6f ), Shade( Funnel, 0.85f ) )
	{
		Camo = Camo with { A = Shade( Camo.A, 0.55f ), B = Shade( Camo.B, 0.55f ), DeckA = Shade( Camo.DeckA, 0.6f ), DeckB = Shade( Camo.DeckB, 0.6f ), C = Shade( Camo.C, 0.55f ), D = Shade( Camo.D, 0.55f ) },
	};

	/// <summary>The two camouflage paints of a part group: the deck, which the tactical camera sees most, has its own.</summary>
	public (Color A, Color B) CamoOf( ShipPart part ) => part == ShipPart.Deck ? (Camo.DeckA, Camo.DeckB) : (Camo.A, Camo.B);

	/// <summary>The colour of a part group in this scheme.</summary>
	public Color Of( ShipPart part ) => part switch
	{
		ShipPart.Hull => Hull,
		ShipPart.Boot => Boot,
		ShipPart.Deck => Deck,
		ShipPart.Superstructure => Superstructure,
		ShipPart.Turret => Turret,
		ShipPart.Funnel => Funnel,
		ShipPart.Window => Windows ?? Shade( Funnel, 0.6f ),
		ShipPart.Mark => new Color( 0.82f, 0.82f, 0.78f ),
		ShipPart.Scorch => new Color( 0.075f, 0.062f, 0.052f ),
		ShipPart.Breach => new Color( 0.012f, 0.011f, 0.011f ),
		_ => Hull,
	};

	/// <summary>A lighter tone that stops at <see cref="Brightest"/> and keeps its hue, where <see cref="Shade"/> would run into white.</summary>
	private static Color Lighten( Color c, float k ) => Shade( c, MathF.Min( k, MathF.Max( 1f, Brightest / MathF.Max( c.r, MathF.Max( c.g, c.b ) ) ) ) );

	private static Color Shade( Color c, float k ) => new( MathF.Min( 1f, c.r * k ), MathF.Min( 1f, c.g * k ), MathF.Min( 1f, c.b * k ), 1f );
}

/// <summary>Part groups of a ship mesh; each gets its own model and is tinted by the <see cref="ShipLivery"/>.</summary>
public enum ShipPart
{
	/// <summary>Hull side above the boot topping.</summary>
	Hull,

	/// <summary>Boot topping and the underwater body.</summary>
	Boot,

	/// <summary>Deck planking or steel.</summary>
	Deck,

	/// <summary>Bridge, deckhouses, hangars, masts' platforms.</summary>
	Superstructure,

	/// <summary>Turret housings and gun mounts.</summary>
	Turret,

	/// <summary>Funnel caps, barrels, masts, rails: the dark detail colour.</summary>
	Funnel,

	/// <summary>Bridge windows and hatches.</summary>
	Window,

	/// <summary>Deck markings (flight-deck lines).</summary>
	Mark,

	/// <summary>Soot and scorching around a hit (damage states).</summary>
	Scorch,

	/// <summary>The torn-open hole itself (damage states).</summary>
	Breach,
}
