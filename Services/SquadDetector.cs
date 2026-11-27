using System;
using System.Diagnostics;

namespace RbSquadLauncher.Services;

/// <summary>
/// Detects whether the Squad game is running. Opening a join link while Squad is NOT
/// running cold-launches it, and the game joins the party before it finishes
/// initializing and never beacons the server — so the join silently fails. The player
/// must have Squad already running (and sitting at the main menu) first.
/// </summary>
public static class SquadDetector
{
    // The shipping game binary is "SquadGame-Win64-Shipping.exe" (ProcessName contains
    // "SquadGame"). Matching "squadgame" catches it on Windows and under Proton/Wine,
    // and deliberately excludes this launcher's own process ("RbSquadLauncher").
    private const string Needle = "squadgame";

    public static bool IsRunning()
    {
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.ProcessName.Contains(Needle, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch
                {
                    // Access to some processes can throw; skip them.
                }
                finally
                {
                    p.Dispose();
                }
            }
        }
        catch
        {
            // If enumeration fails entirely, report "unknown" as not running.
        }

        return false;
    }
}
