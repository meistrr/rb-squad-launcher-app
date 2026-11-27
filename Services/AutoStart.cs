using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace RbSquadLauncher.Services;

/// <summary>
/// "Start on boot" (run at user login). Windows uses the per-user Run registry key;
/// Linux uses an XDG autostart .desktop entry. Both are per-user and need no elevation.
/// </summary>
public static class AutoStart
{
    private const string AppName = "RbSquadLauncher";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string? ExecutablePath => Environment.ProcessPath;

    public static bool IsSupported =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ||
        RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

    public static bool IsEnabled()
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return WindowsIsEnabled();
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                return File.Exists(LinuxDesktopPath);
        }
        catch { /* ignore */ }
        return false;
    }

    public static void Set(bool enabled)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            WindowsSet(enabled);
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            LinuxSet(enabled);
    }

    [SupportedOSPlatform("windows")]
    private static bool WindowsIsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
        return key?.GetValue(AppName) is string;
    }

    [SupportedOSPlatform("windows")]
    private static void WindowsSet(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKey);
        if (key is null) return;

        if (enabled)
        {
            var exe = ExecutablePath;
            if (!string.IsNullOrEmpty(exe))
                key.SetValue(AppName, $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue(AppName, throwOnMissingValue: false);
        }
    }

    private static string LinuxAutostartDir =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), // ~/.config
            "autostart");

    private static string LinuxDesktopPath =>
        Path.Combine(LinuxAutostartDir, AppName + ".desktop");

    private static void LinuxSet(bool enabled)
    {
        if (enabled)
        {
            Directory.CreateDirectory(LinuxAutostartDir);
            var exec = ExecutablePath ?? AppName;
            var contents =
                "[Desktop Entry]\n" +
                "Type=Application\n" +
                "Name=RB Squad Launcher\n" +
                $"Exec=\"{exec}\"\n" +
                "X-GNOME-Autostart-enabled=true\n" +
                "Terminal=false\n";
            File.WriteAllText(LinuxDesktopPath, contents);
        }
        else if (File.Exists(LinuxDesktopPath))
        {
            File.Delete(LinuxDesktopPath);
        }
    }
}
