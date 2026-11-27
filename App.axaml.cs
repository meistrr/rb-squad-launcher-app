using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using RbSquadLauncher.ViewModels;
using RbSquadLauncher.Views;

namespace RbSquadLauncher;

public partial class App : Application
{
    private TrayIcon? _trayIcon;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel();
            var window = new MainWindow { DataContext = vm };
            desktop.MainWindow = window;

            // Keep the process alive when the window is hidden to the tray.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            SetupTray(window, vm, desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTray(
        MainWindow window,
        MainViewModel vm,
        IClassicDesktopStyleApplicationLifetime desktop)
    {
        WindowIcon? icon = null;
        try
        {
            icon = new WindowIcon(AssetLoader.Open(
                new Uri("avares://RbSquadLauncher/Assets/rb-lion.ico")));
        }
        catch { /* fall back to no icon */ }

        var showItem = new NativeMenuItem("Show");
        showItem.Click += (_, _) => window.ShowFromTray();

        var joinItem = new NativeMenuItem("Join RB now") { Command = vm.JoinCommand };

        var armItem = new NativeMenuItem(vm.ArmButtonText) { Command = vm.ToggleArmCommand };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.ArmButtonText))
                armItem.Header = vm.ArmButtonText;
        };

        var exitItem = new NativeMenuItem("Exit");
        exitItem.Click += (_, _) => window.ExitApp();

        var menu = new NativeMenu();
        menu.Add(showItem);
        menu.Add(joinItem);
        menu.Add(armItem);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "RB Squad Launcher",
            IsVisible = true,
            Menu = menu,
        };
        _trayIcon.Clicked += (_, _) => window.ShowFromTray();

        TrayIcon.SetIcons(this, new TrayIcons { _trayIcon });

        // Remove the tray icon cleanly on real shutdown.
        desktop.ShutdownRequested += (_, _) =>
        {
            if (_trayIcon != null) _trayIcon.IsVisible = false;
        };
    }
}
