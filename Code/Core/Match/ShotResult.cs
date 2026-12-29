#nullable enable

using System;
using Schiffe.Core.Fleets;
using Schiffe.Core.Orders;

namespace Schiffe.Core.Match;

/// <summary>Public outcome of one shot.</summary>
public enum ShotOutcome
{
	/// <summary>Open water (or any cell without a ship).</summary>
	Miss = 0,

	/// <summary>A ship was hit but is still afloat.</summary>
	Hit = 1,

	/// <summary>The shot sank a ship.</summary>
	Sunk = 2,

	/// <summary>The shot destroyed an emplacement on land, or a decoy hulk in open water. On land it unlocks the orders like a ship hit; it shortens no cooldown.</summary>
	Destroyed = 3,

	/// <summary>The shot set off a mine in open water. It unlocks the orders like a ship hit, but shortens no cooldown and delays the shooter's orders (<see cref="Schiffe.Core.Orders.Emplacements.MineDelay"/>).</summary>
	Mine = 4,
}

/// <summary>
/// What the shooter is told about a shot (the public information). What a <see cref="ShotOutcome.Sunk"/> reveals
/// follows the rule set's <c>RevealOnSunk</c>: class and placement, class only, or (then reported as a plain
/// <see cref="ShotOutcome.Hit"/>) nothing. Immutable.
/// </summary>
public sealed record ShotResult
{
	/// <summary>
	/// Creates a result. Class and placement are only allowed with <see cref="ShotOutcome.Sunk"/>; the emplacement belongs to
	/// <see cref="ShotOutcome.Destroyed"/> and to nothing else.
	/// </summary>
	public ShotResult( ShotOutcome outcome, ShipClassId? sunkClass = null, ShipPlacement? sunkPlacement = null, EmplacementKind? emplacement = null )
	{
		if ( (outcome == ShotOutcome.Destroyed) != emplacement.HasValue )
		{
			throw new ArgumentException( "a destroyed emplacement, and only that, tells its kind" );
		}

		if ( outcome != ShotOutcome.Sunk && (sunkClass is not null || sunkPlacement is not null) )
		{
			throw new ArgumentException( "only a sunk result can reveal a ship" );
		}

		if ( sunkPlacement is not null && sunkClass is null )
		{
			throw new ArgumentException( "a revealed placement needs its class" );
		}

		Outcome = outcome;
		SunkClass = sunkClass;
		SunkPlacement = sunkPlacement;
		Emplacement = emplacement;
	}

	/// <summary>Miss, hit or sunk.</summary>
	public ShotOutcome Outcome { get; }

	/// <summary>The sunk ship's class, if revealed.</summary>
	public ShipClassId? SunkClass { get; }

	/// <summary>The sunk ship's cells, if revealed.</summary>
	public ShipPlacement? SunkPlacement { get; }

	/// <summary>What the destroyed emplacement was.</summary>
	public EmplacementKind? Emplacement { get; }

	/// <summary>A miss.</summary>
	public static ShotResult Miss { get; } = new( ShotOutcome.Miss );

	/// <summary>A hit that did not sink the ship.</summary>
	public static ShotResult Hit { get; } = new( ShotOutcome.Hit );

	/// <summary>An emplacement was destroyed. The shooter learns what it was.</summary>
	public static ShotResult Destroyed( EmplacementKind emplacement ) => new( ShotOutcome.Destroyed, emplacement: emplacement );

	/// <summary>A mine went off.</summary>
	public static ShotResult Mine { get; } = new( ShotOutcome.Mine );

	/// <summary>A sunk ship with whatever the rules reveal (pass null to hide it).</summary>
	public static ShotResult Sunk( ShipClassId? sunkClass = null, ShipPlacement? sunkPlacement = null ) => new( ShotOutcome.Sunk, sunkClass, sunkPlacement );
}
