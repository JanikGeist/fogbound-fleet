#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Match;

/// <summary>What the shooter knows about a cell of the opponent's waters.</summary>
public enum CellState
{
	/// <summary>Not shot at yet.</summary>
	Unknown = 0,

	/// <summary>Land: can't be shot, can't hold ships. Known from the start.</summary>
	Land = 1,

	/// <summary>Shot, nothing there.</summary>
	Miss = 2,

	/// <summary>Shot, ship hit, not known to be sunk.</summary>
	Hit = 3,

	/// <summary>Part of a ship known to be sunk.</summary>
	Sunk = 4,
}

/// <summary>
/// The public knowledge about one side's waters: land plus the results of the shots fired there. This is all the AI
/// (and the shooter's UI) gets; there is no way from here to the hidden fleet. Mutable, one instance per target side.
/// </summary>
public sealed class TargetBoard
{
	private readonly CellState[] _cells;
	private readonly List<ShipClassId> _sunkClasses = new();
	private readonly Dictionary<CellState, int> _counts = new();
	private readonly List<SpottedArea> _spotted = new();
	private readonly Dictionary<ShipClassId, int> _quarters = new();
	private readonly HashSet<Coord> _shelledLand = new();
	private readonly List<EmplacementSite> _sites = new();

	/// <summary>Creates a board with the land cells of <paramref name="shape"/> pre-marked.</summary>
	/// <param name="shape">The map.</param>
	/// <param name="rules">The rules, which define the fleet to track and what a sunk ship reveals.</param>
	public TargetBoard( GridShape shape, RuleSet rules )
	{
		Shape = shape;
		Rules = rules;
		HasEmplacements = rules.Emplacements && Emplacements.Fit( shape );
		_cells = new CellState[shape.CellCount];
		foreach ( var c in shape.LandCells )
		{
			_cells[shape.IndexOf( c )] = CellState.Land;
		}

		foreach ( var s in (CellState[])Enum.GetValues( typeof( CellState ) ) )
		{
			_counts[s] = 0;
		}

		_counts[CellState.Land] = shape.LandCount;
		_counts[CellState.Unknown] = shape.WaterCount;
	}

	private TargetBoard( TargetBoard other )
	{
		Shape = other.Shape;
		Rules = other.Rules;
		HasEmplacements = other.HasEmplacements;
		foreach ( var c in other._shelledLand )
		{
			_shelledLand.Add( c );
		}

		_sites.AddRange( other._sites );
		// Array.Clone() is prohibited by the s&box sandbox (SB500); copy explicitly.
		_cells = new CellState[other._cells.Length];
		Array.Copy( other._cells, _cells, _cells.Length );
		_sunkClasses.AddRange( other._sunkClasses );
		foreach ( var kv in other._counts )
		{
			_counts[kv.Key] = kv.Value;
		}

		_spotted.AddRange( other._spotted );
		foreach ( var kv in other._quarters )
		{
			_quarters[kv.Key] = kv.Value;
		}
	}

	/// <summary>The map.</summary>
	public GridShape Shape { get; }

	/// <summary>The rules this board was built for.</summary>
	public RuleSet Rules { get; }

	/// <summary>State of a cell. The cell must be on the grid.</summary>
	public CellState StateAt( Coord c )
	{
		if ( !Shape.Contains( c ) )
		{
			throw new ArgumentOutOfRangeException( nameof( c ), $"{c} is outside the grid" );
		}

		return _cells[Shape.IndexOf( c )];
	}

	/// <summary>True if the cell is on the grid and not shot yet (land and known cells can't be targeted).</summary>
	public bool CanTarget( Coord c ) => Shape.Contains( c ) && _cells[Shape.IndexOf( c )] == CellState.Unknown;

	/// <summary>True if there are emplacements in this match, so land can be shelled.</summary>
	public bool HasEmplacements { get; }

	/// <summary>True if a shot can go there: open water (<see cref="CanTarget"/>), or with emplacements also land that was not shelled yet.</summary>
	public bool CanShell( Coord c ) => CanTarget( c ) || (HasEmplacements && Shape.IsLand( c ) && !_shelledLand.Contains( c ));

	/// <summary>What the shooter knows about the emplacements there, in the order they were found.</summary>
	public IReadOnlyList<EmplacementSite> Sites => _sites;

	/// <summary>The known emplacement on a cell, or null.</summary>
	public EmplacementSite? SiteAt( Coord c ) => _sites.Find( s => s.Cell == c );

