#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Online;

/// <summary>
/// Compact, deterministic binary encoding of <see cref="OnlineMessage"/>s. Layout: one tag byte, then the fields;
/// integers are big-endian, strings and byte arrays carry a 2-byte length, lists a 1-byte count. The decoder is strict:
/// every size and range is checked, trailing bytes are refused, and garbage yields <c>false</c> (never an exception).
/// </summary>
public static class MessageCodec
{
	private const int MaxString = 64;
	private const int MaxBytes = 256;
	private const int MaxCoordinate = 1000;
	private const int MaxFleetEntries = 16;
	private const int MaxTimerSeconds = 3600;
	private const int NoQuarter = Orders.Quarters.Count;

	private enum Tag : byte
	{
		Hello = 1, Config, FleetCommitment, CoinCommit, CoinReveal, Fire, Answer, FinalReveal,
		Verdict, Forfeit, RematchRequest, RematchAccept, Ping, TimeoutNotice, Order, ScanAnswer,
		DefenceAnswer, AreaAnswer,
	}

	/// <summary>Encodes a message.</summary>
	/// <exception cref="ArgumentException">Unknown message type, or a field that doesn't fit the wire format.</exception>
	public static byte[] Encode( OnlineMessage message )
	{
		var w = new Writer();
		switch ( message )
		{
			case Hello m:
				w.U8( (byte)Tag.Hello );
				w.U16( m.ProtocolVersion );
				break;
			case MatchConfigMessage m:
				w.U8( (byte)Tag.Config );
				w.Str( m.MatchId );
				w.Str( m.MapId );
				WriteRules( w, m.Rules );
				w.U64( m.CosmeticSeed );
				break;
			case FleetCommitmentMessage m:
				w.U8( (byte)Tag.FleetCommitment );
				w.U8( m.Commitments.Count );
				foreach ( var c in m.Commitments )
				{
					w.Raw( c.Bytes );
				}

				w.U8( m.Emplacements is null ? 0 : 1 );
				if ( m.Emplacements is { } sites )
				{
					w.Raw( sites.Bytes );
				}

				break;
			case CoinTossCommit m:
				w.U8( (byte)Tag.CoinCommit );
				w.Raw( m.Commitment.Bytes );
				break;
			case CoinTossReveal m:
				w.U8( (byte)Tag.CoinReveal );
				w.Blob( m.Nonce );
				break;
			case Fire m:
				w.U8( (byte)Tag.Fire );
				w.I32( m.TurnNumber );
				w.U8( m.Targets.Count );
				foreach ( var c in m.Targets )
				{
					w.I32( c.X );
					w.I32( c.Y );
				}

				break;
			case Answer m:
				w.U8( (byte)Tag.Answer );
				w.I32( m.Target.X );
				w.I32( m.Target.Y );
				w.U8( (byte)m.Outcome );
				w.U16( m.ShipsAfloat );
				w.U8( (m.SunkClass is null ? 0 : 1) | (m.Reveal is null ? 0 : 2) | (m.Emplacement is null ? 0 : 4) );
				if ( m.SunkClass is not null )
				{
					w.Str( m.SunkClass );
				}

				if ( m.Reveal is { } r )
				{
					WriteReveal( w, r.ShipIndex, r.PlacementBytes, r.Salt );
				}

				if ( m.Emplacement is { } kind )
				{
					w.U8( (int)kind );
				}

				break;
			case FinalReveal m:
				w.U8( (byte)Tag.FinalReveal );
				w.U8( m.Ships.Count );
				foreach ( var s in m.Ships )
				{
					WriteReveal( w, s.Index, s.CanonicalBytes, s.Salt );
				}

				w.U8( m.Emplacements is null ? 0 : 1 );
				if ( m.Emplacements is { } built )
				{
					WriteEmplacements( w, built.Emplacements );
					w.Raw( built.Salt.Bytes );
				}

				break;
			case Verdict m:
				w.U8( (byte)Tag.Verdict );
				w.I32( m.Winner );
				w.U8( (byte)m.Reason );
				w.I32( m.Culprit );
				break;
			case Forfeit:
				w.U8( (byte)Tag.Forfeit );
				break;
			case RematchRequest:
				w.U8( (byte)Tag.RematchRequest );
				break;
			case RematchAccept:
				w.U8( (byte)Tag.RematchAccept );
				break;
			case Ping m:
				w.U8( (byte)Tag.Ping );
				w.I32( m.Sequence );
				break;
			case TimeoutNotice m:
				w.U8( (byte)Tag.TimeoutNotice );
				w.I32( m.Seat );
				w.I32( m.TurnNumber );
				w.I32( m.Consecutive );
				break;
			case OrderMessage m:
				w.U8( (byte)Tag.Order );
				w.I32( m.TurnNumber );
				w.U8( (int)m.Order.Kind );
				w.I32( m.Order.Aim.X );
				w.I32( m.Order.Aim.Y );
				w.U8( m.Order.Rotation );
				w.U8( m.Strength );
				w.U8( m.Quarter ?? NoQuarter );
				w.U8( m.Order.Targets.Length );
				foreach ( var c in m.Order.Targets )
				{
					w.I32( c.X );
					w.I32( c.Y );
				}

				break;
			case ScanAnswer m:
				w.U8( (byte)Tag.ScanAnswer );
				w.U8( m.Count );
				w.U8( m.Sites?.Count ?? 0 );
				foreach ( var c in m.Sites ?? Array.Empty<Coord>() )
				{
					w.I32( c.X );
					w.I32( c.Y );
				}

				break;
			case DefenceAnswer m:
				w.U8( (byte)Tag.DefenceAnswer );
				WriteEmplacements( w, m.Acting );
				break;
			case AreaAnswer m:
				w.U8( (byte)Tag.AreaAnswer );
				w.U8( m.Area );
				break;
			default:
				throw new ArgumentException( "unknown message type", nameof( message ) );
		}

		return w.ToArray();
	}

