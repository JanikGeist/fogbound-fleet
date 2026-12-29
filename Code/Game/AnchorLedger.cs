using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schiffe.Core.Progress;
using ServiceAchievements = Sandbox.Services.Achievements;
using ServiceStats = Sandbox.Services.Stats;

namespace Schiffe.Game;

/// <summary>Where the anchors of a match are on their way to the balance.</summary>
public enum PayoutState
{
	/// <summary>The match pays nothing.</summary>
	None,

	/// <summary>Sent, but not confirmed by the backend yet.</summary>
	Pending,

	/// <summary>Confirmed: part of the balance.</summary>
	Paid,
}

/// <summary>Why the balance is known or not.</summary>
public enum LedgerStatus
{
	/// <summary>The backend has answered.</summary>
	Known,

	/// <summary>The game has just started and the answer is still on its way.</summary>
	Loading,

	/// <summary>No answer for a while.</summary>
	Offline,

	/// <summary>The project was never uploaded to s&amp;box, so it has no id there and the engine drops every call.</summary>
	NotUploaded,
}

/// <summary>
/// The player's anchors at runtime: reads what the s&amp;box backend has confirmed (<see cref="ServiceRecord"/>) and keeps sending what
/// it has not. Nothing here is saved, because the balance is added up from the backend's own records (ADR-0035). Until the backend
/// has answered, <see cref="Confirmed"/> is null and the balance is unknown. That is always so while the project has never been
/// uploaded to s&amp;box: the first upload gives it the Workshop id its stats and achievements belong to, in the editor too. <see cref="Tick"/> has to run every frame, in the menu and in a match.
/// </summary>
public static class AnchorLedger
{
	private const float PollSeconds = 0.5f;
	private const float PendingRefreshSeconds = 12f; // the engine refuses to refresh more often than every 10 s
	private const float FailedRefreshSeconds = 30f;
	private const float IdleRefreshSeconds = 300f;
	private const float LoadingSeconds = 15f;
	private const float ChangesSeconds = 30f; // how long the balance waits for the author's changes
	private const float PatienceSeconds = 45f; // sending is batched for about 20 s, then the refresh has to see it

	private const string PurchasesFile = "purchases.txt";

	private static Dictionary<string, double> _sums;
	private static DateTime _sumsAt;
	private static DateTime _sentAt;
	private static string _unlockedKey = "";
	private static readonly HashSet<string> _pendingUnlocks = new();
	private static Payout _payout;
	private static float _nextPoll;
	private static float _nextRefresh;
	private static bool _refreshing;
	private static bool _faked;
	private static DailySet _today;
	private static ProgressState _todayFrom;
	private static float _startedAt = -1f;
	private static bool _uploaded = true; // until the package says otherwise
	private static ServiceRecord _backend; // without the purchases on their way
	private static AccountChanges _changes; // the author's (ADR-0058); null until they are known
	private static bool _changesRead;
	private static readonly HashSet<string> _correcting = new(); // stat corrections sent in this session
	private static List<string> _purchases; // ids of bought items the backend has not confirmed yet

	/// <summary>What the backend has confirmed, and the purchases on their way there (ADR-0050); null until it has answered.</summary>
	public static ServiceRecord Confirmed { get; private set; }

	/// <summary>Goes up whenever <see cref="Confirmed"/> changes, for UI hashes.</summary>
	public static int Version { get; private set; }

	/// <summary>The balance, or null while it is unknown.</summary>
	public static int? Balance => Confirmed?.Balance( DateTime.UtcNow );

	/// <summary>Why <see cref="Balance"/> is known or not.</summary>
	public static LedgerStatus Status =>
		Confirmed is not null ? LedgerStatus.Known
		: !_uploaded ? LedgerStatus.NotUploaded
		: _startedAt < 0f || RealTime.Now - _startedAt < LoadingSeconds ? LedgerStatus.Loading
		: LedgerStatus.Offline;

