using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using RbSquadLauncher.Services;

namespace RbSquadLauncher.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        VersionText.Text = $"Version {version}";
    }

    private void OnOpenSite(object? sender, RoutedEventArgs e)
    {
        try { LinkLauncher.Open("https://royalbattalion.xyz/"); }
        catch { /* ignore */ }
    }
}
