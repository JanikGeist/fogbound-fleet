namespace Schiffe.UI;

/// <summary>
/// Every control the game reads, as localization tokens for the Controls panel of the pause menu and the one-time controls hints.
/// Keep it in step with the input code it mirrors: <c>MatchDirector</c> (aim, fire with Attack1 / Enter, Backspace takes back a
/// salvo mark, 1 to 5 and R for fleet orders, L locks the camera), <c>ShotSkip</c> (Space / Attack1), <c>TacticalCamera</c> (Attack2 drag, wheel, Home, held Tab via
/// <see cref="Schiffe.Game.KeyboardNav.OverviewKey"/>), <c>PlacementController</c> (drag, R / Attack2, Tab, X, arrows, Enter,
/// Esc) and <c>BattleUi</c> (Esc). Attack1 and Attack2 are the left and right mouse buttons (<c>ProjectSettings/Input.config</c>).
/// </summary>
public static class ControlsList
{
	/// <summary>How a part of a control is drawn on the Controls page.</summary>
	public enum GlyphKind
	{
		/// <summary>A key cap with a text.</summary>
		Key,

		/// <summary>A word between two symbols.</summary>
		Word,

		/// <summary>The four arrow keys.</summary>
		Arrows,

		/// <summary>A mouse without a marked button: moving it.</summary>
		Mouse,

		/// <summary>A mouse with the left button marked.</summary>
		MouseLeft,

		/// <summary>A mouse with the right button marked.</summary>
		MouseRight,

		/// <summary>A mouse with the wheel marked.</summary>
		MouseWheel,
	}

	/// <summary>One symbol. <paramref name="Text"/> is a localization token when it has a dot, else the key's name.</summary>
	public readonly record struct Glyph( GlyphKind Kind, string Text = null );

	/// <summary>One control: the token naming the keys, the token naming what they do, and the keys as symbols.</summary>
	public readonly record struct Row( string Keys, string Action, Glyph[] Glyphs = null );

	/// <summary>A titled group of controls.</summary>
	public readonly record struct Section( string Title, Row[] Rows );

	private static Row R( string id, params Glyph[] glyphs ) => new( $"controls.{id}.keys", $"controls.{id}", glyphs );

	private static Glyph Key( string text ) => new( GlyphKind.Key, text );

	private static Glyph Word( string id ) => new( GlyphKind.Word, $"controls.word.{id}" );

	private static readonly Glyph Or = Word( "or" );
	private static readonly Glyph Drag = Word( "drag" );
	private static readonly Glyph Arrows = new( GlyphKind.Arrows );
	private static readonly Glyph Mouse = new( GlyphKind.Mouse );
	private static readonly Glyph Left = new( GlyphKind.MouseLeft );
	private static readonly Glyph Right = new( GlyphKind.MouseRight );
	private static readonly Glyph Wheel = new( GlyphKind.MouseWheel );

	/// <summary>Aiming and firing.</summary>
	public static readonly Section Battle = new( "controls.section.battle", new[]
	{
		R( "battle.aim", Mouse, Or, Arrows ), R( "battle.fire", Left, Or, Key( "Enter" ) ), R( "battle.undo", Key( "controls.battle.undo.keys" ) ),
		R( "battle.order", Key( "1" ), Word( "to" ), Key( "5" ) ), R( "battle.turn", Key( "R" ) ),
		R( "battle.skip", Key( "controls.launch.back.keys" ) ), R( "battle.overview", Word( "hold" ), Key( "Tab" ) ),
	} );

	/// <summary>The player's view change (placement and battle).</summary>
	public static readonly Section Camera = new( "controls.section.camera", new[]
	{
		R( "camera.turn", Right, Drag ), R( "camera.zoom", Wheel ), R( "camera.pan", Mouse, Word( "edge" ) ), R( "camera.reset", Key( "controls.camera.reset.keys" ) ), R( "camera.lock", Key( "L" ) ),
	} );

	/// <summary>Placing the fleet.</summary>
	public static readonly Section Placement = new( "controls.section.placement", new[]
	{
		R( "place.drag", Left, Drag ), R( "place.rotate", Right, Or, Key( "R" ) ), R( "place.cycle", Key( "Tab" ) ), R( "place.swap", Key( "X" ) ), R( "place.move", Arrows ), R( "place.confirm", Key( "Enter" ) ), R( "place.cancel", Key( "Esc" ) ),
	} );

	/// <summary>Menu access.</summary>
	public static readonly Section General = new( "controls.section.general", new[] { R( "general.menu", Key( "Esc" ) ), R( "general.chat", Key( "T" ) ) } );

	/// <summary>The rules of fleet orders in eight lines: the briefing before the first match, and a tab of the Controls panel.</summary>
	public static readonly Row[] OrderRules =
	{
		R( "orders.once" ), R( "orders.lock" ), R( "orders.cooldown" ), R( "orders.recharge" ), R( "orders.damage" ), R( "orders.quarter" ), R( "orders.scan" ), R( "orders.emplacements" ),
	};

	/// <summary>Controls on the cards of the tutorial: moving ships, the view, emplacements, the order bar and firing.</summary>
	public static readonly Row[] TutorialShips = { R( "place.drag" ), R( "place.rotate" ), R( "place.cycle" ) };

	/// <inheritdoc cref="TutorialShips"/>
	public static readonly Row[] TutorialView = { R( "camera.turn" ), R( "camera.zoom" ), R( "camera.pan" ), R( "camera.reset" ) };

	/// <inheritdoc cref="TutorialShips"/>
	public static readonly Row[] TutorialEmplacements = { R( "place.build" ), R( "place.remove" ) };

	/// <inheritdoc cref="TutorialShips"/>
	public static readonly Row[] TutorialOrders = { R( "battle.order" ), R( "battle.turn" ) };

	/// <inheritdoc cref="TutorialShips"/>
	public static readonly Row[] TutorialShot = { R( "battle.fire" ), R( "battle.overview" ) };

	/// <summary>The short hint shown once at the first battle.</summary>
	public static readonly Row[] BattleHint =
	{
		R( "battle.aim" ), R( "battle.fire" ), R( "camera.turn" ), R( "battle.overview" ), R( "camera.lock" ), R( "general.menu" ),
	};

	/// <summary>The short hint shown once at the first placement.</summary>
	public static readonly Row[] PlacementHint =
	{
		R( "place.drag" ), R( "place.rotate" ), R( "place.cycle" ), R( "place.move" ), R( "place.confirm" ),
	};
}
