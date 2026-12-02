using System;
using System.Text.Json.Serialization;

namespace RbSquadLauncher.Models;

/// <summary>Persisted user settings. Serialized to settings.json in the app data folder.</summary>
public sealed class AppSettings
{
    /// <summary>Base URL of the RB Squad launcher bridge.</summary>
    public string BridgeUrl { get; set; } = "http://127.0.0.1:3000";

    /// <summary>Optional API key; sent as a Bearer token when set.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Scheduled auto-join time of day, as "HH:mm" (24h, local time).</summary>
    public string JoinTime { get; set; } = "17:00";

    /// <summary>Days the scheduler fires on. Index 0 = Monday ... 6 = Sunday.</summary>
    public bool[] Days { get; set; } = new bool[7];

    /// <summary>Whether the scheduler is armed.</summary>
    public bool Armed { get; set; }

    /// <summary>
    /// Player count at or above which the server is considered "live" (vs low population).
    /// A seeding map name always reads as seeding regardless of this.
    /// </summary>
    public int LiveThreshold { get; set; } = 50;

    /// <summary>
    /// Default (true): a scheduled auto-join is skipped when the server is already live —
    /// the tool is for seeding, so once it's live the scheduled join isn't needed. When
    /// false, the scheduled join fires regardless of live/seeding. (Manual Join always joins.)
    /// </summary>
    public bool SkipJoinWhenLive { get; set; } = true;

    /// <summary>Launch the app automatically when the user logs in.</summary>
    public bool StartOnBoot { get; set; }

    /// <summary>
    /// When true (default), closing or minimizing the window hides it to the system tray
    /// and the app keeps running (so an armed schedule still fires). Exit truly quits.
    /// </summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>
    /// When true (default), if Squad isn't already running a join first launches it via
    /// Steam and waits for the main menu before opening the join link (opening the link
    /// cold-launches Squad and the join fails). When false, a join while Squad isn't
    /// running is refused with a warning instead. Applies to manual Join and auto-joins.
    /// </summary>
    public bool AutoStartSquad { get; set; } = true;

    /// <summary>
    /// When true (default), if a join the launcher started from the main menu doesn't land
    /// the player on the server (stale party, failed travel, etc.), it force-restarts Squad
    /// and retries once with a fresh link. Never engages for an already in-game session.
    /// </summary>
    public bool AutoRebootOnFailedJoin { get; set; } = true;

    public AppSettings Clone() => new()
    {
        BridgeUrl = BridgeUrl,
        ApiKey = ApiKey,
        JoinTime = JoinTime,
        Days = (bool[])Days.Clone(),
        Armed = Armed,
        LiveThreshold = LiveThreshold,
        SkipJoinWhenLive = SkipJoinWhenLive,
        StartOnBoot = StartOnBoot,
        CloseToTray = CloseToTray,
        AutoStartSquad = AutoStartSquad,
        AutoRebootOnFailedJoin = AutoRebootOnFailedJoin,
    };
}
