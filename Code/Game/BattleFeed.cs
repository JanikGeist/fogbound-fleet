#nullable enable

using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;

namespace Schiffe.Game;

/// <summary>One line of the shot feed.</summary>
/// <param name="Attacker">Seat that fired.</param>
/// <param name="Target">Cell shot at.</param>
/// <param name="Outcome">Public outcome (a sink the rules don't announce is a plain hit).</param>
/// <param name="SunkClass">Class of the sunk ship, if the rules reveal it.</param>
/// <param name="Order">The fleet order this line is about, or null for a shot. Its hits are counted in the one line; only a sinking or a destroyed emplacement gets a line of its own.</param>
/// <param name="Count">Hits of the order so far; for a spotter plane the ship cells it found, -1 until it reported, <see cref="BattleFeed.ShotDown"/> if it never will.</param>
/// <param name="Emplacement">The emplacement of <paramref name="Attacker"/> that acted against an order, or with <see cref="ShotOutcome.Destroyed"/> the one that was shelled; null for every other line.</param>
public sealed record FeedEntry( int Attacker, Coord Target, ShotOutcome Outcome, ShipClassId? SunkClass, OrderKind? Order = null, int Count = 0,
	EmplacementKind? Emplacement = null );

/// <summary>
/// What the HUD may know, as it has been <b>presented</b>: the shot feed and each side's ships afloat. It is fed shot
/// by shot when the presentation shows an impact (not when the rules resolve it), so the HUD never gets ahead of the
/// picture. Everything here is public information. Engine-free.
/// </summary>
public sealed class BattleFeed
{
	/// <summary><see cref="FeedEntry.Count"/> of a spotter plane that was shot down.</summary>
	public const int ShotDown = -2;

	private readonly List<FeedEntry> _entries = new();
	private readonly List<ShipClassId>[] _sunk = { new(), new() };
	private readonly HashSet<Coord>[] _hits = { new(), new() };
	private readonly Dictionary<ShipClassId, int>[] _quarters = { new(), new() };
	private readonly int[] _afloat;
	private int _openOrder = -1;

	/// <summary>Creates an empty feed for a fleet of <paramref name="shipsPerSide"/> ships.</summary>
	public BattleFeed( int shipsPerSide )
	{
		_afloat = new[] { shipsPerSide, shipsPerSide };
		Total = shipsPerSide;
	}

	/// <summary>Ships per side at the start.</summary>
	public int Total { get; }

	/// <summary>Every presented shot, oldest first.</summary>
	public IReadOnlyList<FeedEntry> Entries => _entries;

	/// <summary>Increases with every change (for UI rebuild hashes).</summary>
	public int Version { get; private set; }

	/// <summary>Ships still afloat on a seat's side, as far as the presented shots show.</summary>
	public int Afloat( int seat ) => _afloat[seat];

	/// <summary>Classes of a seat's ships known to be sunk (empty when the rules reveal nothing).</summary>
	public IReadOnlyList<ShipClassId> SunkClasses( int seat ) => _sunk[seat];

	/// <summary>True if a cell of a seat's side has been hit.</summary>
	public bool IsHit( int seat, Coord cell ) => _hits[seat].Contains( cell );

	/// <summary>The quarter a seat's ship gave away with its order (<see cref="Quarters"/>); null if it didn't, or once it is sunk.</summary>
	public int? QuarterOf( int seat, ShipClassId ship ) => !_sunk[seat].Contains( ship ) && _quarters[seat].TryGetValue( ship, out var q ) ? q : null;

	/// <summary>Records an order that is being shown. The shots added until <see cref="EndOrder"/> belong to it.</summary>
	public void AddOrder( OrderGiven order )
	{
		_openOrder = _entries.Count;
		_entries.Add( new FeedEntry( order.Attacker, order.Order.Aim, ShotOutcome.Miss, null, order.Order.Kind, -1 ) );
		if ( order.Quarter is { } quarter )
		{
			_quarters[order.Attacker][FleetOrders.ClassOf( order.Order.Kind )] = quarter;
		}

		Version++;
	}

	/// <summary>Records the emplacements that acted against the order being shown.</summary>
	public void AddActed( EmplacementsActed acted )
	{
		if ( _openOrder >= 0 && acted.CellsLeft.Length == 0 && _entries[_openOrder].Order == OrderKind.SpotterPlane )
		{
			_entries[_openOrder] = _entries[_openOrder] with { Count = ShotDown };
		}

		foreach ( var e in acted.Acting )
		{
			_entries.Add( new FeedEntry( acted.Defender, e.Cell, ShotOutcome.Miss, null, Emplacement: e.Kind ) );
		}

		Version++;
	}

	/// <summary>Records what a spotter plane found.</summary>
	public void AddScan( int count )
	{
		if ( _openOrder >= 0 )
		{
			_entries[_openOrder] = _entries[_openOrder] with { Count = count };
		}

		EndOrder();
	}

	/// <summary>The order has been shown; the next shot gets its own line again.</summary>
	public void EndOrder()
	{
		if ( _openOrder >= 0 && _entries[_openOrder].Count == -1 )
		{
			_entries[_openOrder] = _entries[_openOrder] with { Count = 0 };
		}

		_openOrder = -1;
		Version++;
	}

	/// <summary>Records a shot that has been shown.</summary>
	public void Add( ShotResolved shot )
	{
		var hit = shot.Result.Outcome is ShotOutcome.Hit or ShotOutcome.Sunk;
		if ( hit )
		{
			_hits[shot.Defender].Add( shot.Target );
		}

		if ( _openOrder >= 0 && hit )
		{
			_entries[_openOrder] = _entries[_openOrder] with { Count = System.Math.Max( 0, _entries[_openOrder].Count ) + 1, Outcome = ShotOutcome.Hit };
		}

		if ( _openOrder < 0 || shot.Result.Outcome is ShotOutcome.Sunk or ShotOutcome.Destroyed or ShotOutcome.Mine )
		{
			_entries.Add( new FeedEntry( shot.Attacker, shot.Target, shot.Result.Outcome, shot.Result.SunkClass, Emplacement: shot.Result.Emplacement ) );
		}

		_afloat[shot.Defender] = shot.DefenderShipsAfloat;
		if ( shot.Result.SunkClass is { } c )
		{
			_sunk[shot.Defender].Add( c );
		}

		Version++;
	}
}
