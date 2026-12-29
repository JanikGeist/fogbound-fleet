using System.Text;
using Schiffe.Core.Ai;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Orders;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

/// <summary>Emplacements over the protocol: honest matches verify, and every kind of lie about them loses the match.</summary>
[TestClass]
public class EmplacementsOnlineTests
{
	private static readonly Salt TestSalt = new( Enumerable.Repeat( (byte)7, Salt.Size ).ToArray() );

	private static Link Start( ulong seed, string map = "archipelago" )
	{
		var link = new Link( RuleSetPresets.FleetOrders(), map, $"built-{seed}", seed, seed + 50 );
		link.Begin();
		return link;
	}

	private static void Play( Link link, ulong seed, Func<bool>? stop = null )
	{
		link.PlaceBoth( seed * 7 );
		link.RunToEnd( AiDifficulty.Hard, AiDifficulty.Hard, stop ?? (() => link.Host.Result is not null || link.Guest.Result is not null), begin: false, place: false );
	}

	/// <summary>Changes the guest's (seat 1) messages until the host has caught it; <paramref name="tamper"/> returns null to leave one alone.</summary>
	private static void Lie( Func<OnlineMessage, OnlineMessage?> tamper, OnlineEndReason reason, string detail, string map = "archipelago" )
	{
		var seen = new List<string>();
		for ( ulong seed = 1; seed <= 300; seed++ )
		{
			var lied = false;
			var link = Start( seed, map );
			link.Filter = ( from, m ) =>
			{
				if ( from != 1 || lied || tamper( m ) is not { } changed )
				{
					return m;
				}

				lied = true;
				return changed;
			};
			Play( link, seed );
			if ( !lied )
			{
				continue;
			}

			if ( link.Host.Result is not { } r )
			{
				Assert.AreEqual( 0, link.Guest.Result!.Culprit, "the liar's own copy of the match went another way and it quit" );
				continue;
			}

			Assert.AreEqual( 0, r.Winner, r.Detail );
			Assert.AreEqual( 1, r.Culprit, r.Detail );
			seen.Add( $"{r.Reason}: {r.Detail}" );
			if ( r.Reason == reason && r.Detail.Contains( detail ) )
			{
				return;
			}
		}

		Assert.Fail( "never caught that way: " + string.Join( "; ", seen ) );
	}

	/// <summary>The guest plays with its real emplacements but commits to other ones and reveals those: consistent all match long.</summary>
	private static OnlineResult Pretend( ulong seed, Func<IReadOnlyList<Emplacement>, Fleet, IReadOnlyList<Emplacement>> other, string map = "archipelago" )
	{
		var link = Start( seed, map );
		IReadOnlyList<Emplacement> told = Array.Empty<Emplacement>();
		link.Filter = ( from, m ) =>
		{
			switch ( m )
			{
				case FleetCommitmentMessage c when from == 1:
					told = other( link.Guest.LocalEmplacements, link.Guest.LocalFleet! );
					return c with { Emplacements = EmplacementCommitment.Compute( Encoding.UTF8.GetBytes( $"built-{seed}" ), 1, told, TestSalt ) };
				case FinalReveal f when from == 1:
					return f with { Emplacements = new EmplacementReveal( told, TestSalt ) };
				default:
					return m;
			}
		};
		Play( link, seed );
		return link.Host.Result!;
	}

	[TestMethod]
	[DataRow( "archipelago" )]
	[DataRow( "atoll" )]
	[DataRow( "strait" )]
	[DataRow( "drift_ice" )]
	[DataRow( "three_brothers" )]
	public void HonestMatchesAreVerifiedAndEveryKindActs( string map )
	{
		var kinds = new HashSet<EmplacementKind>();
		var outcomes = new HashSet<ShotOutcome>();
		int areas = 0, seenByScan = 0, jammed = 0;
		for ( ulong seed = 1; seed <= 200; seed++ )
		{
			var link = Start( seed, map );
			Play( link, seed, () => link.Done );
			foreach ( var s in new[] { link.Host, link.Guest } )
			{
				Assert.IsTrue( s.Result!.Verified, s.Result.Detail );
			}

			Assert.AreEqual( link.Host.Match!.ToRecord().ToJson(), link.Guest.Match!.ToRecord().ToJson(), "both peers logged the same match" );
			CollectionAssert.AreEqual( link.Guest.LocalEmplacements.ToList(), link.Host.OpponentEmplacements.ToList() );
			CollectionAssert.AreEqual( link.Host.LocalEmplacements.ToList(), link.Guest.OpponentEmplacements.ToList() );
			foreach ( var c in link.Host.Match.Commands )
			{
				switch ( c )
				{
					case DefendCommand d: kinds.UnionWith( d.Acting.Select( e => e.Kind ) ); break;
					case GiveAwayCommand: areas++; break;
					case GiveOrderCommand { Jammer: not null }: jammed++; break;
					case ResolveScanCommand { Sites.Length: > 0 }: seenByScan++; break;
					case ResolveCommand r: outcomes.Add( r.Result.Outcome ); break;
				}
			}
		}

		CollectionAssert.AreEquivalent( new[] { EmplacementKind.AntiAir, EmplacementKind.TorpedoNet, EmplacementKind.ListeningPost, EmplacementKind.CoastalBattery }, kinds.ToList() );
		Assert.IsTrue( jammed > 0 );
		CollectionAssert.IsSubsetOf( new[] { ShotOutcome.Mine, ShotOutcome.Destroyed }, outcomes.ToList() );
		Assert.IsTrue( areas > 0 && (seenByScan > 0 || map is "atoll" or "three_brothers"), $"areas {areas}, seen by scan {seenByScan}" ); // the AI scans open water, not the ring or the three islands
	}

