using Schiffe.Core.Progress;

namespace Schiffe.Game;

/// <summary>
/// The local player's progress at runtime and the bridge to the s&amp;box backend. The progress (unlocked achievements, maps won
/// on, ships sunk in total, today's challenge counts, acknowledged one-time hints) lives in the engine's per-game data folder (<c>FileSystem.Data</c>, <c>progress.json</c>, written with
/// <see cref="ProgressSerializer"/>), where the player can edit it: it is for display and today's challenges only, and never decides an unlock (<see cref="AnchorLedger"/>). At the end of each match
/// <see cref="ReportMatch"/> plans the effects with <see cref="ProgressReport.Build"/>, saves the new progress, increments the
/// stats on <see cref="Sandbox.Services.Stats"/> and unlocks the achievements on <see cref="Sandbox.Services.Achievements"/>.
/// Nothing here throws: a broken file gives an empty progress, and an unavailable backend is logged once and ignored.
/// </summary>
public static class ProgressStore
{
	/// <summary>File name inside <c>FileSystem.Data</c>.</summary>
	public const string FileName = "progress.json";

	private static ProgressState _current;
	private static bool _serviceWarned;

	/// <summary>The progress in use. Loaded on first access; a missing or unreadable file gives an empty progress.</summary>
	public static ProgressState Current => _current ??= Load();

	/// <summary>Raised after the progress was changed by a match.</summary>
	public static event System.Action Changed;

	/// <summary>Reads the file, or returns an empty progress (never throws; the serializer itself never throws on bad JSON).</summary>
	public static ProgressState Load()
	{
		try
		{
			if ( FileSystem.Data.FileExists( FileName ) )
			{
				return ProgressSerializer.Deserialize( FileSystem.Data.ReadAllText( FileName ) );
			}
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Progress could not be read, starting empty: {e.Message}" );
		}

		return new ProgressState();
	}

	/// <summary>Writes the current progress to disk.</summary>
	public static void Save()
	{
		try
		{
			FileSystem.Data.WriteAllText( FileName, ProgressSerializer.Serialize( Current ) );
		}
		catch ( System.Exception e )
		{
			Log.Warning( $"Progress could not be saved: {e.Message}" );
		}
	}

	/// <summary>True once the player has acknowledged the one-time hint <paramref name="hint"/> (<see cref="Hints"/>).</summary>
	public static bool HasSeen( string hint ) => Current.HasSeen( hint );

	/// <summary>Records and saves that the player acknowledged <paramref name="hint"/>, so it never shows again.</summary>
	public static void MarkSeen( string hint )
	{
		if ( Current.MarkSeen( hint ) )
		{
			Save();
		}
	}

	/// <summary>Forgets the loaded progress so the next access reads the file again (verification of persistence).</summary>
	public static void Unload() => _current = null;

	/// <summary>
	/// Records a finished match: builds the <see cref="MatchOutcome"/> (vs AI: the difficulty's mode; online: verified only when the
	/// fairness layer verified the opponent's fleet), saves the new progress and sends stats and unlocks.
	/// <paramref name="seconds"/> is how long it took. An
	/// <paramref name="automated"/> match (smoke run, network test: no human on the local seat) is only evaluated. Returns the
	/// report for the result screen, or null when the match could not be scored (aborted online session, unfinished record).
	/// </summary>
	public static ProgressReport ReportMatch( IMatchSession session, bool automated, double seconds )
	{
		ProgressReport report;
		try
		{
			var setup = session.Settings.Source;
			var online = session.Online;
			var mode = online is null ? MatchModes.VsAi( setup.Difficulty ) : MatchMode.Online;
			var outcome = new MatchOutcome( session.ToRecord(), mode, setup.MapId, session.LocalSeat, online?.Verified ?? true, seconds );
			report = ProgressReport.Build( outcome, Current, automated, AnchorLedger.Confirmed, AnchorLedger.Today );
		}
		catch ( System.Exception e )
		{
			Log.Info( $"Progress: match not recorded ({e.Message})" );
			return null;
		}

		Apply( report );
		var unlocked = report.NewlyUnlocked.Count > 0 ? string.Join( ", ", report.NewlyUnlocked ) : "none";
		var what = report.Automated ? "automated match, not saved or sent" : report.Counted ? $"{report.StatsToSubmit.Count} stats sent" : "unverified, not counted";
		Log.Info( $"Progress: {what}; newly unlocked: {unlocked}" );
		return report;
	}

	/// <summary>Records that the player finished the lessons of the tutorial: saves and sends its achievement. Returns the report for the last card.</summary>
	public static ProgressReport ReportTutorial()
	{
		var report = ProgressReport.ForTutorial( Current, AnchorLedger.Confirmed );
		Apply( report );
		Log.Info( $"Progress: tutorial finished; newly unlocked: {(report.NewlyUnlocked.Count > 0 ? string.Join( ", ", report.NewlyUnlocked ) : "none")}" );
		return report;
	}

	private static void Apply( ProgressReport report )
	{
		if ( report.Persist )
		{
			_current = report.Progress;
			Save();
			Changed?.Invoke();
		}

		Submit( report );
	}

	/// <summary>Sends the report's stats and unlocks. The service queues and flushes on its own; failures are logged once per session.</summary>
	private static void Submit( ProgressReport report )
	{
		if ( report.StatsToSubmit.Count == 0 && report.AchievementsToUnlock.Count == 0 )
		{
			return;
		}

		try
		{
			foreach ( var stat in report.StatsToSubmit )
			{
				if ( stat.Single )
				{
					Sandbox.Services.Stats.SetValue( stat.Key, stat.Amount );
				}
				else
				{
					Sandbox.Services.Stats.Increment( stat.Key, stat.Amount );
				}
			}

			Sandbox.Services.Stats.Flush();
			foreach ( var id in report.AchievementsToUnlock )
			{
				Sandbox.Services.Achievements.Unlock( id );
			}

			AnchorLedger.Sent( report );
		}
		catch ( System.Exception e )
		{
			if ( !_serviceWarned )
			{
				_serviceWarned = true;
				Log.Warning( $"Stats service unavailable, progress is kept locally: {e.Message}" );
			}
		}
	}
}
