#!/usr/bin/env bash
# Removes RB Squad Launcher for the current user.
set -e
rm -rf "$HOME/.local/share/rb-squad-launcher"
rm -f  "$HOME/.local/bin/rb-squad-launcher"
rm -f  "$HOME/.local/share/applications/rb-squad-launcher.desktop"
rm -f  "$HOME/.local/share/icons/hicolor/256x256/apps/rb-squad-launcher.png"
update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
echo "RB Squad Launcher uninstalled. (Settings in ~/.config/RbSquadLauncher were left intact.)"
