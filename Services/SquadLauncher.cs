using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace RbSquadLauncher.Services;

public enum SquadWaitResult { Ready, TimedOut, Canceled }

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

    // Any of these appearing in a newly-appended log line means Squad is at the menu.
    private static readonly string[] MenuMarkers =
    {
        "OnPreLoadMap : Loading Main Menu",
        "LoadMap: /Game/Maps/EntryMap",
        "Load map complete /Game/Maps/EntryMap",
    };

    /// <summary>Launch Squad normally through Steam (not the joinlobby link).</summary>
    public static void Launch() => LinkLauncher.Open($"steam://run/{SquadAppId}");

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

        // No log available: best-effort fixed delay.
        if (path == null)
        {
            while (DateTime.UtcNow - started < NoLogFallback)
            {
                if (ct.IsCancellationRequested) return SquadWaitResult.Canceled;
                onProgress(DateTime.UtcNow - started);
                try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return SquadWaitResult.Canceled; }
            }
            return SquadWaitResult.Ready;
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