	/// <summary>Today's challenges of the signed-in account.</summary>
	public static DailySet Today
	{
		get
		{
			var now = DateTime.UtcNow;
			var account = (long)Sandbox.Utility.Steam.SteamId;
			if ( _today is null || _todayFrom != ProgressStore.Current || _today.AccountId != account || _today.Day != DailyChallenges.DayOf( now ) )
			{
				_todayFrom = ProgressStore.Current;
				_today = DailyChallenges.For( account, now, _todayFrom );
			}

			return _today;
		}
	}

	/// <summary>How far today's challenge in <paramref name="slot"/> is.</summary>
	public static int Count( int slot ) => ProgressStore.Current.ChallengeCount( Today, slot, Confirmed );

	/// <summary>Whether <see cref="RefreshChallenges"/> would replace something.</summary>
	public static bool CanRefresh => ProgressStore.Current.CanRefresh( Today, Confirmed );

	/// <summary>Whether today's refresh is used.</summary>
	public static bool HasRefreshed => ProgressStore.Current.HasRefreshed( Today );

	/// <summary>Replaces today's challenges without progress, once a day. False when there is nothing to replace.</summary>
	public static bool RefreshChallenges()
	{
		if ( !ProgressStore.Current.Refresh( Today, Confirmed ) )
		{
			return false;
		}

		ProgressStore.Save();
		_today = null;
		Version++;
		return true;
	}

	/// <summary>Whether to show an achievement as unlocked: what the backend says, or this PC's file while that is unknown.</summary>
	public static bool IsUnlocked( string id ) => Confirmed?.IsUnlocked( id ) ?? ProgressStore.Current.UnlockedAchievements.Contains( id );

	/// <summary>The state of a match's payout.</summary>
	public static PayoutState StateOf( ProgressReport report )
	{
		if ( report is null || report.Payout.IsEmpty || !report.Persist )
		{
			return PayoutState.None;
		}

		return Confirmed is not null && report.Payout.IsConfirmedBy( Confirmed ) ? PayoutState.Paid : PayoutState.Pending;
	}

	/// <summary>Tells the ledger that a report's stats and unlocks were just sent.</summary>
	public static void Sent( ProgressReport report )
	{
		_sentAt = DateTime.UtcNow;
		_pendingUnlocks.UnionWith( report.AchievementsToUnlock );
		if ( !report.Payout.IsEmpty )
		{
			_payout = report.Payout;
		}

		_nextRefresh = Math.Min( _nextRefresh, RealTime.Now + PendingRefreshSeconds );
	}

	/// <summary>
	/// Buys a shop item with anchors. It is the player's at once. The backend is told in the background, because it takes up to a minute to
	/// confirm (ADR-0050); a purchase that got lost on the way is sent again. False when it can't be bought now.
	/// </summary>
	public static bool Buy( ShopItem item )
	{
		if ( _backend is null || Confirmed?.CanBuy( item, DateTime.UtcNow ) != true )
		{
			return false;
		}

		_purchases ??= LoadPurchases();
		_purchases.Add( item.Id );
		AddPurchases();
		SavePurchases();
		if ( !_faked )
		{
			_sentAt = DateTime.UtcNow;
			_ = SendPurchaseAsync( ShopCatalogue.Purchase( item ) );
		}

		return true;
	}

	private static async Task SendPurchaseAsync( StatIncrement stat )
	{
		try
		{
			ServiceStats.Increment( stat.Key, stat.Amount );
			await ServiceStats.FlushAndWaitAsync();
		}
		catch ( Exception e )
		{
			Log.Info( $"Anchors: the purchase could not be sent yet ({e.Message})" );
		}

		_nextRefresh = Math.Min( _nextRefresh, RealTime.Now );
	}

	/// <summary>Puts the purchases on their way on top of what the backend has said, and forgets those it knows.</summary>
	private static void AddPurchases()
	{
		_purchases ??= LoadPurchases();
		var open = _backend.StillOpen( _purchases, DateTime.UtcNow );
		var arrived = open.Count != _purchases.Count;
		_purchases = open.Select( i => i.Id ).ToList();
		Confirmed = _backend.With( open );
		Version++;
		if ( _faked )
		{
			return;
		}

		if ( arrived )
		{
			SavePurchases();
		}

		Shipyard.Note( ShopCatalogue.All.Where( i => Confirmed.Owns( i.Id ) ).Select( i => i.Id ) );
	}

