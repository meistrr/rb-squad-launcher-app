using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace RbSquadLauncher.Services;

public enum SquadWaitResult { Ready, Fallback, TimedOut, Canceled }

public enum JoinOutcome { Joined, Failed, AuthFailed, Canceled }

/// <summary>
/// Starts Squad via Steam and waits until it has reached the main menu (by tailing
/// SquadGame.log) before the join link is opened — so the launcher never cold-launches
/// Squad with the joinlobby link (which fails: the game joins the party before it has
/// finished loading and never beacons the server).
/// </summary>
public static class SquadLauncher
{
    public const int SquadAppId = 393380;

    // Grace period after a "menu ready" marker, so the menu is fully interactive.
    private static readonly TimeSpan MenuGrace = TimeSpan.FromSeconds(4);

    // Used only when the log file can't be found at all.
    private static readonly TimeSpan NoLogFallback = TimeSpan.FromSeconds(75);

    // The game process name contains this; our own launcher ("RbSquadLauncher") does not.
    private const string ProcessNeedle = "squadgame";

    // Any of these appearing in a newly-appended log line means Squad is at the menu.
    private static readonly string[] MenuMarkers =
    {
        "OnPreLoadMap : Loading Main Menu",
        "LoadMap: /Game/Maps/EntryMap",
        "Load map complete /Game/Maps/EntryMap",
    };

    // Definitive "the server accepted us" line (fires ~7s after the beacon); the fastest,
    // cleanest success signal across real confirmed joins.
    private const string AcceptedMarker = "OnClientConnectionAccepted";

    // Seen while the client is actively negotiating with the server (very likely to succeed).
    private const string NegotiatingMarker = "SendPendingReservation";

    // Occasionally present on connect; kept only as a backup success signal.
    private const string WelcomeMarker = "Welcomed by server";

    // Real playable map paths contain this; the menu (EntryMap) and the between-maps
    // loading screen (TransitionMap) do not. NOTE: a successful join's "Browse:" line is
    // "<ip>:27050/Game/Maps/EntryMap" (EntryMap!), so never classify on "not EntryMap" —
    // only a positive "/Gameplay_Layers/" map load counts, and it arrives ~20-27s later.
    private const string GameplayToken = "/Gameplay_Layers/";

    // Lines that represent a map actually loading (vs. a mention of a map path).
    private static readonly string[] MapLoadTokens =
    {
        "Bringing World",
        "LoadMap:",
        "Load map complete",
    };

    // The common failure (cold launch / stuck / stale party) is SILENT — the timeout is the
    // primary detector. These are the rare explicit ones, plus the stale-party early-abort.
    private static readonly string[] JoinFailureMarkers =
    {
        "Attempting to accept invite to lobby user is already in, ignoring", // stale party
        "NetworkFailure",
        "TravelFailure",
        "PendingConnectionFailure",
    };

    // Squad couldn't log into EOS/online services because it can't get a Steam session
    // ticket (Steam offline / not signed in). No join can work until this is fixed, and a
    // reboot just relaunches into the same problem — so this is a distinct outcome.
    private static readonly string[] AuthFailureMarkers =
    {
        "Unable to start obtainment of session ticket from SteamUser",
        "Failed to login to online services",
    };

    // Require several so a single transient startup blip isn't mistaken for the failure.
    private const int AuthFailureThreshold = 3;

    /// <summary>Launch Squad normally through Steam (not the joinlobby link).</summary>
    public static void Launch() => LinkLauncher.Open($"steam://run/{SquadAppId}");

