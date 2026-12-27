using Schiffe.Core.Flags;
using Schiffe.Core.Online;
using Schiffe.Game;

namespace Schiffe.Core.Tests;

/// <summary>The lobby's Ready, setup changes and countdown (<see cref="LobbyRoom"/>).</summary>
[TestClass]
public class LobbyRoomTests
{
	private sealed class Clock : IClock
	{
		public double Seconds { get; set; }
	}

	private readonly Clock _clock = new();
	private LobbyRoom _host = null!;
	private LobbyRoom _guest = null!;

	[TestInitialize]
	public void Setup()
	{
		_host = LobbyRoom.ForHost( new MatchSetup(), friendsOnly: true, _clock );
		_guest = LobbyRoom.ForGuest( _clock );
	}

	private void Sync()
	{
		_guest.Receive( _host.Encode() );
		_host.Receive( _guest.Encode() );
	}

	private void Join()
	{
		_host.SetGuest( true );
		Sync();
	}

	private void JoinReady()
	{
		Join();
		Assert.IsTrue( _guest.SetReady( true ) );
		Sync();
	}

	private static MatchSetup On( string map ) => new() { MapId = map };

	[TestMethod]
	public void Guest_SeesTheHostsSetup()
	{
		var setup = new MatchSetup { RuleSetId = "salvo", MapId = "atoll", Conditions = new MatchConditions { TimeOfDayId = "dawn", WeatherId = "random" } };
		_host.ChangeSetup( setup );
		Join();
		Assert.AreEqual( "salvo", _guest.Setup!.RuleSetId );
		Assert.AreEqual( "atoll", _guest.Setup.MapId );
		Assert.AreEqual( setup.Conditions, _guest.Setup.Conditions );
		Assert.IsTrue( _guest.FriendsOnly );
		Assert.AreEqual( 0, _guest.Changed.Count, "the first setup is not a change" );
	}

	[TestMethod]
	public void Start_NeedsAReadyGuest()
	{
		Assert.IsFalse( _host.TryStart(), "alone" );
		Join();
		Assert.IsFalse( _host.TryStart(), "not ready" );
		_guest.SetReady( true );
		Sync();
		Assert.IsTrue( _host.TryStart() );
		Assert.IsFalse( _host.Tick() );
		_clock.Seconds += LobbyRoom.CountdownSeconds;
		Assert.IsTrue( _host.Tick() );
		Assert.IsFalse( _host.Tick(), "starts once" );
	}

	[TestMethod]
	public void Change_TakesReadyBack_AndMarksTheRow()
	{
		JoinReady();
		_host.ChangeSetup( On( "atoll" ) );
		Assert.IsFalse( _host.GuestReady );
		Assert.IsTrue( _host.ReadyWithdrawn );
		Sync();
		Assert.IsFalse( _guest.GuestReady );
		CollectionAssert.AreEqual( new[] { LobbyRow.Map }, _guest.Changed.ToArray() );

		_guest.SetReady( true );
		Sync();
		Assert.IsTrue( _host.GuestReady );
		Assert.IsFalse( _host.ReadyWithdrawn );
		Assert.AreEqual( 0, _guest.Changed.Count );
	}

	[TestMethod]
	public void ReadyThatCrossesAChange_DoesNotCount()
	{
		Join();
		_guest.SetReady( true );
		var late = _guest.Encode();
		_host.ChangeSetup( On( "atoll" ) );
		_host.Receive( late );
		Assert.IsFalse( _host.GuestReady );
		Assert.IsFalse( _host.TryStart() );

		_host.ChangeSetup( new MatchSetup() ); // back to the old choice is still a newer revision
		Assert.IsFalse( _host.GuestReady );
	}

	[TestMethod]
	public void OldAndMalformedStates_AreIgnored()
	{
		Join();
		var old = _guest.Encode();
		_guest.SetReady( true );
		_host.Receive( _guest.Encode() );
		Assert.IsFalse( _host.Receive( old ) );
		foreach ( var bad in new[] { "", "x", "[]", "{}", "{\"n\":\"a\"}", "{\"n\":99,\"ready\":{}}", new string( 'a', 5000 ) } )
		{
			Assert.IsFalse( _host.Receive( bad ), bad );
		}

		Assert.IsTrue( _host.GuestReady );
		Assert.IsFalse( _guest.Receive( "{\"n\":99}" ) );
		Assert.IsNotNull( _guest.Setup );
	}

	[TestMethod]
	public void Countdown_LocksTheSetup_AndEitherSideCanStopIt()
	{
		JoinReady();
		_host.TryStart();
		Assert.IsFalse( _host.ChangeSetup( On( "atoll" ) ) );
		_clock.Seconds += 1;
		Sync();
		Assert.AreEqual( 2, _guest.SecondsLeft!.Value, 1e-6 );

		_host.CancelStart();
		Sync();
		Assert.IsNull( _guest.SecondsLeft );
		Assert.IsTrue( _host.GuestReady, "the guest stays ready" );

		_host.TryStart();
		_guest.SetReady( false );
		Sync();
		_clock.Seconds += 10;
		Assert.IsFalse( _host.Tick() );
		Assert.IsNull( _host.SecondsLeft );
	}

