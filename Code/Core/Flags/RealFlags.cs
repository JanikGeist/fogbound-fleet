#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace Schiffe.Core.Flags;

/// <summary>
/// Keeps real national and war flags off our fleets (game design §15): some WWII-era ones are illegal in Germany. A design is compared by
/// pattern and colour family, whatever emblem is on it; a few need a certain emblem to be one. The list covers simple flags that our patterns can draw; it is a safeguard, not a
/// complete register.
/// </summary>
public static class RealFlags
{
	private static readonly HashSet<string> Known = new( StringComparer.Ordinal )
	{
		// Imperial and Nazi Germany and look-alikes, in any order of the three colours.
		"three_bands:black-white-red", "three_bands:red-white-black", "three_bands:black-red-white", "three_bands:white-black-red",
		"three_bands:red-black-white", "three_bands:white-red-black", "three_pales:black-white-red", "three_pales:red-white-black",
		"disc:red-white", "cross:white-black", "cross:red-black", "cross:red-white", "offset_cross:white-black", "offset_cross:red-black",
		"offset_cross:black-white", "border:red-black", "saltire:red-black",

		// Imperial Japan and Japan.
		"rays:white-red", "rays:red-white", "disc:white-red",

		// Three bands.
		"three_bands:black-red-yellow", "three_bands:red-white-blue", "three_bands:white-blue-red", "three_bands:red-blue-white",
		"three_bands:red-white-red", "three_bands:red-white-green", "three_bands:green-white-red", "three_bands:white-green-red",
		"three_bands:blue-black-white", "three_bands:yellow-green-red", "three_bands:red-yellow-red", "three_bands:red-blue-orange",
		"three_bands:green-yellow-blue", "three_bands:green-white-blue", "three_bands:green-yellow-red", "three_bands:red-yellow-green",
		"three_bands:yellow-blue-red", "three_bands:orange-white-green", "three_bands:orange-white-blue", "three_bands:blue-white-blue",
		"three_bands:black-red-green", "three_bands:blue-white-red",

		// Three pales, seen from both sides.
		"three_pales:blue-white-red", "three_pales:red-white-blue", "three_pales:green-white-red", "three_pales:red-white-green",
		"three_pales:green-white-orange", "three_pales:orange-white-green", "three_pales:black-yellow-red", "three_pales:red-yellow-black",
		"three_pales:blue-yellow-red", "three_pales:red-yellow-blue", "three_pales:red-yellow-green", "three_pales:green-yellow-red",
		"three_pales:green-white-green", "three_pales:red-white-red", "three_pales:blue-white-blue", "three_pales:blue-yellow-blue",

		// Two colours.
		"two_bands:white-red", "two_bands:red-white", "two_bands:blue-yellow", "two_bands:yellow-blue", "two_bands:blue-red", "two_bands:white-blue",
		"two_pales:white-red", "two_pales:red-white", "two_pales:green-red", "two_pales:red-green", "two_pales:green-white", "two_pales:white-green",
		"two_pales:yellow-white", "two_pales:white-yellow",
		"cross:white-red", "offset_cross:red-white", "offset_cross:white-red", "offset_cross:blue-yellow", "offset_cross:white-blue",
		"offset_cross:blue-white", "offset_cross:red-blue", "offset_cross:blue-red", "offset_cross:red-yellow",
		"saltire:blue-white", "saltire:white-red", "saltire:white-blue", "disc:green-red", "disc:blue-yellow", "rays:red-yellow",
		"stripes:red-white", "stripes:white-red",

		// A triangle at the pole.
		"hoist:white-red-blue", "hoist:blue-red-white", "hoist:blue-green-white", "hoist:red-blue-white",
	};

	/// <summary>Flags that only their emblem makes real: pattern, colours, emblem and its colour.</summary>
	private static readonly HashSet<string> KnownWithEmblem = new( StringComparer.Ordinal )
	{
		"plain:red:star:yellow", "plain:red:star:green", "plain:red:star:white", "plain:blue:star:white", "plain:red:moon:white", "plain:red:moon:yellow",
		"plain:green:moon:white", "plain:green:moon:yellow", "plain:white:sun:red", "plain:blue:sun:yellow", "plain:blue:sun:white",
	};

	/// <summary>True when a design could be taken for a real flag. Such a flag can't be saved, and one from a peer is replaced.</summary>
	public static bool IsTooClose( FlagDesign design )
	{
		ArgumentNullException.ThrowIfNull( design );
		var cloth = $"{design.Pattern}:{string.Join( "-", design.ShownColours.Select( c => FlagDesign.Colour( c ).Family ) )}";
		return Known.Contains( cloth ) || KnownWithEmblem.Contains( $"{cloth}:{design.Emblem}:{FlagDesign.Colour( design.EmblemColour ).Family}" );
	}
}