	/// <summary>Decodes a message. Returns false (and <c>null</c>) for anything that is not exactly a well-formed message.</summary>
	public static bool TryDecode( ReadOnlySpan<byte> data, out OnlineMessage? message )
	{
		message = null;
		if ( data.Length == 0 || data.Length > OnlineProtocol.MaxMessageBytes )
		{
			return false;
		}

		try
		{
			var r = new Reader( data.ToArray() );
			message = Read( r );
			r.Finish();
			return true;
		}
		catch ( MalformedException )
		{
			message = null;
			return false;
		}
		catch ( ArgumentException )
		{
			// Domain constructors (ship class ids, rule sets) refuse values the byte-level checks let through.
			message = null;
			return false;
		}
	}

	private static OnlineMessage Read( Reader r )
	{
		switch ( (Tag)r.U8() )
		{
			case Tag.Hello:
				return new Hello( r.U16() );
			case Tag.Config:
				return new MatchConfigMessage( r.Str( true ), r.Str( true ), ReadRules( r ), r.U64() );
			case Tag.FleetCommitment:
				{
					var list = new List<Commitment>();
					var n = r.Count( OnlineProtocol.MaxShips );
					for ( var i = 0; i < n; i++ )
					{
						list.Add( new Commitment( r.Raw( Sha256.HashSize ) ) );
					}

					return new FleetCommitmentMessage( list, r.Bool() ? new Commitment( r.Raw( Sha256.HashSize ) ) : null );
				}

			case Tag.CoinCommit:
				return new CoinTossCommit( new Commitment( r.Raw( Sha256.HashSize ) ) );
			case Tag.CoinReveal:
				return new CoinTossReveal( r.Blob() );
			case Tag.Fire:
				{
					var turn = r.I32();
					var n = r.Count( OnlineProtocol.MaxShips );
					var list = new List<Coord>();
					for ( var i = 0; i < n; i++ )
					{
						list.Add( ReadCoord( r ) );
					}

					return new Fire( turn, list );
				}

			case Tag.Answer:
				{
					var target = ReadCoord( r );
					var outcome = r.U8();
					if ( outcome > (byte)ShotOutcome.Mine )
					{
						throw new MalformedException();
					}

					var afloat = r.U16();
					var flags = r.U8();
					if ( flags > 7 )
					{
						throw new MalformedException();
					}

					var cls = (flags & 1) != 0 ? r.Str( true ) : null;
					var reveal = (flags & 2) != 0 ? ReadReveal( r ) : null;
					EmplacementKind? kind = (flags & 4) != 0 ? ReadKind( r ) : null;
					return new Answer( target, (ShotOutcome)outcome, afloat, cls, reveal is { } v ? new SunkReveal( v.Index, v.CanonicalBytes, v.Salt ) : null, kind );
				}

			case Tag.FinalReveal:
				{
					var n = r.Count( OnlineProtocol.MaxShips );
					var list = new List<RevealedShip>();
					for ( var i = 0; i < n; i++ )
					{
						list.Add( ReadReveal( r ) );
					}

					return new FinalReveal( list, r.Bool() ? new EmplacementReveal( ReadEmplacements( r ), new Salt( r.Raw( Salt.Size ) ) ) : null );
				}

			case Tag.Verdict:
				{
					var winner = r.I32();
					var reason = r.U8();
					if ( reason > (byte)OnlineEndReason.VersionMismatch || winner is < -1 or > 1 )
					{
						throw new MalformedException();
					}

					var culprit = r.I32();
					if ( culprit is < -1 or > 1 )
					{
						throw new MalformedException();
					}

					return new Verdict( winner, (OnlineEndReason)reason, culprit );
				}

			case Tag.Forfeit:
				return new Forfeit();
			case Tag.RematchRequest:
				return new RematchRequest();
			case Tag.RematchAccept:
				return new RematchAccept();
			case Tag.Ping:
				return new Ping( r.I32() );
			case Tag.TimeoutNotice:
				return new TimeoutNotice( r.I32(), r.I32(), r.I32() );
			case Tag.Order:
				{
					var turn = r.I32();
					var kind = (OrderKind)r.Limited( (int)OrderKind.RapidFire );
					var aim = ReadCoord( r );
					var rotation = r.Limited( 3 );
					var strength = r.U8();
					var quarter = r.Limited( NoQuarter );
					var targets = new Coord[r.Count( OnlineProtocol.MaxShips )];
					for ( var i = 0; i < targets.Length; i++ )
					{
						targets[i] = ReadCoord( r );
					}

					return new OrderMessage( turn, new FleetOrder( kind, aim, rotation, targets ), strength, quarter == NoQuarter ? null : quarter );
				}

			case Tag.ScanAnswer:
				{
					var found = r.U8();
					var sites = new Coord[r.Count( Emplacements.Total )];
					for ( var i = 0; i < sites.Length; i++ )
					{
						sites[i] = ReadCoord( r );
					}

					return new ScanAnswer( found, sites );
				}

			case Tag.DefenceAnswer:
				return new DefenceAnswer( ReadEmplacements( r ) );
			case Tag.AreaAnswer:
				return new AreaAnswer( r.Limited( NoQuarter - 1 ) );
			default:
				throw new MalformedException();
		}
	}

