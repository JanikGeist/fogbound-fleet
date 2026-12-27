#nullable enable

using System;
using System.Collections.Generic;

namespace Schiffe.Core.Fairness;

/// <summary>What a defender claimed for a shot.</summary>
public enum ShotOutcomeKind
{
	/// <summary>Nothing there.</summary>
	Miss,
	/// <summary>A ship was hit but not sunk.</summary>
	Hit,
	/// <summary>The hit sank a ship (<see cref="AnswerRecord.ShipIndex"/>).</summary>
	Sunk,
}

/// <summary>One recorded answer, in the order the shots were fired.</summary>
/// <param name="X">Shot column.</param>
/// <param name="Y">Shot row.</param>
/// <param name="Outcome">What the defender claimed.</param>
/// <param name="ShipIndex">Sunk ship index; ignored unless <paramref name="Outcome"/> is Sunk.</param>
public readonly record struct AnswerRecord( int X, int Y, ShotOutcomeKind Outcome, int ShipIndex = -1 );

/// <summary>
/// A fully revealed ship. Deliberately carries no cells: the occupied cells are always derived from
/// <see cref="CanonicalBytes"/> (the committed data) by <see cref="AnswerLog.Verify"/>, so a defender cannot commit
/// placement P and report cells Q.
/// </summary>
/// <param name="Index">Ship index used in the commitment.</param>
/// <param name="CanonicalBytes">Canonical placement bytes that were committed.</param>
/// <param name="Salt">The ship's salt.</param>
public sealed record RevealedShip( int Index, byte[] CanonicalBytes, Salt Salt );

/// <summary>Kind of a <see cref="VerificationResult"/>.</summary>
public enum VerificationKind
{
	/// <summary>Every check passed.</summary>
	Ok,
	/// <summary>Revealed placement and salt do not match commitment <c>Index</c>.</summary>
	CommitmentMismatch,
	/// <summary>No (or duplicate/out-of-range) reveal for ship <c>Index</c>.</summary>
	MissingReveal,
	/// <summary>The revealed fleet is illegal (callback said no, overlapping or empty ships).</summary>
	RulesViolation,
	/// <summary>A recorded answer contradicts the true fleet.</summary>
	LyingAnswer,
	/// <summary>Sunk was announced before the last cell of ship <c>Index</c> was hit.</summary>
	SunkTooEarly,
	/// <summary>The last cell of ship <c>Index</c> was hit but Sunk was not announced.</summary>
	SunkTooLate,
	/// <summary>The same cell was answered twice.</summary>
	DuplicateShot,
}

/// <summary>Outcome of <see cref="AnswerLog.Verify"/>.</summary>
public sealed record VerificationResult( VerificationKind Kind, int Index = -1, (int X, int Y)? Coord = null, ShotOutcomeKind? Claimed = null, ShotOutcomeKind? Actual = null )
{
	/// <summary>True when the defender played honestly.</summary>
	public bool IsOk => Kind == VerificationKind.Ok;

	/// <summary>Everything verified.</summary>
	public static VerificationResult Ok { get; } = new( VerificationKind.Ok );
}

/// <summary>
/// End-of-match verification (ADR-0004 §6.2 step 5): checks the reveals against the commitments, then replays
/// every recorded answer against the true fleet.
/// </summary>
public static class AnswerLog
{
	/// <summary>
	/// Verifies a defender. Order of checks: reveals vs. commitments, rules callback, then answers in shot order.
	/// </summary>
	/// <param name="matchId">Match identifier bound into the commitments.</param>
	/// <param name="seat">The defender's seat.</param>
	/// <param name="commitments">Commitments the defender published at placement.</param>
	/// <param name="reveals">The fully revealed fleet.</param>
	/// <param name="answers">All answers the defender gave, in order.</param>
	/// <param name="cellsOf">
	/// Decodes committed canonical bytes into the occupied cells, or null when they are malformed (reported as a rules
	/// violation). This is the only source of cells, so they cannot differ from the commitment.
	/// </param>
	/// <param name="rulesCheck">Caller-supplied rules validator for the revealed fleet; null skips it.</param>
	public static VerificationResult Verify(
		ReadOnlySpan<byte> matchId, int seat, FleetCommitments commitments,
		IReadOnlyList<RevealedShip> reveals, IReadOnlyList<AnswerRecord> answers,
		Func<byte[], IReadOnlyList<(int X, int Y)>?> cellsOf,
		Func<IReadOnlyList<RevealedShip>, bool>? rulesCheck = null )
	{
		var byIndex = new RevealedShip?[commitments.Count];
		foreach ( var r in reveals )
		{
			if ( r.Index < 0 || r.Index >= byIndex.Length || byIndex[r.Index] != null )
				return new VerificationResult( VerificationKind.MissingReveal, r.Index );
			byIndex[r.Index] = r;
		}

		for ( var i = 0; i < byIndex.Length; i++ )
		{
			var r = byIndex[i];
			if ( r == null )
				return new VerificationResult( VerificationKind.MissingReveal, i );
			if ( !commitments.Verify( matchId, seat, i, r.CanonicalBytes, r.Salt ) )
				return new VerificationResult( VerificationKind.CommitmentMismatch, i );
		}

		var owner = new Dictionary<(int, int), int>();
		var remaining = new int[byIndex.Length];
		for ( var i = 0; i < byIndex.Length; i++ )
		{
			var cells = cellsOf( byIndex[i]!.CanonicalBytes );
			if ( cells is null || cells.Count == 0 )
				return new VerificationResult( VerificationKind.RulesViolation, i );
			foreach ( var c in cells )
			{
				if ( !owner.TryAdd( c, i ) )
					return new VerificationResult( VerificationKind.RulesViolation, i );
			}
			remaining[i] = cells.Count;
		}

		if ( rulesCheck != null && !rulesCheck( reveals ) )
			return new VerificationResult( VerificationKind.RulesViolation );

		var shot = new HashSet<(int, int)>();
		foreach ( var a in answers )
		{
			var coord = (a.X, a.Y);
			if ( !shot.Add( coord ) )
				return new VerificationResult( VerificationKind.DuplicateShot, Coord: coord );

			if ( !owner.TryGetValue( coord, out var ship ) )
			{
				if ( a.Outcome != ShotOutcomeKind.Miss )
					return Lie( coord, a.Outcome, ShotOutcomeKind.Miss );
				continue;
			}

			remaining[ship]--;
			var sunk = remaining[ship] == 0;
			var actual = sunk ? ShotOutcomeKind.Sunk : ShotOutcomeKind.Hit;

			if ( a.Outcome == ShotOutcomeKind.Miss )
				return Lie( coord, a.Outcome, actual );
			if ( a.Outcome == ShotOutcomeKind.Sunk && a.ShipIndex != ship )
				return Lie( coord, a.Outcome, actual );
			if ( a.Outcome == ShotOutcomeKind.Sunk && !sunk )
				return new VerificationResult( VerificationKind.SunkTooEarly, ship, coord, a.Outcome, actual );
			if ( a.Outcome == ShotOutcomeKind.Hit && sunk )
				return new VerificationResult( VerificationKind.SunkTooLate, ship, coord, a.Outcome, actual );
		}

		return VerificationResult.Ok;
	}

	private static VerificationResult Lie( (int, int) coord, ShotOutcomeKind claimed, ShotOutcomeKind actual )
		=> new( VerificationKind.LyingAnswer, Coord: coord, Claimed: claimed, Actual: actual );
}