	[TestMethod]
	public void PlayingWithOtherEmplacementsThanCommittedIsCaught()
	{
		// One on land claims to be another kind; the set stays legal, so only what they did gives it away.
		var details = new List<string>();
		for ( ulong seed = 1; seed <= 80; seed++ )
		{
			var r = Pretend( seed, ( real, _ ) =>
			{
				var one = real.FirstOrDefault( e => !Emplacements.IsAfloat( e.Kind ), real[0] ).Kind;
				if ( Emplacements.IsAfloat( one ) )
				{
					return real; // mine and hulk: nothing on land to swap
				}

				var other = Emplacements.Choices.First( k => !Emplacements.IsAfloat( k ) && real.All( e => e.Kind != k ) );
				return real.Select( e => e with { Kind = e.Kind == one ? other : e.Kind } ).ToList();
			}, "drift_ice" );
			if ( r.Reason == OnlineEndReason.Cheating )
			{
				Assert.AreEqual( 0, r.Winner );
				details.Add( r.Detail );
			}
		}

		Assert.IsTrue( details.Any( d => d.Contains( "wrong emplacements" ) ), string.Join( "; ", details ) );

		// One that is hit before it ever acts is given away by the kind it was said to be.
		Lie( m => m is Answer { Emplacement: { } kind } a ? a with { Emplacement = kind == EmplacementKind.AntiAir ? EmplacementKind.TorpedoNet : EmplacementKind.AntiAir } : null,
			OnlineEndReason.Cheating, "with Destroyed" );
	}

	[TestMethod]
	public void MovingAnEmplacementIsCaught()
	{
		var details = new List<string>();
		for ( ulong seed = 1; seed <= 200; seed++ )
		{
			// Mine and hulk to other water, one on land to another free island.
			var map = MapPresets.DriftIce;
			var islands = Emplacements.Islands( map );
			var r = Pretend( seed, ( real, fleet ) => real.Select( e => Emplacements.IsAfloat( e.Kind )
				? e with { Cell = map.AllCells.First( c => map.IsWater( c ) && real.All( x => x.Cell != c ) && fleet.ShipIndexAt( c ) < 0 ) }
				: seed % 2 == 0 ? e with { Cell = map.LandCells.First( c => real.All( x => !Emplacements.SameIsland( map, islands, c, x.Cell ) ) ) } : e ).ToList(), "drift_ice" );
			if ( r.Reason == OnlineEndReason.Cheating )
			{
				details.Add( r.Detail );
			}
		}

		foreach ( var expected in new[] { "answered a scan", "Mine , actually Miss", "Miss , actually Mine" } )
		{
			Assert.IsTrue( details.Any( d => d.Contains( expected ) ), expected + " not in " + string.Join( "; ", details ) );
		}
	}

	[TestMethod]
	public void IllegalSetsAreCaughtAtTheReveal()
	{
		foreach ( var set in new Func<IReadOnlyList<Emplacement>, Fleet, IReadOnlyList<Emplacement>>[]
		{
			( _, _ ) => Array.Empty<Emplacement>(),
			( real, _ ) => real.Append( real[0] ).ToList(),
			( real, _ ) => new[] { new Emplacement( EmplacementKind.AntiAir, new Coord( 500, 500 ) ) },
			( real, fleet ) => new[] { new Emplacement( EmplacementKind.Mine, fleet[0].Origin ), real.First( e => e.Kind != EmplacementKind.Mine ) with { Kind = EmplacementKind.AntiAir } },
		} )
		{
			var r = Pretend( 2, set );
			Assert.AreNotEqual( 1, r.Winner );
			Assert.AreEqual( 1, r.Culprit );
			Assert.IsTrue( r.Detail.Contains( "illegal emplacements" ) || r.Reason == OnlineEndReason.ProtocolViolation, r.Detail );
		}
	}

