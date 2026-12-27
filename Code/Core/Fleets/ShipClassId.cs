#nullable enable

using System;

namespace Schiffe.Core.Fleets;

/// <summary>String-backed identifier of a ship class, e.g. "carrier". Compared ordinally and case-sensitively.</summary>
public readonly record struct ShipClassId
{
	private readonly string? _value;

	/// <summary>Creates an id. The value must not be null or empty.</summary>
	public ShipClassId( string value )
	{
		if ( string.IsNullOrEmpty( value ) )
		{
			throw new ArgumentException( "ship class id must not be empty", nameof( value ) );
		}

		_value = value;
	}

	/// <summary>The id text, never null for a constructed id (empty for <c>default</c>).</summary>
	public string Value => _value ?? string.Empty;

	/// <inheritdoc />
	public override string ToString() => Value;
}