	private static Coord ReadCoord( Reader r )
	{
		var x = r.I32();
		var y = r.I32();
		if ( Math.Abs( (long)x ) > MaxCoordinate || Math.Abs( (long)y ) > MaxCoordinate )
		{
			throw new MalformedException();
		}

		return new Coord( x, y );
	}

	private static void WriteEmplacements( Writer w, IReadOnlyList<Emplacement> list )
	{
		w.U8( list.Count );
		foreach ( var e in list )
		{
			w.U8( (int)e.Kind );
			w.I32( e.Cell.X );
			w.I32( e.Cell.Y );
		}
	}

	private static Emplacement[] ReadEmplacements( Reader r )
	{
		var list = new Emplacement[r.Count( Emplacements.Total )];
		for ( var i = 0; i < list.Length; i++ )
		{
			list[i] = new Emplacement( ReadKind( r ), ReadCoord( r ) );
		}

		return list;
	}

	private static EmplacementKind ReadKind( Reader r ) => (EmplacementKind)r.Limited( (int)EmplacementKind.Mine );

	private static void WriteReveal( Writer w, int index, byte[] bytes, Salt salt )
	{
		w.U8( index );
		w.Blob( bytes );
		w.Raw( salt.Bytes );
	}

	private static RevealedShip ReadReveal( Reader r )
	{
		var index = r.U8();
		var bytes = r.Blob();
		return new RevealedShip( index, bytes, new Salt( r.Raw( Salt.Size ) ) );
	}

	private static void WriteRules( Writer w, RuleSet rules )
	{
		w.Str( rules.Id );
		w.U8( rules.Fleet.Count );
		foreach ( var e in rules.Fleet )
		{
			w.Str( e.Class.Id.Value );
			w.U16( e.Class.Length );
			w.U8( e.Count );
		}

		w.U8( (byte)rules.Adjacency );
		w.U8( (byte)rules.ShotPolicy.Kind );
		w.U16( rules.ShotPolicy.Count );
		w.U8( rules.ExtraShotOnHit ? 1 : 0 );
		w.U8( (byte)rules.RevealOnSunk );
		w.I32( rules.TurnTimerSeconds ?? 0 );
		w.I32( rules.PlacementTimerSeconds ?? 0 );
		w.U8( rules.FleetOrders ? 1 : 0 );
		w.U8( rules.Emplacements ? 1 : 0 );
	}

	private static RuleSet ReadRules( Reader r )
	{
		var rules = new RuleSet { Id = r.Str( false ) };
		var n = r.Count( MaxFleetEntries );
		for ( var i = 0; i < n; i++ )
		{
			var id = r.Str( true );
			var length = r.U16();
			var count = r.U8();
			if ( length is < 1 or > 64 )
			{
				throw new MalformedException();
			}

			rules.Fleet.Add( new FleetEntry( new ShipClassDef( id, length ), count ) );
		}

		rules.Adjacency = (AdjacencyRule)r.Limited( (int)AdjacencyRule.NoContact );
		var kind = (ShotPolicyKind)r.Limited( (int)ShotPolicyKind.Fixed );
		rules.ShotPolicy = new ShotPolicy( kind, r.U16() );
		rules.ExtraShotOnHit = r.Bool();
		rules.RevealOnSunk = (RevealOnSunk)r.Limited( (int)RevealOnSunk.Nothing );
		rules.TurnTimerSeconds = r.Timer();
		rules.PlacementTimerSeconds = r.Timer();
		rules.FleetOrders = r.Bool();
		rules.Emplacements = r.Bool();
		return rules;
	}