    /// <summary>Force-close Squad (used to recover from a failed join before retrying).</summary>
    public static void Kill()
    {
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.ProcessName.Contains(ProcessNeedle, StringComparison.OrdinalIgnoreCase))
                        p.Kill(entireProcessTree: true);
                }
                catch { /* may already be gone / access denied */ }
                finally { p.Dispose(); }
            }
        }
        catch { /* ignore */ }
    }

    /// <summary>
    /// Best-effort check of whether Squad is currently sitting at the main menu (vs in a
    /// game), by reading the most recent map-load in the log. Unknown/no log reads as menu,
    /// so the join-verify/reboot logic only ever engages from a menu-like state — it never
    /// reboots an active in-game session on a false negative.
    /// </summary>
    public static bool IsAtMainMenu()
    {
        var path = FindLogPath();
        if (path == null) return true;
        try
        {
            // Scan the whole log (streaming) for the most recent definitive map load.
            // A long match's map-load line can be far from the tail, so we don't shortcut.
            bool? inGame = null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs);
            string? line;
            while ((line = sr.ReadLine()) != null)
            {
                if (!IsMapLoadLine(line)) continue;
                if (line.Contains(GameplayToken, StringComparison.Ordinal)) inGame = true;
                else if (line.Contains("EntryMap", StringComparison.Ordinal)) inGame = false;
                // TransitionMap / other: leave the last definitive state unchanged.
            }
            return inGame != true; // "menu" unless the most recent definitive map was gameplay
        }
        catch { return true; }
    }

    private static bool IsMapLoadLine(string line)
    {
        foreach (var t in MapLoadTokens)
            if (line.Contains(t, StringComparison.Ordinal)) return true;
        return false;
    }

    private static bool IsJoinSuccessLine(string line)
    {
        if (line.Contains(AcceptedMarker, StringComparison.Ordinal)) return true;   // definitive, ~7s
        if (line.Contains(WelcomeMarker, StringComparison.Ordinal)) return true;    // backup
        return line.Contains(GameplayToken, StringComparison.Ordinal) && IsMapLoadLine(line); // slower backup
    }

    private static bool IsJoinFailureLine(string line)
    {
        foreach (var m in JoinFailureMarkers)
            if (line.Contains(m, StringComparison.Ordinal)) return true;
        return false;
    }

    private static bool IsAuthFailureLine(string line)
    {
        foreach (var m in AuthFailureMarkers)
            if (line.Contains(m, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Length of the current Squad log, or 0 if it doesn't exist. Capture before launching.</summary>
    public static long CurrentLogLength()
    {
        try
        {
            var path = FindLogPath();
            if (path != null)
            {
                var fi = new FileInfo(path);
                if (fi.Exists) return fi.Length;
            }
        }
        catch { /* ignore */ }
        return 0;
    }

    /// <summary>
    /// Wait until Squad reaches the main menu. Reads only log content appended after
    /// <paramref name="baselineLength"/>, and resets if the log is recreated on launch.
    /// </summary>
    public static async Task<SquadWaitResult> WaitForMainMenuAsync(
        long baselineLength,
        TimeSpan timeout,
        Action<TimeSpan> onProgress,
        CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        var deadline = started + timeout;
        var path = FindLogPath();

        // No log available: best-effort fixed delay, then signal a fallback (we couldn't confirm the menu).
        if (path == null)
        {
            while (DateTime.UtcNow - started < NoLogFallback)
            {
                if (ct.IsCancellationRequested) return SquadWaitResult.Canceled;
                onProgress(DateTime.UtcNow - started);
                try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return SquadWaitResult.Canceled; }
            }
            return SquadWaitResult.Fallback;
        }

        long pos = baselineLength;
        var carry = string.Empty;

        while (true)
        {
            if (ct.IsCancellationRequested) return SquadWaitResult.Canceled;
            if (DateTime.UtcNow > deadline) return SquadWaitResult.TimedOut;

            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists)
                {
                    var len = fi.Length;
                    if (len < pos) { pos = 0; carry = string.Empty; } // log recreated/truncated on launch
                    if (len > pos)
                    {
                        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        fs.Seek(pos, SeekOrigin.Begin);
                        using var sr = new StreamReader(fs);
                        var chunk = await sr.ReadToEndAsync(ct);
                        pos = fs.Position;

                        var scan = carry + chunk;
                        if (ContainsMarker(scan))
                        {
                            try { await Task.Delay(MenuGrace, ct); } catch (OperationCanceledException) { return SquadWaitResult.Canceled; }
                            return SquadWaitResult.Ready;
                        }
                        // Keep a short tail so a marker split across reads is still matched.
                        carry = scan.Length > 256 ? scan[^256..] : scan;
                    }
                }
            }
            catch (OperationCanceledException) { return SquadWaitResult.Canceled; }
            catch { /* transient IO; retry next tick */ }

            onProgress(DateTime.UtcNow - started);
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return SquadWaitResult.Canceled; }
        }
    }

    /// <summary>
    /// After the join link is opened, watch the log for whether the player reached a server
    /// (travels to a non-menu map / "Join succeeded") or the join failed (failure marker, or
    /// nothing conclusive before the timeout — the classic "stuck at the menu" case).
    /// Only meaningful when called from a menu state (see <see cref="IsAtMainMenu"/>).
    /// </summary>
    public static async Task<JoinOutcome> WaitForJoinOutcomeAsync(
        long baselineLength,
        TimeSpan timeout,
        Action<TimeSpan, bool> onProgress,
        CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        var deadline = started + timeout;
        var path = FindLogPath();

        // No log: can't verify. Treat as failed so the caller can reboot+retry if enabled.
        if (path == null)
        {
            while (DateTime.UtcNow < deadline)
            {
                if (ct.IsCancellationRequested) return JoinOutcome.Canceled;
                onProgress(DateTime.UtcNow - started, false);
                try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return JoinOutcome.Canceled; }
            }
            return JoinOutcome.Failed;
        }

        long pos = baselineLength;
        var carry = string.Empty;
        var negotiating = false;
        var authErrors = 0;

        while (true)
        {
            if (ct.IsCancellationRequested) return JoinOutcome.Canceled;
            if (DateTime.UtcNow > deadline) return JoinOutcome.Failed;

            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists)
                {
                    var len = fi.Length;
                    if (len < pos) { pos = 0; carry = string.Empty; }
                    if (len > pos)
                    {
                        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        fs.Seek(pos, SeekOrigin.Begin);
                        using var sr = new StreamReader(fs);
                        var chunk = await sr.ReadToEndAsync(ct);
                        pos = fs.Position;

                        carry += chunk;
                        var nl = carry.LastIndexOf('\n');
                        var complete = nl >= 0 ? carry[..nl] : string.Empty;
                        carry = nl >= 0 ? carry[(nl + 1)..] : carry;

                        foreach (var line in complete.Split('\n'))
                        {
                            if (IsJoinFailureLine(line)) return JoinOutcome.Failed;     // rare explicit / stale party
                            if (IsAuthFailureLine(line) && ++authErrors >= AuthFailureThreshold)
                                return JoinOutcome.AuthFailed;                          // Steam/EOS login broken
                            if (IsJoinSuccessLine(line)) return JoinOutcome.Joined;
                            if (!negotiating && line.Contains(NegotiatingMarker, StringComparison.Ordinal))
                                negotiating = true; // actively trying — very likely to succeed
                        }
                        // The usual failure is silent: no success line ever appears, so the
                        // timeout below is the real failure detector.
                    }
                }
            }
            catch (OperationCanceledException) { return JoinOutcome.Canceled; }
            catch { /* transient IO; retry */ }

            onProgress(DateTime.UtcNow - started, negotiating);
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return JoinOutcome.Canceled; }
        }
    }

    private static bool ContainsMarker(string text)
    {
        foreach (var m in MenuMarkers)
            if (text.Contains(m, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Locate SquadGame.log on Windows or Linux (Proton), or null if not found.</summary>
    public static string? FindLogPath()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var p = Path.Combine(local, "SquadGame", "Saved", "Logs", "SquadGame.log");
            return File.Exists(p) ? p : null;
        }

        // Linux (Proton): the log lives inside the Steam compatdata prefix for the app.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] steamRoots =
        {
            Path.Combine(home, ".steam", "steam"),
            Path.Combine(home, ".local", "share", "Steam"),
            Path.Combine(home, ".steam", "root"),
            Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
        };

        foreach (var root in steamRoots)
        {
            var p = Path.Combine(
                root, "steamapps", "compatdata", SquadAppId.ToString(),
                "pfx", "drive_c", "users", "steamuser", "AppData", "Local",
                "SquadGame", "Saved", "Logs", "SquadGame.log");
            if (File.Exists(p)) return p;
        }

        return null;
    }
}