	[TestMethod]
	public void ARevealThatDoesNotFitTheCommitmentIsCaught()
	{
		Lie( m => m is FinalReveal f ? f with { Emplacements = null } : null, OnlineEndReason.Cheating, "commitment" );
		Lie( m => m is FinalReveal { Emplacements: { } e } f ? f with { Emplacements = e with { Salt = TestSalt } } : null, OnlineEndReason.Cheating, "commitment" );
		Lie( m => m is FinalReveal { Emplacements: { } e } f ? f with { Emplacements = e with { Emplacements = e.Emplacements.Reverse().ToList() } } : null, OnlineEndReason.Cheating, "commitment" );
		Lie( m => m is FinalReveal f ? f with { Emplacements = new EmplacementReveal( Array.Empty<Emplacement>(), TestSalt ) } : null, OnlineEndReason.Cheating, "without them", "open_sea" );
	}

	[TestMethod]
	public void TheCommitmentIsRequiredExactlyWhenThereAreIslands()
	{
		Lie( m => m is FleetCommitmentMessage c ? c with { Emplacements = null } : null, OnlineEndReason.ProtocolViolation, "missing or unexpected" );
		Lie( m => m is FleetCommitmentMessage c ? c with { Emplacements = c.Commitments[0] } : null, OnlineEndReason.ProtocolViolation, "missing or unexpected", "open_sea" );
	}

	[TestMethod]
	public void AWrongAreaForAListeningPostIsCaught()
	{
		// The other half of the same quarter fits everything public, so only the replay can tell.
		Lie( m => m is AreaAnswer { Area: >= 4 and < 12 and var a } ? new AreaAnswer( a < 8 ? a + 4 : a - 4 ) : null, OnlineEndReason.Cheating, "listening post" );
		Lie( m => m is AreaAnswer { Area: >= 4 } ? new AreaAnswer( 0 ) : null, OnlineEndReason.Cheating, "area contradicts" );
	}

	[TestMethod]
	public void LiesAboutAJammingStationAreCaught()
	{
		// Leaving it out names an area the replay doesn't expect; making one up claims a station that isn't in the revealed set.
		Lie( m => m is OrderMessage { Jammer: not null, Order.Kind: OrderKind.Broadside } o ? o with { Jammer = null, Quarter = 0 } : null, OnlineEndReason.Cheating, "left out" );
		var land = MapPresets.Archipelago.LandCells[0];
		Lie( m => m is OrderMessage { Jammer: null, Quarter: < 4 } o ? o with { Jammer = land, Quarter = null } : null, OnlineEndReason.Cheating, "made up" );
		Lie( m => m is OrderMessage { Jammer: null, Quarter: < 4 } o ? o with { Quarter = null } : null, OnlineEndReason.ProtocolViolation, "illegal order" );
		Lie( m => m is OrderMessage { Jammer: null, Quarter: < 4 } o ? o with { Jammer = land } : null, OnlineEndReason.ProtocolViolation, "illegal order" );
	}

	[TestMethod]
	public void AnswersThatContradictThePublicStateAreCaught()
	{
		var water = MapPresets.Archipelago.AllCells.First( MapPresets.Archipelago.IsWater );
		Lie( m => m is DefenceAnswer ? new DefenceAnswer( new[] { new Emplacement( EmplacementKind.ListeningPost, water ) } ) : null, OnlineEndReason.Cheating, "defence contradicts" );
		Lie( m => m is ScanAnswer s ? s with { Sites = new[] { water } } : null, OnlineEndReason.Cheating, "scan answer contradicts" );
		Lie( m => m is Answer { Outcome: ShotOutcome.Miss } a ? a with { Outcome = ShotOutcome.Destroyed } : null, OnlineEndReason.ProtocolViolation, "tells its kind" );
		Lie( m => m is Answer { Outcome: ShotOutcome.Miss } a ? a with { Emplacement = EmplacementKind.ListeningPost } : null, OnlineEndReason.ProtocolViolation, "tells its kind" );
		Lie( m => m is Answer { Outcome: ShotOutcome.Miss } a ? a with { Outcome = ShotOutcome.Mine, SunkClass = "carrier" } : null, OnlineEndReason.ProtocolViolation, "only a sunk" );
	}

	[TestMethod]
	public void UnsolicitedAnswersAreAViolation()
	{
		foreach ( var m in new OnlineMessage[] { new DefenceAnswer( Array.Empty<Emplacement>() ), new AreaAnswer( 0 ) } )
		{
			var link = Start( 1 );
			link.PlaceBoth();
			foreach ( var s in new[] { link.Host, link.Guest } )
			{
				s.Receive( m );
				Assert.AreEqual( OnlineEndReason.ProtocolViolation, s.Result!.Reason );
				Assert.AreEqual( s.OpponentSeat, s.Result.Culprit );
			}
		}
	}

