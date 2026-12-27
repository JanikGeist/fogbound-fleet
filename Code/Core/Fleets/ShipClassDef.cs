#nullable enable

using System;

namespace Schiffe.Core.Fleets;

/// <summary>A kind of ship: its id and how many cells it covers.</summary>
public sealed record ShipClassDef
{
	/// <summary>Creates a ship class. <paramref name="length"/> must be at least 1.</summary>
	public ShipClassDef( ShipClassId id, int length )
	{
		if ( length < 1 )
		{
			throw new ArgumentOutOfRangeException( nameof( length ), "must be at least 1" );
		}

		Id = id;
		Length = length;
	}

	/// <summary>Convenience overload that builds the id from text.</summary>
	public ShipClassDef( string id, int length ) : this( new ShipClassId( id ), length )
	{
	}

	/// <summary>Class id.</summary>
	public ShipClassId Id { get; }

	/// <summary>Number of cells.</summary>
	public int Length { get; }
}
