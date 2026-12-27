#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Schiffe.Core.Progress;
using Schiffe.Core.Util;

namespace Schiffe.Core.Flags;

/// <summary>A colour flags can have.</summary>
/// <param name="Id">Permanent id, saved in designs.</param>
/// <param name="Hex">sRGB, <c>#rrggbb</c>.</param>
/// <param name="Family">What it counts as when a flag is compared with real ones (<see cref="RealFlags"/>).</param>
public sealed record FlagColour( string Id, string Hex, string Family );

/// <summary>A pattern flags can have.</summary>
/// <param name="Id">Permanent id, saved in designs.</param>
/// <param name="Colours">How many of the three colours it shows.</param>
public sealed record FlagPattern( string Id, int Colours );

/// <summary>The cut of the cloth.</summary>
public enum FlagShape
{
	/// <summary>A rectangle.</summary>
	Rectangle,

	/// <summary>Two points at the loose end.</summary>
	Swallowtail,

	/// <summary>Narrows towards the loose end.</summary>
	Pennant,
}

/// <summary>
/// A player's own flag: a pattern in up to three colours with an emblem on it. Everything comes from fixed lists, so a design is a short
/// text that can be saved, sent to an opponent and checked. Patterns, colours and shapes are free, emblems are <see cref="Rewards"/>.
/// </summary>
public sealed record FlagDesign
{
	/// <summary>No emblem.</summary>
	public const string NoEmblem = "none";

	/// <summary>The pattern of a player who flies no flag. The rest of the design is kept, but nothing of it shows.</summary>
	public const string NoFlag = "none";

	/// <summary>Smallest emblem, in percent of the flag's height.</summary>
	public const int MinSize = 30;

	/// <summary>Largest emblem, in percent of the flag's height.</summary>
	public const int MaxSize = 95;

	/// <summary>The patterns in the order they are shown.</summary>
	public static IReadOnlyList<FlagPattern> Patterns { get; } = new FlagPattern[]
	{
		new( NoFlag, 0 ), new( "plain", 1 ), new( "two_bands", 2 ), new( "two_pales", 2 ), new( "three_bands", 3 ), new( "three_pales", 3 ), new( "quarters", 2 ),
		new( "saltire", 2 ), new( "cross", 2 ), new( "offset_cross", 2 ), new( "hoist", 3 ), new( "disc", 2 ), new( "border", 2 ),
		new( "diagonal", 2 ), new( "waves", 2 ), new( "chevrons", 2 ), new( "checks", 2 ), new( "stripes", 2 ), new( "rays", 2 ),
	};

	/// <summary>The colours in the order they are shown.</summary>
	public static IReadOnlyList<FlagColour> Colours { get; } = new FlagColour[]
	{
		new( "cream", "#f4efe0", "white" ), new( "white", "#e6eef0", "white" ), new( "mist", "#8fb3c4", "blue" ), new( "slate", "#5f7f93", "blue" ),
		new( "dusk", "#24405a", "blue" ), new( "navy", "#12395b", "blue" ), new( "black", "#1b1f27", "black" ), new( "blue", "#2a78b5", "blue" ),
		new( "harbour", "#28546f", "blue" ), new( "teal", "#1f6f78", "blue" ), new( "lagoon", "#2f7f8c", "blue" ), new( "deep_teal", "#0f3d4a", "blue" ),
		new( "pine", "#2f5d46", "green" ), new( "moss", "#7fae6b", "green" ), new( "ochre", "#d9a72e", "yellow" ), new( "brass", "#ecc06c", "yellow" ),
		new( "coral", "#e5936b", "orange" ), new( "red", "#c4473a", "red" ), new( "crimson", "#8e2a33", "red" ), new( "plum", "#5b3a55", "purple" ),
		new( "heather", "#7d5674", "purple" ), new( "indigo", "#3a3560", "blue" ), new( "oak", "#7a5236", "brown" ), new( "pink", "#e79ab0", "pink" ),
	};

	/// <summary>The flag of a player who has not made one: a lighthouse over waves.</summary>
	public static FlagDesign Default { get; } = new();

	/// <summary>The flag of an AI fleet.</summary>
	public static FlagDesign Ai { get; } = new() { Pattern = "diagonal", First = "slate", Second = "dusk", Emblem = NoEmblem };

	/// <summary>Id of the pattern.</summary>
	public string Pattern { get; init; } = "waves";

	/// <summary>Id of the first colour: the field.</summary>
	public string First { get; init; } = "navy";

	/// <summary>Id of the second colour, if the pattern shows it.</summary>
	public string Second { get; init; } = "mist";

	/// <summary>Id of the third colour, if the pattern shows it.</summary>
	public string Third { get; init; } = "red";