	[TestMethod]
	public void WhoeverWithholdsAnAnswerLoses()
	{
		foreach ( var type in new[] { typeof( DefenceAnswer ), typeof( AreaAnswer ) } )
		{
			var victims = new HashSet<int>();
			for ( ulong seed = 1; seed <= 60 && victims.Count < 2; seed++ )
			{
				var silent = -1;
				var link = Start( seed );
				link.Filter = ( from, m ) =>
				{
					silent = silent < 0 && m.GetType() == type ? from : silent;
					return from == silent ? null : m;
				};
				Play( link, seed, () => silent >= 0 || link.Done );
				if ( silent < 0 || !victims.Add( 1 - silent ) )
				{
					continue;
				}

				var victim = link[1 - silent];
				link.Advance( OnlineProtocol.ResponseSeconds + 1, silent == 1, silent == 0 );
				Assert.AreEqual( OnlineEndReason.Timeout, victim.Result?.Reason, $"{type.Name} withheld by seat {silent}" );
				Assert.AreEqual( victim.LocalSeat, victim.Result!.Winner );
			}

			Assert.AreEqual( 2, victims.Count, $"{type.Name}: host and guest both had to wait" );
		}
	}

	[TestMethod]
	public void SubmitTakesOnlyALegalSetAndSortsIt()
	{
		var link = Start( 1 );
		Assert.IsTrue( RandomPlacer.TryPlace( link.Grid, link.Rules, new DeterministicRng( 5 ), out var fleet ) );
		var islands = Emplacements.Islands( link.Grid );
		var land = link.Grid.LandCells.GroupBy( c => islands[link.Grid.IndexOf( c )] ).Select( g => g.First() ).OrderByDescending( link.Grid.IndexOf ).ToList();
		Assert.IsFalse( link.Host.SubmitFleet( fleet ), "nothing built" );
		Assert.IsFalse( link.Host.SubmitFleet( fleet, new[] { new Emplacement( EmplacementKind.Mine, fleet[0].Origin ), new Emplacement( EmplacementKind.AntiAir, land[0] ) } ), "mine under a ship" );
		Assert.IsTrue( link.Host.SubmitFleet( fleet, new[] { new Emplacement( EmplacementKind.AntiAir, land[0] ), new Emplacement( EmplacementKind.TorpedoNet, land[1] ) } ) );
		CollectionAssert.AreEqual( new[] { land[1], land[0] }, link.Host.LocalEmplacements.Select( e => e.Cell ).ToList(), "the order must not hint at which is which" );

		var sea = Start( 1, "open_sea" );
		Assert.IsTrue( RandomPlacer.TryPlace( sea.Grid, sea.Rules, new DeterministicRng( 5 ), out fleet ) );
		Assert.IsFalse( sea.Host.SubmitFleet( fleet, new[] { new Emplacement( EmplacementKind.Mine, new Coord( 0, 0 ) ) } ) );
		Assert.IsTrue( sea.Host.SubmitFleet( fleet ) );
	}

	[TestMethod]
	public void TheCommitmentBindsMatchSeatAndEveryField()
	{
		var id = Encoding.UTF8.GetBytes( "m" );
		var set = new[] { new Emplacement( EmplacementKind.AntiAir, new Coord( 1, 2 ) ), new Emplacement( EmplacementKind.Mine, new Coord( 3, 4 ) ) };
		var c = EmplacementCommitment.Compute( id, 0, set, TestSalt );
		Assert.IsTrue( EmplacementCommitment.Verify( id, 0, c, set, TestSalt ) );
		Assert.IsFalse( EmplacementCommitment.Verify( id, 1, c, set, TestSalt ) );
		Assert.IsFalse( EmplacementCommitment.Verify( Encoding.UTF8.GetBytes( "n" ), 0, c, set, TestSalt ) );
		Assert.IsFalse( EmplacementCommitment.Verify( id, 0, c, set[..1], TestSalt ) );
		Assert.IsFalse( EmplacementCommitment.Verify( id, 0, c, new[] { set[0] with { Kind = EmplacementKind.ListeningPost }, set[1] }, TestSalt ) );
		Assert.IsFalse( EmplacementCommitment.Verify( id, 0, c, new[] { set[0], set[1] with { Cell = new Coord( 4, 3 ) } }, TestSalt ) );
		Assert.IsFalse( EmplacementCommitment.Verify( id, 0, c, set, default ) );
		Assert.ThrowsExactly<ArgumentException>( () => EmplacementCommitment.Compute( id, 0, set, default ) );
	}
}
