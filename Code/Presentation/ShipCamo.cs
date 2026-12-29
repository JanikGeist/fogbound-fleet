namespace Schiffe.Presentation;

/// <summary>The camouflage patterns of <c>shaders/ship_paint.shader</c> (the values are the shader's).</summary>
public enum CamoPattern
{
	/// <summary>Plain paint.</summary>
	None = 0,

	/// <summary>Straight-edged fields.</summary>
	Splinter = 1,

	/// <summary>Bold diagonal bands that change direction.</summary>
	Dazzle = 2,

	/// <summary>Large rounded clouds.</summary>
	Patches = 3,

	/// <summary>A few large slanted panels.</summary>
	Cliffs = 4,

	/// <summary>Dark hull below, pale bridge above, a painted bow wave.</summary>
	Horizon = 5,

	/// <summary>Uneven dark teeth rising from the waterline.</summary>
	Sawtooth = 6,

	/// <summary>Curved bands with a thin crest.</summary>
	Swell = 7,

	/// <summary>Large calm panels (<see cref="Cliffs"/> in another layout).</summary>
	PackIce = 8,

	/// <summary>A few pale arcs.</summary>
	NightConvoy = 9,

	/// <summary>Interlocking patches of two sizes.</summary>
	Skerries = 10,

	/// <summary>Panels of parallel stripes that change direction.</summary>
	Regatta = 11,

	/// <summary>A line along the hull and three stripes on the foredeck.</summary>
	FleetReview = 12,

	/// <summary>A smaller ship painted on the flight deck.</summary>
	PhantomDeck = 13,

	/// <summary>Dark back, pale flanks, tapering bars.</summary>
	Barracuda = 14,

	/// <summary>Swept arrow bands on the foredeck.</summary>
	Spearhead = 15,

	/// <summary>A line under the deck edge, scrollwork on the bow, painted funnels.</summary>
	Jubilee = 16,

	/// <summary>The markings of a killer whale.</summary>
	Orca = 17,

	/// <summary>Large patches with a few dark spots.</summary>
	Koi = 18,

	/// <summary>Bright seams between broken shards.</summary>
	Kintsugi = 19,

	/// <summary>Waves of overlapping fans with a foam crest.</summary>
	Woodcut = 20,

	/// <summary>Speed lines along the hull and a sunburst at each end of the deck.</summary>
	GrandSaloon = 21,

	/// <summary>A compass rose on the flight deck.</summary>
	CompassRose = 22,

	/// <summary>Bands, spiral stripes on the funnels and marked turret roofs.</summary>
	Lightship = 23,

	/// <summary>The white shoulders of a manta ray on the flight deck.</summary>
	Manta = 24,

	/// <summary>Black stripes in from both edges, a dark back, ringed funnels.</summary>
	Tiger = 25,

	/// <summary>Jagged bands of heat from amidships out to charcoal.</summary>
	Wildfire = 26,

	/// <summary>Glowing rings around the sonar dome, a sweep and a few contacts.</summary>
	EchoSounder = 27,

	/// <summary>Rows of feathers, a pale breast and a scarlet bow.</summary>
	Frigatebird = 28,

	/// <summary>A woven check with thin lines.</summary>
	Tartan = 29,

	/// <summary>Coloured panes between lead lines.</summary>
	StainedGlass = 30,
}

/// <summary>
/// Camouflage over a livery (chosen per ship class on the Shipyard screen): a pattern with two more paints, applied to the hull, superstructure and turrets, and with two of
/// its own to the deck of a modelled ship. Funnel caps and the boot topping keep the livery's colours.
/// </summary>
public readonly record struct ShipCamo( CamoPattern Pattern, Color A, Color B, Color DeckA, Color DeckB )
{
	/// <summary>A third paint for the patterns from <see cref="CamoPattern.Tiger"/> on, the same on every part.</summary>
	public Color C { get; init; }

	/// <summary>A fourth one.</summary>
	public Color D { get; init; }

	/// <summary>The pattern of a camouflage id (<c>splinter</c>, <c>pack_ice</c>); anything else is <see cref="CamoPattern.None"/>.</summary>
	public static CamoPattern Parse( string name ) =>
		System.Enum.TryParse<CamoPattern>( name?.Trim().Replace( "_", "" ), true, out var p ) && System.Enum.IsDefined( p ) ? p : CamoPattern.None;

	// The engine takes a part's tint as linear, but the shader decodes the pattern's paints from sRGB, so the same colour comes out darker in
	// the pattern. The skins up to Spearhead were tuned by eye around that and stay as they were sold. From Jubilee on both are matched:
	// parts are decoded too, and everything is raised so that white is as bright as on the older skins.
	private const float Gamma = 2.2f;
	private const float Raise = 1.42f;

	/// <summary>A part colour of a newer skin as the tint to render it with.</summary>
	public static Color PartTint( Color c ) => new( Decode( c.r ), Decode( c.g ), Decode( c.b ), c.a );

	/// <summary>A pattern paint of a newer skin as the shader needs it to match <see cref="PartTint"/>.</summary>
	public static Color PatternPaint( Color c )
	{
		var raise = MathF.Pow( Raise, 1f / Gamma );
		return new( c.r * raise, c.g * raise, c.b * raise, c.a );
	}

	private static float Decode( float v ) => MathF.Pow( v, Gamma ) * Raise;

	/// <summary>Whether the pattern covers a part group.</summary>
	public static bool Covers( ShipPart part ) => part is ShipPart.Hull or ShipPart.Superstructure or ShipPart.Turret or ShipPart.Deck;

	/// <summary>The shader's number of a covered part: a few patterns paint the hull, the deck and the bridge differently.</summary>
	public static int PartIndex( ShipPart part ) => part switch
	{
		ShipPart.Hull => 1,
		ShipPart.Deck => 3,
		ShipPart.Superstructure => 4,
		_ => 5,
	};
}
