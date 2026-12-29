using System.Text.Json.Nodes;
using Schiffe.Core.Flags;
using Schiffe.Core.Progress;

namespace Schiffe.Game;

/// <summary>
/// What the player brings besides ship paint: a title, a victory effect, an own flag and the ships chosen last. Saved with each change (<c>loadout.json</c> in
/// <c>FileSystem.Data</c>). Reading a choice leaves out what the player does not own.
/// </summary>
public static class Loadout
{
	private const string File = "loadout.json";

	private static string _title;
	private static string _effect;
	private static FlagDesign _flag;
	private static string _ships;

	/// <summary>Goes up with every change, for UI hashes.</summary>
	public static int Version { get; private set; }

	/// <summary>Id of the title worn, or empty.</summary>
	public static string Title
	{
		get => Owned( Read( ref _title ) );
		set => Change( () => _title = Rewards.Sanitize( value, RewardKind.Title ) );
	}

	/// <summary>Id of the victory effect, or empty.</summary>
	public static string Effect
	{
		get => Owned( Read( ref _effect ) );
		set => Change( () => _effect = Rewards.Sanitize( value, RewardKind.Effect ) );
	}

	/// <summary>The player's flag; without its emblem while that isn't owned. One that is too close to a real flag is not taken.</summary>
	public static FlagDesign Flag
	{
		get
		{
			var flag = Read( ref _flag );
			return flag.EmblemReward is { } emblem && !Owns( emblem ) ? flag with { Emblem = FlagDesign.NoEmblem } : flag;
		}

		set
		{
			if ( FlagDesign.TryParse( value?.Encode(), out var flag ) )
			{
				Change( () => _flag = flag );
			}
		}
	}

	/// <summary>The ships chosen last, by rule set (<see cref="SavedFleets"/>).</summary>
	public static string Ships
	{
		get => Read( ref _ships );
		set
		{
			if ( Ships != value )
			{
				Change( () => _ships = value );
			}
		}
	}

	/// <summary>True when the player has a reward: free, bought, or its achievement is unlocked.</summary>
	public static bool Owns( Reward reward ) => reward.Achievement is { } a ? AnchorLedger.IsUnlocked( a ) : reward.IsFree || Shipyard.Owns( reward.Id );

	/// <summary>A flag from a player's info; an older build sends none.</summary>
	public static FlagDesign Parse( string text )
	{
		FlagDesign.TryParse( text, out var flag );
		return flag;
	}

	/// <summary>Forgets the cached choices, so the next read comes from the file (verification).</summary>
	public static void Unload() => _title = null;

	private static string Owned( string id ) => Rewards.Find( id ) is { } r && Owns( r ) ? id : "";

	private static T Read<T>( ref T field )
	{
		if ( _title is null )
		{
			Load();
		}

		return field;
	}

	private static void Change( System.Action change )
	{
		if ( _title is null )
		{
			Load();
		}

		change();
		Version++;
		try
		{
			FileSystem.Data.WriteAllText( File, new JsonObject { ["title"] = _title, ["effect"] = _effect, ["flag"] = _flag.Encode(), ["ships"] = _ships }.ToJsonString() );
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Title, effect and flag could not be saved: {e.Message}" );
		}
	}

	private static void Load()
	{
		(_title, _effect, _flag, _ships) = ("", "", FlagDesign.Default, "");
		try
		{
			if ( FileSystem.Data.FileExists( File ) && JsonNode.Parse( FileSystem.Data.ReadAllText( File ) ) is JsonObject o )
			{
				string Text( string key ) => o[key] is JsonValue v && v.TryGetValue<string>( out var t ) ? t : "";
				_title = Rewards.Sanitize( Text( "title" ), RewardKind.Title );
				_effect = Rewards.Sanitize( Text( "effect" ), RewardKind.Effect );
				_flag = Parse( Text( "flag" ) );
				_ships = Text( "ships" );
			}
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Title, effect and flag could not be read: {e.Message}" );
		}
	}
}