	/// <summary>The emblem as <see cref="Reward.ShortId"/>, or <see cref="NoEmblem"/>.</summary>
	public string Emblem { get; init; } = "lighthouse";

	/// <summary>Id of the emblem's colour.</summary>
	public string EmblemColour { get; init; } = "cream";

	/// <summary>True when the emblem sits near the pole instead of in the middle.</summary>
	public bool AtHoist { get; init; }

	/// <summary>Emblem size in percent of the flag's height.</summary>
	public int Size { get; init; } = 78;

	/// <summary>The cut.</summary>
	public FlagShape Shape { get; init; } = FlagShape.Rectangle;

	/// <summary>True when the player flies no flag at all.</summary>
	public bool IsNone => Pattern == NoFlag;

	/// <summary>The reward the emblem is, or null for none.</summary>
	public Reward? EmblemReward => Emblem == NoEmblem || IsNone ? null : Rewards.Find( $"emblem_{Emblem}" );

	/// <summary>How many of the three colours the pattern shows.</summary>
	public int ColourCount => Patterns.First( p => p.Id == Pattern ).Colours;

	/// <summary>The colours the pattern shows, in order.</summary>
	public IEnumerable<string> ShownColours => new[] { First, Second, Third }.Take( ColourCount );

	/// <summary>
	/// A random flag with one of <paramref name="emblems"/> (short ids, <see cref="NoEmblem"/> included if wanted) in four different colours.
	/// Never one that <see cref="RealFlags"/> refuses.
	/// </summary>
	public static FlagDesign Surprise( DeterministicRng rng, IReadOnlyList<string> emblems )
	{
		ArgumentNullException.ThrowIfNull( rng );
		ArgumentNullException.ThrowIfNull( emblems );
		while ( true )
		{
			var colours = Colours.Select( c => c.Id ).ToList();
			rng.Shuffle( colours );
			var flag = new FlagDesign
			{
				Pattern = Patterns[1 + rng.NextInt( Patterns.Count - 1 )].Id, // not "no flag"
				First = colours[0],
				Second = colours[1],
				Third = colours[2],
				EmblemColour = colours[3],
				Emblem = emblems.Count == 0 ? NoEmblem : emblems[rng.NextInt( emblems.Count )],
				Shape = rng.NextInt( 4 ) switch { 0 => FlagShape.Swallowtail, 1 => FlagShape.Pennant, _ => FlagShape.Rectangle },
			};
			if ( !RealFlags.IsTooClose( flag ) )
			{
				return flag;
			}
		}
	}

	/// <summary>A colour by id; unknown ids give the first.</summary>
	public static FlagColour Colour( string id ) => Colours.FirstOrDefault( c => c.Id == id ) ?? Colours[0];

	/// <summary>The design as text: <c>waves:navy:mist:red:lighthouse:cream:centre:78:rectangle</c>.</summary>
	public string Encode() => string.Join( ":", Pattern, First, Second, Third, Emblem, EmblemColour, AtHoist ? "hoist" : "centre",
		Size.ToString( CultureInfo.InvariantCulture ), Shape.ToString().ToLowerInvariant() );

	/// <summary>
	/// Reads a design from a file or a peer. Anything unknown, and any flag that <see cref="RealFlags"/> refuses, gives false and
	/// <see cref="Default"/>.
	/// </summary>
	public static bool TryParse( string? text, out FlagDesign design )
	{
		design = Default;
		var p = (text ?? "").Split( ':' );
		if ( p.Length != 9 || Patterns.All( x => x.Id != p[0] ) || new[] { p[1], p[2], p[3], p[5] }.Any( c => Colours.All( x => x.Id != c ) )
			|| (p[4] != NoEmblem && Rewards.Find( $"emblem_{p[4]}" ) is null) || p[6] is not ("centre" or "hoist")
			|| !int.TryParse( p[7], NumberStyles.None, CultureInfo.InvariantCulture, out var size ) )
		{
			return false;
		}

		FlagShape? shape = p[8] switch
		{
			"rectangle" => FlagShape.Rectangle,
			"swallowtail" => FlagShape.Swallowtail,
			"pennant" => FlagShape.Pennant,
			_ => null,
		};
		if ( shape is null )
		{
			return false;
		}

		var read = new FlagDesign
		{
			Pattern = p[0],
			First = p[1],
			Second = p[2],
			Third = p[3],
			Emblem = p[4],
			EmblemColour = p[5],
			AtHoist = p[6] == "hoist",
			Size = Math.Clamp( size, MinSize, MaxSize ),
			Shape = shape.Value,
		};
		if ( RealFlags.IsTooClose( read ) )
		{
			return false;
		}

		design = read;
		return true;
	}
}
