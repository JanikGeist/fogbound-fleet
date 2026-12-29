namespace Schiffe.Game;

/// <summary>
/// Who may use the test tools: the game's author, by Steam ID (ADR-0057). Online the receiving side asks about the sender, so a changed client gets nowhere
/// with an opponent who runs the real game.
/// </summary>
public static class AdminAccess
{
	private const long AuthorSteamId = 76561198065012424;

	/// <summary>True for the author's Steam account.</summary>
	public static bool Is( long steamId ) => steamId == AuthorSteamId;

	/// <summary>True if the local player is the author.</summary>
	public static bool Local => Is( (long)Sandbox.Utility.Steam.SteamId );
}
