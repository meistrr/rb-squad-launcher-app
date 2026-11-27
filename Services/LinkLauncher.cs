using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RbSquadLauncher.Services;

/// <summary>Opens a steam:// (or any) URL with the OS default handler.</summary>
public static class LinkLauncher
{
    public static void Open(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("No URL to open.", nameof(url));

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // UseShellExecute lets the shell resolve the steam: protocol handler.
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start(new ProcessStartInfo("open", url) { UseShellExecute = false });
        }
        else
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
    }
}