	/// <summary>
	/// Whether an emplacement on this cell (of this kind, null when it isn't told) fits what is known: an open cell of the right terrain, the kind
	/// isn't known to be elsewhere, no other on the same island and not more than a player can have.
	/// </summary>
	public bool SiteFits( Coord c, EmplacementKind? kind )
	{
		if ( !HasEmplacements || !CanShell( c ) || !Emplacements.FitsTerrain( Shape, kind ?? EmplacementKind.Dummy, c ) || (kind is { } k && !Emplacements.IsKnown( k )) )
		{
			return false;
		}

		var islands = Emplacements.Islands( Shape );
		var known = false;
		var chosen = kind is null or EmplacementKind.Dummy ? 0 : 1;
		foreach ( var s in _sites )
		{
			chosen += s.Cell != c && s.Kind is not null and not EmplacementKind.Dummy ? 1 : 0;
			if ( s.Cell == c )
			{
				known = true;
				if ( kind is not null && s.Kind is not null && s.Kind != kind )
				{
					return false;
				}
			}
			else if ( (kind is not null && s.Kind == kind) || islands[Shape.IndexOf( s.Cell )] == islands[Shape.IndexOf( c )] )
			{
				return false;
			}
		}

		return chosen <= Emplacements.PerSide && (known || _sites.Count < Emplacements.Total);
	}

	/// <summary>Records what a scan or an acting emplacement gave away. A kind once known stays known.</summary>
	public void AddSite( Coord c, EmplacementKind? kind, int reload = 0 )
	{
		var i = _sites.FindIndex( s => s.Cell == c );
		if ( i < 0 )
		{
			_sites.Add( new EmplacementSite( c, kind, false, reload ) );
		}
		else
		{
			_sites[i] = _sites[i] with { Kind = kind ?? _sites[i].Kind, Reload = Math.Max( reload, _sites[i].Reload ) };
		}
	}

	/// <summary>One turn of the shooter is over: every emplacement is one turn closer to acting again.</summary>
	public void CountDownReload()
	{
		for ( var i = 0; i < _sites.Count; i++ )
		{
			_sites[i] = _sites[i] with { Reload = Math.Max( 0, _sites[i].Reload - 1 ) };
		}
	}

	/// <summary>Number of cells in the given state.</summary>
	public int Count( CellState state ) => _counts[state];

	/// <summary>Number of shots recorded (misses, hits, sunk cells and shelled land).</summary>
	public int ShotsFired => Count( CellState.Miss ) + Count( CellState.Hit ) + Count( CellState.Sunk ) + _shelledLand.Count;

	/// <summary>Hit cells that are not known to belong to a sunk ship: the AI's follow-up targets.</summary>
	public int UnresolvedHits => Count( CellState.Hit );

	/// <summary>Classes known to be sunk, in the order they were sunk (empty if <c>RevealOnSunk</c> is <c>Nothing</c>).</summary>
	public IReadOnlyList<ShipClassId> SunkClasses => _sunkClasses;

	/// <summary>Number of ships known to be sunk. With <c>RevealOnSunk.Nothing</c> this stays 0.</summary>
	public int SunkShipCount => _sunkClasses.Count;

	/// <summary>
	/// Ship classes (one entry per ship) that are not known to be sunk. With <c>RevealOnSunk.Nothing</c> that is
	/// always the full fleet, since nothing is revealed.
	/// </summary>
	public IReadOnlyList<ShipClassDef> RemainingShips
	{
		get
		{
			var remaining = Rules.ExpandFleet();
			foreach ( var id in _sunkClasses )
			{
				var i = remaining.FindIndex( d => d.Id == id );
				if ( i >= 0 )
				{
					remaining.RemoveAt( i );
				}
			}

			return remaining;
		}
	}

	/// <summary>True once every ship of the fleet is known to be sunk.</summary>
	public bool AllKnownSunk => Rules.ShipCount > 0 && _sunkClasses.Count >= Rules.ShipCount;

	/// <summary>Areas scanned by a spotter plane, oldest first.</summary>
	public IReadOnlyList<SpottedArea> SpottedAreas => _spotted;

	/// <summary>Records a scan.</summary>
	public void AddSpotted( SpottedArea area ) => _spotted.Add( area );

