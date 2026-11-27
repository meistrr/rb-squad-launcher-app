using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using RbSquadLauncher.Services;
using RbSquadLauncher.ViewModels;

namespace RbSquadLauncher.Views;

public partial class MainWindow : Window
{
    /// <summary>Set by the real exit path so Closing is not intercepted into "hide to tray".</summary>
    public bool AllowClose { get; set; }

    public MainWindow()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    /// <summary>Bring the window back from the tray.</summary>
    public void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Quit the whole app (used by File ▸ Exit and the tray Exit item).</summary>
    public void ExitApp()
    {
        AllowClose = true;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
        else
            Close();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!AllowClose)
        {
            if (Vm?.CloseToTray == true)
            {
                // Hide to tray; keep running so an armed schedule still fires.
                e.Cancel = true;
                Hide();
            }
            else
            {
                // No tray hiding: the close button means quit.
                e.Cancel = true;
                ExitApp();
            }
        }

        base.OnClosing(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty &&
            WindowState == WindowState.Minimized &&
            Vm?.CloseToTray == true)
        {
            Hide(); // minimize straight into the tray
        }
    }

    private void OnExit(object? sender, RoutedEventArgs e) => ExitApp();

    private void OnOpenSettingsFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.Directory);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo(SettingsStore.Directory) { UseShellExecute = true });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                Process.Start(new ProcessStartInfo("xdg-open", SettingsStore.Directory));
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                Process.Start(new ProcessStartInfo("open", SettingsStore.Directory));
        }
        catch { /* ignore */ }
    }

    private void OnHelp(object? sender, RoutedEventArgs e) => new HelpWindow().ShowDialog(this);

    private void OnAbout(object? sender, RoutedEventArgs e) => new AboutWindow().ShowDialog(this);
}
