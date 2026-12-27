using Schiffe.Core.Ai;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

/// <summary>A manipulated peer (the guest, seat 1) against an honest host. The filter plays the cheater by rewriting its messages.</summary>
[TestClass]
public class OnlineCheatingTests
{
	private static Link Cheat( Func<OnlineMessage, OnlineMessage?> tamper, RuleSet? rules = null, string map = "open_sea", Func<int, bool>? stopWhen = null )
	{
		var link = new Link( rules ?? RuleSetPresets.Classic(), map, "cheat-match", 3, 9 );
		link.Filter = ( from, m ) => from == 1 ? tamper( m ) : m;
		link.RunToEnd( stop: () => link.Host.Result is not null );
		return link;
	}

	private static void AssertCaught( Link link, OnlineEndReason reason, string? detailContains = null )
	{
		var r = link.Host.Result!;
		Assert.AreEqual( reason, r.Reason, r.Detail );
		Assert.AreEqual( 0, r.Winner, "the honest host wins" );
		Assert.AreEqual( 1, r.Culprit );
		Assert.IsFalse( r.Verified );
		if ( detailContains is not null )
		{
			StringAssert.Contains( r.Detail, detailContains );
		}

		Assert.AreEqual( 0, link.Host.Result!.Winner );
	}

	[TestMethod]
	public void LyingAboutAHitIsCaught()
	{
		var lied = false;
		var link = Cheat( m =>
		{
			if ( m is Answer { Outcome: ShotOutcome.Hit } a && !lied )
			{
				lied = true;
				return a with { Outcome = ShotOutcome.Miss };
			}

			return m;
		} );
		Assert.IsTrue( lied );
		AssertCaught( link, OnlineEndReason.Cheating );
	}

	[TestMethod]
	public void LyingAboutAHitIsCaughtAtTheEndWhenSinkingIsHidden()
	{
		foreach ( var reveal in new[] { RevealOnSunk.Nothing, RevealOnSunk.ClassOnly } )
		{
			var rules = RuleSetPresets.Classic();
			rules.RevealOnSunk = reveal;
			var lied = false;
			var link = Cheat( m =>
			{
				// lie about a hit that does not sink anything yet, claiming the ships afloat truthfully
				if ( m is Answer { Outcome: ShotOutcome.Hit } a && !lied )
				{
					lied = true;
					return a with { Outcome = ShotOutcome.Miss };
				}

				return m;
			}, rules );
			Assert.IsTrue( lied );
			AssertCaught( link, OnlineEndReason.Cheating );
		}
	}

	[TestMethod]
	public void LyingAboutShipsAfloatIsCaught()
	{
		foreach ( var reveal in new[] { RevealOnSunk.ClassAndPosition, RevealOnSunk.Nothing } )
		{
			var rules = RuleSetPresets.Classic();
			rules.RevealOnSunk = reveal;
			var link = Cheat( m => m is Answer { Outcome: ShotOutcome.Miss } a ? a with { ShipsAfloat = a.ShipsAfloat - 1 } : m, rules );
			AssertCaught( link, OnlineEndReason.Cheating );
		}
	}