	private static string Account => ((long)Sandbox.Utility.Steam.SteamId).ToString();

	private static void SavePurchases()
	{
		if ( _faked )
		{
			return;
		}

		try
		{
			FileSystem.Data.WriteAllText( PurchasesFile, $"{Account}:{string.Join( ",", _purchases )}" );
		}
		catch ( Exception e )
		{
			Log.Warning( $"Purchases on their way could not be saved: {e.Message}" );
		}
	}

	private static List<string> LoadPurchases()
	{
		try
		{
			var parts = (FileSystem.Data.FileExists( PurchasesFile ) ? FileSystem.Data.ReadAllText( PurchasesFile ) : "").Split( ':' );
			return parts.Length == 2 && parts[0] == Account ? parts[1].Split( ',', StringSplitOptions.RemoveEmptyEntries ).Distinct().ToList() : new List<string>();
		}
		catch ( Exception e )
		{
			Log.Warning( $"Purchases on their way could not be read: {e.Message}" );
			return new List<string>();
		}
	}

	/// <summary>Reads the backend's state and sends again what it has not confirmed.</summary>
	public static void Tick()
	{
		if ( _faked || RealTime.Now < _nextPoll )
		{
			return;
		}

		_nextPoll = RealTime.Now + PollSeconds;
		if ( _startedAt < 0f )
		{
			_startedAt = RealTime.Now;
			_ = CheckUploadedAsync();
		}

		if ( !_refreshing && RealTime.Now >= _nextRefresh )
		{
			_ = RefreshAsync();
		}

		var all = ServiceAchievements.All.ToList();
		if ( _sums is null || all.Count == 0 )
		{
			return;
		}

		if ( _changes is null )
		{
			if ( RealTime.Now - _startedAt < ChangesSeconds )
			{
				return; // better a moment without a balance than a wrong one
			}

			_changes = AccountChanges.None; // the next refresh asks again
		}

		var unlocked = all.Where( a => a.IsUnlocked ).Select( a => a.Name ).ToList();
		_pendingUnlocks.ExceptWith( unlocked );
		var key = $"{_sumsAt.Ticks}|{string.Join( ",", unlocked )}|{_changes.Serialize()}";
		if ( key != _unlockedKey )
		{
			_unlockedKey = key;
			var known = new ServiceRecord( unlocked, _sums );
			_backend = _changes.ApplyTo( known );
			AddPurchases();
			SendChanges( known );
		}
	}

	private static async Task CheckUploadedAsync()
	{
		try
		{
			var package = await Package.FetchAsync( Sandbox.Game.Ident, false );
			_uploaded = package is null || package.WorkshopId != 0; // null: no connection, which says nothing about the project
		}
		catch ( Exception e )
		{
			Log.Info( $"Anchors: the package could not be read ({e.Message})" );
		}
	}

	private static async Task RefreshAsync()
	{
		_refreshing = true;
		var answered = false;
		var changes = ReadChangesAsync(); // at the same time; it doesn't throw
		try
		{
			var stats = ServiceStats.LocalPlayer;
			var before = stats.LastRefresh;
			await stats.Refresh();
			answered = stats.LastRefresh != before;

			// Increment() changes this local copy at once, so it only shows the backend's state if it was fetched after the last one.
			if ( stats.LastRefresh != default && stats.LastRefresh > _sentAt && stats.LastRefresh != _sumsAt )
			{
				_sums = stats.ToDictionary( s => s.Name, s => s.Sum, StringComparer.OrdinalIgnoreCase );
				_sumsAt = stats.LastRefresh;
				SendAgain();
			}
		}
		catch ( Exception e )
		{
			Log.Info( $"Anchors: the stats could not be read ({e.Message})" );
		}
		finally
		{
			await changes;
			_refreshing = false;
			var waiting = _sums is null || !_changesRead || _purchases is { Count: > 0 } || _pendingUnlocks.Count > 0 || (_payout is not null && Confirmed is not null && !_payout.IsConfirmedBy( Confirmed ));
			_nextRefresh = RealTime.Now + (!waiting ? IdleRefreshSeconds : answered && _changesRead ? PendingRefreshSeconds : FailedRefreshSeconds);
		}
	}

