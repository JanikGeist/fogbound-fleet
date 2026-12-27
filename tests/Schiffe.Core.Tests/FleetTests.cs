using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;

namespace Schiffe.Core.Tests;

[TestClass]
public class Fleetests
{
	private static ShipPlacement P( string id, string origin, Orientation o, int len )
	{
		Assert.IsTrue( Coord.TryParse( origin, out var c ) );
		return new ShipPlacement( new ShipClassId( id ), c, o, len );
	}

	[TestMethod]
	public void ShipClassIdValidatesAndCompares()
	{
		Assert.ThrowsExactly<ArgumentException>( () => new ShipClassId( "" ) );
		Assert.AreEqual( new ShipClassId( "carrier" ), new ShipClassId( "carrier" ) );
		Assert.AreNotEqual( new ShipClassId( "carrier" ), new ShipClassId( "Carrier" ) );
		Assert.AreEqual( "carrier", new ShipClassId( "carrier" ).ToString() );
		Assert.AreEqual( string.Empty, default( ShipClassId ).Value );
	}

	[TestMethod]
	public void ShipClassDefValidates()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => new ShipClassDef( "x", 0 ) );
		var d = new ShipClassDef( "cruiser", 3 );
		Assert.AreEqual( 3, d.Length );
		Assert.AreEqual( d, new ShipClassDef( new ShipClassId( "cruiser" ), 3 ) );
	}

	[TestMethod]
	public void PlacementCells()
	{
		var h = P( "c", "B2", Orientation.Horizontal, 3 );
		CollectionAssert.AreEqual( new[] { new Coord( 1, 1 ), new Coord( 2, 1 ), new Coord( 3, 1 ) }, h.Cells.ToList() );
		var v = P( "c", "B2", Orientation.Vertical, 3 );
		CollectionAssert.AreEqual( new[] { new Coord( 1, 1 ), new Coord( 1, 2 ), new Coord( 1, 3 ) }, v.Cells.ToList() );
		var first = h.Cells;
		Assert.AreSame( first, h.Cells );
		Assert.IsTrue( h.Covers( new Coord( 3, 1 ) ) );
		Assert.IsFalse( h.Covers( new Coord( 4, 1 ) ) );
		Assert.IsFalse( h.Covers( new Coord( 2, 2 ) ) );
		Assert.IsTrue( v.Covers( new Coord( 1, 3 ) ) );
		Assert.IsFalse( v.Covers( new Coord( 1, 4 ) ) );
		Assert.IsFalse( v.Covers( new Coord( 2, 2 ) ) );
		Assert.ThrowsExactly<ArgumentOutOfRangeException>( () => P( "c", "A1", Orientation.Vertical, 0 ) );
	}

	[TestMethod]
	public void PlacementEquality()
	{
		var a = P( "c", "B2", Orientation.Horizontal, 3 );
		var b = P( "c", "B2", Orientation.Horizontal, 3 );
		_ = a.Cells; // cache must not affect equality
		Assert.AreEqual( a, b );
		Assert.IsTrue( a.Equals( (object)b ) );
		Assert.AreEqual( a.GetHashCode(), b.GetHashCode() );
		Assert.AreNotEqual( a, P( "c", "B2", Orientation.Vertical, 3 ) );
		Assert.IsFalse( a.Equals( null ) );
		Assert.IsFalse( a.Equals( (object)"x" ) );
		Assert.AreEqual( "c B2 Horizontal x3", a.ToString() );
	}

	[TestMethod]
	public void CanonicalBytesLayoutIsFrozen()
	{
		var p = P( "ab", "C2", Orientation.Vertical, 5 );
		byte[] expected =
		{
			2, 0, // id length
			(byte)'a', (byte)'b',
			2, 0, 0, 0, // X
			1, 0, 0, 0, // Y
			1, // vertical
			5, 0, 0, 0, // length
		};
		CollectionAssert.AreEqual( expected, p.ToCanonicalBytes() );
	}

	[TestMethod]
	public void CanonicalBytesAreLittleEndianAndUtf8()
	{
		var p = new ShipPlacement( new ShipClassId( "ü" ), new Coord( 0x01020304, -1 ), Orientation.Horizontal, 258 );
		byte[] expected =
		{
			2, 0, 0xC3, 0xBC,
			4, 3, 2, 1,
			0xFF, 0xFF, 0xFF, 0xFF,
			0,
			2, 1, 0, 0,
		};
		CollectionAssert.AreEqual( expected, p.ToCanonicalBytes() );
	}

	[TestMethod]
	public void CanonicalBytesRejectOverlongId()
	{
		var p = new ShipPlacement( new ShipClassId( new string( 'x', 70000 ) ), new Coord( 0, 0 ), Orientation.Horizontal, 1 );
		Assert.ThrowsExactly<InvalidOperationException>( () => p.ToCanonicalBytes() );
	}

	[TestMethod]
	public void FleetAccessorsAndCanonicalBytes()
	{
		var a = P( "a", "A1", Orientation.Horizontal, 2 );
		var b = P( "b", "A3", Orientation.Vertical, 3 );
		var f = new Fleet( new[] { a, b } );
		Assert.AreEqual( 2, f.Count );
		Assert.AreEqual( 5, f.TotalCells );
		Assert.AreSame( a, f[0] );
		Assert.AreEqual( 0, f.ShipIndexAt( new Coord( 1, 0 ) ) );
		Assert.AreEqual( 1, f.ShipIndexAt( new Coord( 0, 4 ) ) );
		Assert.AreEqual( -1, f.ShipIndexAt( new Coord( 5, 5 ) ) );
		var bytes = f.ToCanonicalBytes();
		Assert.AreEqual( 2, bytes[0] );
		Assert.AreEqual( 0, bytes[1] );
		CollectionAssert.AreEqual( a.ToCanonicalBytes(), bytes.Skip( 2 ).Take( a.ToCanonicalBytes().Length ).ToArray() );
		Assert.AreEqual( 2 + a.ToCanonicalBytes().Length + b.ToCanonicalBytes().Length, bytes.Length );
		Assert.ThrowsExactly<ArgumentNullException>( () => new Fleet( null! ) );
	}
}