	[TestMethod]
	public void TitleAndFlag_FollowThePeer_AndNeverBreakAMessage()
	{
		(_guest.Title, _guest.Flag) = ("title_old_salt", FlagDesign.Ai);
		Join();
		Assert.AreEqual( "title_old_salt", _host.PeerTitle );
		Assert.AreEqual( FlagDesign.Ai, _host.PeerFlag );
		Assert.AreEqual( FlagDesign.Default, _guest.PeerFlag );

		_guest.Title = "";
		Sync();
		Assert.AreEqual( "", _host.PeerTitle );

		// An older build sends neither; a broken one sends nonsense.
		foreach ( var worn in new[] { "", ",\"title\":7,\"flag\":{}", ",\"title\":\"effect_fireworks\",\"flag\":\"x\"" } )
		{
			(_guest.Title, _guest.Flag) = ("title_old_salt", FlagDesign.Ai);
			Sync();
			var next = 1000 + worn.Length;
			_host.SetGuest( true );
			Assert.IsNull( _host.PeerFlag );
			Assert.IsTrue( _host.Receive( $"{{\"n\":{next},\"here\":true,\"ready\":0{worn}}}" ), worn );
			Assert.AreEqual( "", _host.PeerTitle );
			Assert.AreEqual( FlagDesign.Default, _host.PeerFlag );
		}
	}

	[TestMethod]
	public void GuestLeaves_TheSetupStays_AndTheNextGuestStartsFresh()
	{
		_host.ChangeSetup( On( "atoll" ) );
		JoinReady();
		_host.TryStart();
		_host.SetGuest( false );
		Assert.IsTrue( _host.GuestLeft );
		Assert.IsNull( _host.SecondsLeft );
		Assert.AreEqual( "atoll", _host.Setup!.MapId );
		Assert.IsFalse( _host.Receive( _guest.Encode() ), "a message of the guest that left" );

		_guest = LobbyRoom.ForGuest( _clock );
		Join();
		Assert.IsFalse( _host.GuestLeft );
		Assert.IsFalse( _host.GuestReady );
		Assert.IsTrue( _host.PeerInLobby );
	}

	[TestMethod]
	public void AfterAMatch_BothComeBackOnTheirOwn_AndReadyIsAskedAgain()
	{
		JoinReady();
		_host.TryStart();
		_clock.Seconds += 3;
		Assert.IsTrue( _host.Tick() );
		_host.InLobby = _guest.InLobby = false;
		Sync();
		Assert.IsTrue( _guest.HostInMatch );
		Assert.IsFalse( _guest.GuestReady );
		Assert.IsFalse( _guest.SetReady( true ), "not for the next match while this one runs" );

		_host.MatchEnded( true );
		_guest.MatchEnded( false );
		_host.InLobby = true;
		_host.ChangeSetup( On( "atoll" ) ); // while the guest still looks at the results
		Sync();
		Assert.IsFalse( _guest.HostInMatch );
		Assert.IsFalse( _host.PeerInLobby );
		Assert.AreEqual( true, _host.WonLast );
		Assert.AreEqual( false, _guest.WonLast );

		_guest.InLobby = true;
		Sync();
		CollectionAssert.AreEqual( new[] { LobbyRow.Map }, _guest.Changed.ToArray(), "compared with the match just played" );
		_guest.SetReady( true );
		Sync();
		Assert.IsTrue( _host.TryStart() );
	}

	[TestMethod]
	public void Start_WaitsForAGuestStillAtTheResults()
	{
		Join();
		_guest.InLobby = false;
		_guest.SetReady( true );
		Sync();
		Assert.IsFalse( _host.TryStart() );
	}

	/// <summary>The host's menu must not be handed to a guest that still runs the battle, but a joining guest needs the host's scene.</summary>
	[TestMethod]
	public void PeerInBattle_OnlyOnceTheGuestWasHeardOutsideTheLobby()
	{
		Assert.IsFalse( _host.PeerInBattle, "alone" );
		_host.SetGuest( true );
		Assert.IsFalse( _host.PeerInBattle, "still joining" );
		Sync();
		Assert.IsFalse( _host.PeerInBattle, "in the lobby" );
		_guest.InLobby = false;
		Sync();
		Assert.IsTrue( _host.PeerInBattle, "at the results" );
		_guest.InLobby = true;
		Sync();
		Assert.IsFalse( _host.PeerInBattle, "back in the lobby" );
		_guest.InLobby = false;
		Sync();
		_host.SetGuest( false );
		Assert.IsFalse( _host.PeerInBattle, "gone" );
	}
}
