#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Orders;

namespace Schiffe.Core.Match;

/// <summary>
/// Public statistics of one seat in a finished match (the GDD §6.3 result screen). Everything is derived from the
/// match's own events, so the numbers match what the players saw, and nothing hidden leaks in.
/// </summary>
/// <param name="Seat">Seat index, 0 or 1.</param>
/// <param name="ShotsFired">Shots that left the barrel. Every bombed or shelled cell of an order counts; a torpedo counts the cells it reached. Salvo shots that were dropped because the match ended mid-volley count here too.</param>
/// <param name="Hits">Shots that were answered Hit or Sunk.</param>
/// <param name="Accuracy">Hits divided by shots fired; 0 when the seat fired nothing.</param>
/// <param name="LongestHitStreak">Longest run of consecutive own shots that hit or sank a ship, across turns.</param>
/// <param name="TurnsTaken">Turns in which the seat fired at least one shot. A timed-out turn doesn't count.</param>
/// <param name="ShipsSunk">Enemy ships this seat sank. Counted from the defender's ships afloat, so it is also right when sinks are hidden.</param>
/// <param name="ShipsLost">Own ships this seat lost.</param>
/// <param name="MissesAfterFirstHit">Own shots that missed after this seat's first hit of the match (any ship). Zero when it never hit.</param>
public sealed record SeatStats( int Seat, int ShotsFired, int Hits, double Accuracy, int LongestHitStreak, int TurnsTaken, int ShipsSunk, int ShipsLost, int MissesAfterFirstHit );

/// <summary>The result of a finished match: winner, reason and per-seat statistics.</summary>
public sealed class MatchStats
{
	private MatchStats( int winner, FinishReason reason, SeatStats[] seats )
	{
		Winner = winner;
		Reason = reason;
		_seats = seats;
	}

	private readonly SeatStats[] _seats;

	/// <summary>The winning seat (0 or 1).</summary>
	public int Winner { get; }

	/// <summary>Why the match ended.</summary>
	public FinishReason Reason { get; }

	/// <summary>Per-seat statistics; <paramref name="seat"/> is 0 or 1.</summary>
	public SeatStats Seat( int seat ) => _seats[seat];

	/// <summary>Turns played by both seats together (each turn counted once, extra shots included).</summary>
	public int TotalTurns => _seats[0].TurnsTaken + _seats[1].TurnsTaken;

	/// <summary>
	/// Computes the statistics of a finished match. The record is replayed first, so a tampered log is refused.
	/// Throws <see cref="ArgumentException"/> when the record is not finished or does not replay to its recorded outcome.
	/// </summary>
	public static MatchStats From( MatchRecord record )
	{
		ArgumentNullException.ThrowIfNull( record );
		if ( record.Winner is not { } winner || record.Reason is not { } reason )
		{
			throw new ArgumentException( "the match is not finished", nameof( record ) );
		}

		var replay = MatchReplayer.Replay( record );
		if ( !replay.Success )
		{
			throw new ArgumentException( "the record does not replay to its recorded outcome", nameof( record ) );
		}

		var shots = new int[2];
		var hits = new int[2];
		var streak = new int[2];
		var longest = new int[2];
		var turns = new int[2];
		var sunk = new int[2];
		var lost = new int[2];
		var firstHitSeen = new bool[2];
		var missesAfterFirstHit = new int[2];
		var afloat = new[] { record.Settings.Rules.ShipCount, record.Settings.Rules.ShipCount };
		// A turn counts once for its seat, the first time it fires. An extra shot continues the same turn, and a timed-out
		// turn never fires, so it doesn't count.
		var turnCounted = false;
		var torpedo = false;

		foreach ( var e in replay.Match.DrainEvents() )
		{
			switch ( e )
			{
				case TurnStarted t:
					if ( t.Cause != TurnCause.ExtraShot )
					{
						turnCounted = false;
					}

					torpedo = false;

					break;

				case AdminActed { Command: { Action: AdminAction.Repair or AdminAction.Shell } c }:
					afloat[c.Seat] = c.ShipsAfloat;
					break;

				case AdminActed { Command: { Action: AdminAction.ResetSide } c }:
					afloat[c.Seat] = record.Settings.Rules.ShipCount;
					break;

				case OrderGiven o:
					torpedo = o.Order.Kind == OrderKind.Torpedo;
					break;

				case ShotFired f:
					shots[f.Attacker] += torpedo ? 0 : 1;
					if ( !turnCounted )
					{
						turnCounted = true;
						turns[f.Attacker]++;
					}

					break;

				case ShotResolved r:
					var a = r.Attacker;
					shots[a] += torpedo ? 1 : 0;
					if ( r.Result.Outcome is ShotOutcome.Miss or ShotOutcome.Mine )
					{
						streak[a] = 0;
						if ( firstHitSeen[a] )
						{
							missesAfterFirstHit[a]++;
						}
					}
					else
					{
						hits[a]++;
						streak[a]++;
						firstHitSeen[a] |= r.Result.Outcome != ShotOutcome.Destroyed;
						longest[a] = Math.Max( longest[a], streak[a] );
					}

					// Ships lost are the drop in the defender's afloat count: a sink is reported as Hit under RevealOnSunk.Nothing.
					var drop = afloat[r.Defender] - r.DefenderShipsAfloat;
					if ( drop > 0 )
					{
						sunk[a] += drop;
						lost[r.Defender] += drop;
						afloat[r.Defender] = r.DefenderShipsAfloat;
					}

					break;
			}
		}

		var seats = new SeatStats[2];
		for ( var seat = 0; seat < 2; seat++ )
		{
			var accuracy = shots[seat] == 0 ? 0.0 : hits[seat] / (double)shots[seat];
			seats[seat] = new SeatStats( seat, shots[seat], hits[seat], accuracy, longest[seat], turns[seat], sunk[seat], lost[seat], missesAfterFirstHit[seat] );
		}

		return new MatchStats( winner, reason, seats );
	}
}