	/// <summary>Ship cells of a scanned area that are not hit yet, and how many of its cells are still unshot.</summary>
	public (int Ships, int Unshot) LeftIn( SpottedArea area )
	{
		var ships = area.Count;
		var unshot = 0;
		foreach ( var c in area.Cells )
		{
			switch ( StateAt( c ) )
			{
				case CellState.Unknown:
					unshot++;
					break;
				case CellState.Hit:
				case CellState.Sunk:
					ships--;
					break;
			}
		}

		return (Math.Max( 0, ships ), unshot);
	}

	/// <summary>What the scans prove about an unshot cell. <see cref="SpottedState.Unknown"/> for every other cell.</summary>
	public SpottedState SpottedAt( Coord c )
	{
		if ( _spotted.Count == 0 || !CanTarget( c ) )
		{
			return SpottedState.Unknown;
		}

		foreach ( var area in _spotted )
		{
			if ( Array.IndexOf( area.Cells, c ) < 0 )
			{
				continue;
			}

			var (ships, unshot) = LeftIn( area );
			if ( ships == 0 )
			{
				return SpottedState.Empty;
			}

			if ( ships >= unshot )
			{
				return SpottedState.Ship;
			}
		}

		return SpottedState.Unknown;
	}

	/// <summary>Records the area a ship gave away with an order.</summary>
	public void RevealQuarter( ShipClassId ship, int quarter ) => _quarters[ship] = quarter;

	/// <summary>The area a ship is known to be in (<see cref="Quarters"/>), or null when it is unknown or the ship is sunk.</summary>
	public int? QuarterOf( ShipClassId ship ) => _quarters.TryGetValue( ship, out var q ) && !_sunkClasses.Contains( ship ) ? q : null;

	/// <summary>
	/// Records the answer to a shot. A miss or a mine marks the cell <see cref="CellState.Miss"/>, a hit <see cref="CellState.Hit"/>.
	/// A sunk result with a revealed placement turns all its cells into <see cref="CellState.Sunk"/>; a sunk result with
	/// only the class keeps the cell as <see cref="CellState.Hit"/> (the shooter doesn't know which hits belong to the
	/// ship) and counts the class as sunk.
	/// </summary>
	/// <exception cref="InvalidOperationException">The cell can't be targeted (off grid, already shot, or land without emplacements).</exception>
	public void Apply( Coord c, ShotResult result )
	{
		if ( !CanShell( c ) )
		{
			throw new InvalidOperationException( $"{c} can't be targeted" );
		}

		if ( Shape.IsLand( c ) )
		{
			_shelledLand.Add( c );
			if ( result.Outcome == ShotOutcome.Destroyed )
			{
				AddSite( c, result.Emplacement );
				var i = _sites.FindIndex( s => s.Cell == c );
				_sites[i] = _sites[i] with { Destroyed = true, Reload = 0 };
			}

			return;
		}

		switch ( result.Outcome )
		{
			case ShotOutcome.Miss:
				Set( c, CellState.Miss );
				break;
			case ShotOutcome.Mine:
				Set( c, CellState.Miss );
				_sites.Add( new EmplacementSite( c, EmplacementKind.Mine, true, 0 ) );
				break;
			case ShotOutcome.Hit:
				Set( c, CellState.Hit );
				break;
			default:
				Set( c, CellState.Hit );
				if ( result.SunkPlacement is not null )
				{
					MarkSunk( result.SunkPlacement );
				}
				else if ( result.SunkClass is { } id )
				{
					_sunkClasses.Add( id );
				}

				break;
		}
	}

	/// <summary>
	/// Marks a revealed ship as sunk: its cells become <see cref="CellState.Sunk"/> and its class is recorded.
	/// Cells outside the grid or on land are ignored.
	/// </summary>
	public void MarkSunk( ShipPlacement placement )
	{
		foreach ( var c in placement.Cells )
		{
			if ( !Shape.Contains( c ) || Shape.IsLand( c ) )
			{
				continue;
			}

			Set( c, CellState.Sunk );
		}

		_sunkClasses.Add( placement.ClassId );
	}

	/// <summary>Returns an independent copy (for AI look-ahead).</summary>
	public TargetBoard Clone() => new( this );

	private void Set( Coord c, CellState state )
	{
		var i = Shape.IndexOf( c );
		if ( _cells[i] == state )
		{
			return;
		}

		_counts[_cells[i]]--;
		_cells[i] = state;
		_counts[state]++;
	}
}
