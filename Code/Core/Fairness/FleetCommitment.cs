#nullable enable

using System;
using System.Collections.Generic;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Rules;

namespace Schiffe.Core.Fairness;

/// <summary>Result of checking one mid-match Sunk reveal.</summary>
public enum SunkRevealStatus
{
	/// <summary>Placement matches the commitment, is legal, and every cell was hit.</summary>
	Ok,
	/// <summary>Bytes and salt do not match commitment <c>shipIndex</c> (or the index/salt is invalid).</summary>
	CommitmentMismatch,
	/// <summary>The committed bytes are not a canonical placement.</summary>
	Malformed,
	/// <summary>The placement is not legal on this map and rule set (class, length, bounds, land, overlap, adjacency).</summary>
	IllegalPlacement,
	/// <summary>Some cell of the revealed ship is not a recorded hit on the attacker's board.</summary>
	CellsNotAllHit,
}

/// <summary>
/// Domain wiring of the fairness primitives (architecture §6.2): commitments from a <see cref="Fleet"/> and the
/// two verifications, mid-match (one sunk ship) and end-of-match (whole fleet). Cells are always derived from the
/// committed canonical bytes.
/// </summary>
public static class FleetCommitment
{
	/// <summary>Commits to a fleet; ship number = <see cref="Fleet"/> index. <paramref name="salts"/> stay private until reveal.</summary>
	public static FleetCommitments Create( ReadOnlySpan<byte> matchId, int seat, Fleet fleet, IRandomBytes random, out Salt[] salts )
	{
		var bytes = new List<byte[]>( fleet.Count );
		foreach ( var s in fleet.Ships )
		{
			bytes.Add( s.ToCanonicalBytes() );
		}

		return FleetCommitments.Create( matchId, seat, bytes, random, out salts );
	}

	/// <summary>Builds the reveal records for a whole fleet (index order) from the salts returned by <see cref="Create"/>.</summary>
	public static List<RevealedShip> Reveal( Fleet fleet, IReadOnlyList<Salt> salts )
	{
		var list = new List<RevealedShip>( fleet.Count );
		for ( var i = 0; i < fleet.Count; i++ )
		{
			list.Add( new RevealedShip( i, fleet[i].ToCanonicalBytes(), salts[i] ) );
		}

		return list;
	}

	/// <summary>
	/// Checks a Sunk reveal during the match. Call after the final hit has been recorded on <paramref name="board"/>
	/// (the attacker's view of the defender). <paramref name="alreadyRevealed"/> are the defender's earlier sunk ships,
	/// used for overlap/adjacency checks.
	/// </summary>
	public static SunkRevealStatus VerifySunkReveal(
		ReadOnlySpan<byte> matchId, int seat, FleetCommitments commitments, int shipIndex,
		byte[] canonicalBytes, Salt salt, TargetBoard board, out ShipPlacement? placement,
		IReadOnlyList<ShipPlacement>? alreadyRevealed = null )
	{
		placement = null;
		if ( !commitments.Verify( matchId, seat, shipIndex, canonicalBytes, salt ) )
		{
			return SunkRevealStatus.CommitmentMismatch;
		}

		if ( !TryDecode( canonicalBytes, board.Shape, out var decoded ) )
		{
			return SunkRevealStatus.Malformed;
		}

		var def = board.Rules.FindClass( decoded.ClassId );
		if ( def is null || def.Length != decoded.Length )
		{
			return SunkRevealStatus.IllegalPlacement;
		}

		var check = PlacementValidator.CheckPlacement( board.Shape, board.Rules.Adjacency, decoded, alreadyRevealed ?? Array.Empty<ShipPlacement>() );
		if ( !check.IsValid )
		{
			return SunkRevealStatus.IllegalPlacement;
		}

		foreach ( var c in decoded.Cells )
		{
			if ( board.StateAt( c ) != CellState.Hit )
			{
				return SunkRevealStatus.CellsNotAllHit;
			}
		}

		placement = decoded;
		return SunkRevealStatus.Ok;
	}

	/// <summary>
	/// End-of-match verification: reveals against commitments, then the whole fleet against
	/// <see cref="PlacementValidator.ValidateFleet"/> (class lengths, composition, adjacency, land), then every answer
	/// replayed against the cells decoded from the committed bytes.
	/// </summary>
	public static VerificationResult VerifyFleet(
		ReadOnlySpan<byte> matchId, int seat, FleetCommitments commitments, IReadOnlyList<RevealedShip> reveals,
		IReadOnlyList<AnswerRecord> answers, GridShape grid, RuleSet rules )
	{
		return AnswerLog.Verify( matchId, seat, commitments, reveals, answers,
			bytes => TryDecode( bytes, grid, out var p ) ? ToCells( p ) : null,
			revealed =>
			{
				var ordered = new ShipPlacement?[revealed.Count];
				foreach ( var r in revealed )
				{
					if ( r.Index < 0 || r.Index >= ordered.Length
						|| !TryDecode( r.CanonicalBytes, grid, out var p ) )
					{
						return false;
					}

					ordered[r.Index] = p;
				}

				var ships = new List<ShipPlacement>( ordered.Length );
				foreach ( var p in ordered )
				{
					if ( p is null )
					{
						return false;
					}

					ships.Add( p );
				}

				return PlacementValidator.ValidateFleet( grid, rules, new Fleet( ships ) ).IsValid;
			} );
	}

	private static bool TryDecode( byte[] bytes, GridShape grid, out ShipPlacement placement )
	{
		// A length beyond the grid can never be legal; rejecting it here also bounds the cell allocation.
		return ShipPlacement.TryFromCanonicalBytes( bytes, out placement ) && placement.Length <= Math.Max( grid.Width, grid.Height );
	}

	private static IReadOnlyList<(int X, int Y)> ToCells( ShipPlacement p )
	{
		var cells = new (int X, int Y)[p.Length];
		for ( var i = 0; i < cells.Length; i++ )
		{
			cells[i] = (p.Cells[i].X, p.Cells[i].Y);
		}

		return cells;
	}
}