	private sealed class MalformedException : Exception
	{
	}

	private sealed class Writer
	{
		private readonly List<byte> _bytes = new();

		public void U8( int v )
		{
			if ( v is < 0 or > 255 )
			{
				throw new ArgumentException( "value does not fit a byte" );
			}

			_bytes.Add( (byte)v );
		}

		public void U16( int v )
		{
			if ( v is < 0 or > 65535 )
			{
				throw new ArgumentException( "value does not fit 16 bits" );
			}

			_bytes.Add( (byte)(v >> 8) );
			_bytes.Add( (byte)v );
		}

		public void I32( int v )
		{
			_bytes.Add( (byte)(v >> 24) );
			_bytes.Add( (byte)(v >> 16) );
			_bytes.Add( (byte)(v >> 8) );
			_bytes.Add( (byte)v );
		}

		public void U64( ulong v )
		{
			for ( var s = 56; s >= 0; s -= 8 )
			{
				_bytes.Add( (byte)(v >> s) );
			}
		}

		public void Raw( ReadOnlySpan<byte> b )
		{
			foreach ( var x in b )
			{
				_bytes.Add( x );
			}
		}

		public void Blob( byte[] b )
		{
			if ( b.Length > MaxBytes )
			{
				throw new ArgumentException( "blob too large" );
			}

			U16( b.Length );
			Raw( b );
		}

		public void Str( string s )
		{
			var b = Encoding.UTF8.GetBytes( s );
			if ( b.Length > MaxString )
			{
				throw new ArgumentException( "string too long" );
			}

			U16( b.Length );
			Raw( b );
		}

		public byte[] ToArray() => _bytes.ToArray();
	}

	private sealed class Reader
	{
		private readonly byte[] _data;
		private int _pos;

		public Reader( byte[] data ) => _data = data;

		public void Finish()
		{
			if ( _pos != _data.Length )
			{
				throw new MalformedException();
			}
		}

		public int U8()
		{
			Need( 1 );
			return _data[_pos++];
		}

		public int U16()
		{
			Need( 2 );
			var v = (_data[_pos] << 8) | _data[_pos + 1];
			_pos += 2;
			return v;
		}

		public int I32()
		{
			Need( 4 );
			var v = (_data[_pos] << 24) | (_data[_pos + 1] << 16) | (_data[_pos + 2] << 8) | _data[_pos + 3];
			_pos += 4;
			return v;
		}

		public ulong U64()
		{
			Need( 8 );
			ulong v = 0;
			for ( var i = 0; i < 8; i++ )
			{
				v = (v << 8) | _data[_pos++];
			}

			return v;
		}

		public ReadOnlySpan<byte> Raw( int n )
		{
			Need( n );
			var s = new ReadOnlySpan<byte>( _data, _pos, n );
			_pos += n;
			return s;
		}

		public byte[] Blob()
		{
			var n = U16();
			if ( n > MaxBytes )
			{
				throw new MalformedException();
			}

			return Raw( n ).ToArray();
		}

		public string Str( bool nonEmpty )
		{
			var n = U16();
			if ( n > MaxString || (nonEmpty && n == 0) )
			{
				throw new MalformedException();
			}

			try
			{
				return new UTF8Encoding( false, true ).GetString( Raw( n ) );
			}
			catch ( ArgumentException )
			{
				throw new MalformedException();
			}
		}

		public int Count( int max )
		{
			var n = U8();
			if ( n > max )
			{
				throw new MalformedException();
			}

			return n;
		}

		public bool Bool()
		{
			var v = U8();
			if ( v > 1 )
			{
				throw new MalformedException();
			}

			return v == 1;
		}

		/// <summary>Reads a byte that must not exceed <paramref name="max"/> (enums with contiguous values).</summary>
		public int Limited( int max )
		{
			var v = U8();
			if ( v > max )
			{
				throw new MalformedException();
			}

			return v;
		}

		public int? Timer()
		{
			var v = I32();
			if ( v < 0 || v > MaxTimerSeconds )
			{
				throw new MalformedException();
			}

			return v == 0 ? null : v;
		}

		private void Need( int n )
		{
			if ( n < 0 || _data.Length - _pos < n )
			{
				throw new MalformedException();
			}
		}
	}
}