	[TestMethod]
	public void SwappedPlacementInASunkRevealIsCaught()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea", "swap", 3, 9 );
		link.Filter = ( from, m ) =>
		{
			if ( from == 1 && m is Answer { Reveal: { } r } a )
			{
				var other = link.Guest.LocalFleet![(r.ShipIndex + 1) % link.Guest.LocalFleet.Count].ToCanonicalBytes();
				return a with { Reveal = r with { PlacementBytes = other } };
			}

			return m;
		};
		link.RunToEnd( stop: () => link.Host.Result is not null );
		AssertCaught( link, OnlineEndReason.Cheating, "CommitmentMismatch" );
	}

	[TestMethod]
	public void WrongSaltAndForeignShipIndexAreCaught()
	{
		foreach ( var variant in new[] { "salt", "index", "twice" } )
		{
			var count = 0;
			var link = Cheat( m =>
			{
				if ( m is Answer { Reveal: { } r } a )
				{
					count++;
					return variant switch
					{
						"salt" => a with { Reveal = r with { Salt = new Salt( new byte[16] ) } },
						"index" => a with { Reveal = r with { ShipIndex = 99 } },
						_ => count == 2 ? a with { Reveal = r with { ShipIndex = 0 } } : m, // reveals ship 0 again for another sunk ship
					};
				}

				return m;
			} );
			AssertCaught( link, OnlineEndReason.Cheating );
		}
	}

	[TestMethod]
	public void SunkRevealBeforeTheShipIsFullyHitIsCaught()
	{
		var done = false;
		var link = new Link( RuleSetPresets.Classic(), "open_sea", "early", 3, 9 );
		link.Filter = ( from, m ) =>
		{
			// turn the first Hit into a Sunk that carries a (genuine) reveal of that ship: cells aren't all hit yet
			if ( from == 1 && !done && m is Answer { Outcome: ShotOutcome.Hit } a )
			{
				done = true;
				var idx = link.Guest.LocalFleet!.ShipIndexAt( a.Target );
				return a with { Outcome = ShotOutcome.Sunk, Reveal = new SunkReveal( idx, link.Guest.LocalFleet[idx].ToCanonicalBytes(), RevealSalt( link, idx ) ) };
			}

			return m;
		};
		link.RunToEnd( stop: () => link.Host.Result is not null );
		AssertCaught( link, OnlineEndReason.Cheating, "CellsNotAllHit" );
	}

	/// <summary>The cheater can read its own salts from the honest reveal of the same session; re-derive via a final reveal.</summary>
	private static Salt RevealSalt( Link link, int index )
	{
		var reveals = FleetCommitment.Reveal( link.Guest.LocalFleet!, SaltsOf( link ) );
		return reveals[index].Salt;
	}

	private static IReadOnlyList<Salt> SaltsOf( Link link )
	{
		// The salts are private to the session; the test regenerates them from the identical deterministic byte source.
		var random = new DeterministicByteSource( 9, 2 );
		FleetCommitment.Create( System.Text.Encoding.UTF8.GetBytes( "early" ), 1, link.Guest.LocalFleet!, random, out var salts );
		return salts;
	}

	[TestMethod]
	public void RefusingTheFinalRevealLosesAfterTheWait()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea", "refuse", 3, 9 );
		link.Filter = ( from, m ) => from == 1 && m is FinalReveal ? null : m;
		link.RunToEnd( stop: () => link.Host.Phase == OnlineSessionPhase.Revealing );
		Assert.IsNull( link.Host.Result );
		link.Advance( 19 );
		Assert.IsNull( link.Host.Result );
		link.Advance( 2 );
		AssertCaught( link, OnlineEndReason.Cheating, "refused" );
	}

	[TestMethod]
	public void FireOutOfTurnIsCaught()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		link.PlaceBoth();
		var current = link.Host.Match!.CurrentSeat;
		var victim = link[current]; // its turn; the opponent fires anyway
		var cheaterSeat = 1 - current;
		victim.Receive( new Fire( victim.Match!.TurnNumber, new[] { new Coord( 0, 0 ) } ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, victim.Result!.Reason );
		Assert.AreEqual( cheaterSeat, victim.Result.Culprit );
		Assert.AreEqual( current, victim.Result.Winner );
	}

	[TestMethod]
	public void FireFromTheFutureOrOutsideTheBattleIsCaught()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		link.Host.Receive( new Fire( 1, new[] { new Coord( 0, 0 ) } ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Host.Result!.Reason, "fire during placement" );

		var battle = new Link( RuleSetPresets.Classic(), "open_sea" );
		battle.Begin();
		battle.PlaceBoth();
		var waiting = battle[1 - battle.Host.Match!.CurrentSeat];
		var shooterSeat = 1 - waiting.LocalSeat;
		waiting.Receive( new Fire( waiting.Match!.TurnNumber + 5, new[] { new Coord( 0, 0 ) } ) );
		Assert.AreEqual( shooterSeat, waiting.Result!.Culprit );
	}

	[TestMethod]
	public void IllegalVolleysAreCaught()
	{
		foreach ( var targets in new[]
		{
			new[] { new Coord( 0, 0 ), new Coord( 1, 0 ) }, // too many for a single shot
			new[] { new Coord( 50, 50 ) },
			new Coord[0],
		} )
		{
			var link = new Link( RuleSetPresets.Classic(), "open_sea" );
			link.Begin();
			link.PlaceBoth();
			var shooter = link.Host.Match!.CurrentSeat;
			var defender = link[1 - shooter];
			defender.Receive( new Fire( defender.Match!.TurnNumber, targets ) );
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, defender.Result!.Reason );
			Assert.AreEqual( shooter, defender.Result.Culprit );
		}
	}

	[TestMethod]
	public void MalformedBytesAreCaught()
	{
		foreach ( var garbage in new[] { new byte[] { 0xFF, 1, 2 }, new byte[] { 6, 0, 0 }, new byte[0], new byte[OnlineProtocol.MaxMessageBytes + 1] } )
		{
			var link = new Link( RuleSetPresets.Classic(), "open_sea" );
			link.Begin();
			link.PlaceBoth();
			link.Host.ReceiveBytes( garbage );
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Host.Result!.Reason );
			Assert.AreEqual( 1, link.Host.Result.Culprit );
			Assert.AreEqual( 0, link.Host.Result.Winner );
			link.Pump();
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Guest.PeerVerdict!.Reason, "the cheater is told" );
		}
	}

	[TestMethod]
	public void ReplayedCommitmentFromAnotherMatchIsCaught()
	{
		// Match A: record the guest's commitments for its (deterministic) fleet.
		var first = new Link( RuleSetPresets.Classic(), "open_sea", "match-A", 3, 9 );
		first.RunToEnd();
		var oldCommitments = first.Sent.Where( s => s.From == 1 ).Select( s => s.Message ).OfType<FleetCommitmentMessage>().Single();

		// Match B: the cheater replays A's commitments with the same fleet; they are bound to match A, so no reveal can verify.
		var second = new Link( RuleSetPresets.Classic(), "open_sea", "match-B", 3, 9 );
		second.Filter = ( from, m ) => from == 1 && m is FleetCommitmentMessage ? oldCommitments : m;
		second.RunToEnd( stop: () => second.Host.Result is not null );
		AssertCaught( second, OnlineEndReason.Cheating, "CommitmentMismatch" );
	}

	[TestMethod]
	public void DuplicateOrOutOfOrderMessagesAreCaught()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		link.Place( 1, 5 );
		var commitment = link.Sent.Select( s => s.Message ).OfType<FleetCommitmentMessage>().Last();
		link.Host.Receive( commitment );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, link.Host.Result!.Reason, "commitment sent twice" );

		var l2 = new Link( RuleSetPresets.Classic(), "open_sea" );
		l2.Begin();
		l2.Host.Receive( new CoinTossCommit( CoinToss.CreateCommitment( new byte[16] ) ) );
		Assert.AreEqual( 1, l2.Host.Result!.Culprit, "coin commit before the fleet commitment" );

		var l3 = new Link( RuleSetPresets.Classic(), "open_sea" );
		l3.Begin();
		l3.Host.Receive( new CoinTossReveal( new byte[16] ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, l3.Host.Result!.Reason, "reveal during placement" );

		var l4 = new Link( RuleSetPresets.Classic(), "open_sea" );
		l4.Begin();
		l4.Host.Receive( new Hello( 1 ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, l4.Host.Result!.Reason, "second hello" );

		var l5 = new Link( RuleSetPresets.Classic(), "open_sea" );
		l5.Begin();
		l5.Host.Receive( l5.Host.Config! );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, l5.Host.Result!.Reason, "the host never accepts a config" );

		var l6 = new Link( RuleSetPresets.Classic(), "open_sea" );
		l6.Begin();
		l6.Host.Receive( new FleetCommitmentMessage( new[] { CoinToss.CreateCommitment( new byte[16] ) } ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, l6.Host.Result!.Reason, "wrong ship count" );

		var l7 = new Link( RuleSetPresets.Classic(), "open_sea" );
		l7.Begin();
		l7.Host.Receive( new FinalReveal( Array.Empty<RevealedShip>() ) );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, l7.Host.Result!.Reason, "final reveal before the end" );

		var l8 = new Link( RuleSetPresets.Classic(), "open_sea" );
		l8.Begin();
		l8.Host.Receive( new RematchAccept() );
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, l8.Host.Result!.Reason, "rematch accept mid-match is nonsense" );
	}

	[TestMethod]
	public void WrongCoinTossNonceIsCaught()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Filter = ( from, m ) => from == 1 && m is CoinTossReveal ? new CoinTossReveal( new byte[16] ) : m;
		link.Begin();
		link.PlaceBoth();
		Assert.AreEqual( OnlineEndReason.Cheating, link.Host.Result!.Reason );
		Assert.AreEqual( 1, link.Host.Result.Culprit );

		var again = new Link( RuleSetPresets.Classic(), "open_sea" );
		again.Filter = ( from, m ) => from == 1 && m is CoinTossReveal r ? new CoinTossReveal( new byte[3] ) : m;
		again.Begin();
		again.PlaceBoth();
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, again.Host.Result!.Reason, "bad nonce length is a violation, not a lie" );

		var doubled = new Link( RuleSetPresets.Classic(), "open_sea" );
		doubled.Begin();
		doubled.PlaceBoth();
		doubled.Host.Receive( new CoinTossReveal( new byte[16] ) );
		Assert.IsNotNull( doubled.Host.Result, "reveal after the toss" );
	}

	[TestMethod]
	public void UnsolicitedAndMismatchedAnswersAreCaught()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea" );
		link.Begin();
		link.PlaceBoth();
		var shooter = link[link.Host.Match!.CurrentSeat];
		var defenderSeat = 1 - shooter.LocalSeat;
		shooter.Receive( new Answer( new Coord( 0, 0 ), ShotOutcome.Miss, 5 ) );
		Assert.AreEqual( defenderSeat, shooter.Result!.Culprit, "answer without a shot" );

		var wrongTarget = new Link( RuleSetPresets.Classic(), "open_sea" );
		wrongTarget.Filter = ( from, m ) => m is Answer a ? a with { Target = new Coord( 9, 9 ) } : m;
		wrongTarget.Begin();
		wrongTarget.PlaceBoth();
		var s = wrongTarget[wrongTarget.Host.Match!.CurrentSeat];
		s.TryFire( new[] { new Coord( 0, 0 ) } );
		wrongTarget.Pump();
		Assert.AreEqual( OnlineEndReason.ProtocolViolation, s.Result!.Reason );
	}

	[TestMethod]
	public void MalformedAnswerShapesAreCaught()
	{
		var variants = new Func<Answer, Answer>[]
		{
			a => a with { Outcome = ShotOutcome.Miss, SunkClass = "carrier" }, // miss carrying a ship
			a => a with { Outcome = ShotOutcome.Hit, Reveal = new SunkReveal( 0, new byte[3], new Salt( new byte[16] ) ) },
			a => a with { Outcome = ShotOutcome.Sunk }, // sunk without reveal
			a => a with { Outcome = ShotOutcome.Sunk, SunkClass = "carrier", Reveal = new SunkReveal( 0, new byte[3], new Salt( new byte[16] ) ) },
		};
		foreach ( var variant in variants )
		{
			var link = new Link( RuleSetPresets.Classic(), "open_sea" );
			link.Filter = ( from, m ) => m is Answer a ? variant( a ) : m;
			link.Begin();
			link.PlaceBoth();
			var s = link[link.Host.Match!.CurrentSeat];
			s.TryFire( new[] { new Coord( 0, 0 ) } );
			link.Pump();
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, s.Result!.Reason );
		}

		// the same shapes in the reveal modes that don't allow them
		foreach ( var (reveal, tamper) in new (RevealOnSunk, Func<Answer, Answer>)[]
		{
			( RevealOnSunk.Nothing, a => a with { Outcome = ShotOutcome.Sunk } ),
			( RevealOnSunk.ClassOnly, a => a with { Outcome = ShotOutcome.Sunk } ),
			( RevealOnSunk.ClassOnly, a => a with { Outcome = ShotOutcome.Sunk, SunkClass = "carrier", Reveal = new SunkReveal( 0, new byte[3], new Salt( new byte[16] ) ) } ),
		} )
		{
			var rules = RuleSetPresets.Classic();
			rules.RevealOnSunk = reveal;
			var link = new Link( rules, "open_sea" );
			link.Filter = ( from, m ) => m is Answer a ? tamper( a ) : m;
			link.Begin();
			link.PlaceBoth();
			var s = link[link.Host.Match!.CurrentSeat];
			s.TryFire( new[] { new Coord( 0, 0 ) } );
			link.Pump();
			Assert.AreEqual( OnlineEndReason.ProtocolViolation, s.Result!.Reason, reveal.ToString() );
		}
	}

	[TestMethod]
	public void WrongClassClaimUnderClassOnlyIsCaught()
	{
		var rules = RuleSetPresets.Classic();
		rules.RevealOnSunk = RevealOnSunk.ClassOnly;
		var link = Cheat( m => m is Answer { Outcome: ShotOutcome.Sunk, SunkClass: { } c } a ? a with { SunkClass = c == "destroyer" ? "carrier" : "destroyer" } : m, rules );
		AssertCaught( link, OnlineEndReason.Cheating );
	}

	[TestMethod]
	public void LyingAboutASunkShipUnderHiddenRulesIsCaughtByTheFinalReveal()
	{
		// Under 'Nothing' the defender may claim any consistent ships-afloat count; the final reveal checks it against the truth.
		var rules = RuleSetPresets.Classic();
		rules.RevealOnSunk = RevealOnSunk.Nothing;
		var link = new Link( rules, "open_sea", "afloat", 3, 9 );
		link.Filter = ( from, m ) => from == 1 && m is Answer { ShipsAfloat: 5 } a ? a : m; // placeholder: honest
		link.RunToEnd( stop: () => link.Host.Result is not null );
		Assert.IsTrue( link.Host.Result!.Verified, "an honest hidden-sunk match verifies" );
	}

	[TestMethod]
	public void TheCheatersOwnSessionLearnsItLost()
	{
		var link = new Link( RuleSetPresets.Classic(), "open_sea", "told", 3, 9 );
		var lied = false;
		link.Filter = ( from, m ) =>
		{
			if ( from == 1 && m is Answer { Outcome: ShotOutcome.Hit } a && !lied )
			{
				lied = true;
				return a with { Outcome = ShotOutcome.Miss };
			}

			return m;
		};
		link.RunToEnd( stop: () => link.Host.Result is not null );
		link.Pump();
		Assert.AreEqual( OnlineEndReason.Cheating, link.Guest.PeerVerdict!.Reason );
		Assert.AreEqual( 0, link.Guest.PeerVerdict.Winner );
		Assert.AreEqual( 1, link.Guest.PeerVerdict.Culprit );
	}
}
