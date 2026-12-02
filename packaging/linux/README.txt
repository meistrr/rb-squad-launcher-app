RB Squad Launcher — Linux (x64)

One-click and scheduled joining of the RB | Royal Battalion [ENG] Squad server.
Self-contained: no .NET install required.

INSTALL (per-user, no root):
    ./install.sh
  Then launch "RB Squad Launcher" from your applications menu, or run
  `rb-squad-launcher` (ensure ~/.local/bin is on your PATH).

RUN WITHOUT INSTALLING:
    chmod +x RbSquadLauncher && ./RbSquadLauncher

UNINSTALL:
    ./uninstall.sh

NOTES:
- Requires a desktop with a system tray (StatusNotifier) for the tray feature —
  works on KDE and most desktops; GNOME needs the AppIndicator extension.
- Point the app at your RB bridge under "Bridge settings" (default
  http://127.0.0.1:3000). Settings are saved in ~/.config/RbSquadLauncher.