	/// <summary>Reads what the author changed about this player. Without an answer the last one stays.</summary>
	private static async Task ReadChangesAsync()
	{
		if ( await AccountChangesTable.ReadAsync( (long)Sandbox.Utility.Steam.SteamId ) is { } entry )
		{
			_changes = entry.Changes;
			_changesRead = true;
		}
	}

	/// <summary>Sends the stats the author corrected, each once with its mark, and unlocks the achievements the backend lacks.</summary>
	private static void SendChanges( ServiceRecord known )
	{
		if ( !_changesRead )
		{
			return;
		}

		var stats = _changes.Unsent( known ).Where( s => _correcting.Add( s.Id ) ).ToList();
		foreach ( var s in stats )
		{
			ServiceStats.Increment( s.Key, s.Amount );
			ServiceStats.Increment( AccountChanges.SentPrefix + s.Id, 1 );
		}

		if ( stats.Count > 0 )
		{
			_sentAt = DateTime.UtcNow;
			ServiceStats.Flush();
			Log.Info( $"Account: {stats.Count} stats corrected by the author" );
		}

		foreach ( var id in _changes.Achievements.Where( a => !known.IsUnlocked( a ) && _correcting.Add( a ) ) )
		{
			ServiceAchievements.Unlock( id );
		}
	}

	private static void SendAgain()
	{
		if ( (_sumsAt - _sentAt).TotalSeconds < PatienceSeconds )
		{
			return; // the last batch may still be on its way
		}

		var today = Today;
		var missing = DailyChallenges.Unconfirmed( ProgressStore.Current, today, new ServiceRecord( Array.Empty<string>(), _sums ) );
		foreach ( var slot in missing )
		{
			var stat = DailyChallenges.Completion( today.Day, slot );
			ServiceStats.Increment( stat.Key, stat.Amount );
		}

		var purchases = _purchases?.Select( ShopCatalogue.Find ).Where( i => i is not null && !new ServiceRecord( Array.Empty<string>(), _sums ).Owns( i.Id ) ).ToList() ?? new List<ShopItem>();
		foreach ( var item in purchases )
		{
			var stat = ShopCatalogue.Purchase( item );
			ServiceStats.Increment( stat.Key, stat.Amount );
		}

		foreach ( var id in _pendingUnlocks )
		{
			ServiceAchievements.Unlock( id );
		}

		if ( missing.Count + purchases.Count > 0 )
		{
			_sentAt = DateTime.UtcNow;
			ServiceStats.Flush();
			Log.Info( $"Anchors: {missing.Count} finished challenges and {purchases.Count} purchases sent again" );
		}
	}

	/// <summary>Reads everything again soon, after the author changed something about their own account.</summary>
	public static void Reread() => _nextRefresh = Math.Min( _nextRefresh, RealTime.Now + 1f );

	/// <summary>True while the balance is a made-up one (<see cref="Fake"/>).</summary>
	public static bool IsTest => _faked;

	/// <summary>What the backend knows of somebody who has never played.</summary>
	public static ServiceRecord NewPlayer => new( Array.Empty<string>(), new Dictionary<string, double>() );

	/// <summary>Goes on with a test balance made from the present one.</summary>
	public static void Test( Func<ServiceRecord, ServiceRecord> change ) => Fake( change( Confirmed ?? NewPlayer ) );

	/// <summary>
	/// Test balance, for the editor and the author (ADR-0057): shows the UI as if the backend had answered with this record (null: back to the real one).
	/// Purchases made meanwhile are neither sent nor saved.
	/// </summary>
	public static void Fake( ServiceRecord record )
	{
		if ( !Application.IsEditor && !AdminAccess.Local )
		{
			return;
		}

		_faked = record is not null;
		_unlockedKey = "";
		_backend = Confirmed = record;
		_purchases = record is null ? null : new List<string>(); // null: read from the file again
		Version++;
	}
}
