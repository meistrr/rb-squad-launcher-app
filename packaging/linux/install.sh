#!/usr/bin/env bash
# Installs RB Squad Launcher for the current user (no root needed).
set -e
cd "$(dirname "$0")"

APPDIR="$HOME/.local/share/rb-squad-launcher"
BINDIR="$HOME/.local/bin"
APPS="$HOME/.local/share/applications"
ICONS="$HOME/.local/share/icons/hicolor/256x256/apps"

mkdir -p "$APPDIR" "$BINDIR" "$APPS" "$ICONS"

install -m 0755 RbSquadLauncher "$APPDIR/RbSquadLauncher"
install -m 0644 rb-lion.png "$ICONS/rb-squad-launcher.png"
ln -sf "$APPDIR/RbSquadLauncher" "$BINDIR/rb-squad-launcher"

sed "s|@EXEC@|$APPDIR/RbSquadLauncher|g" rb-squad-launcher.desktop.in > "$APPS/rb-squad-launcher.desktop"
chmod 0644 "$APPS/rb-squad-launcher.desktop"
update-desktop-database "$APPS" 2>/dev/null || true
gtk-update-icon-cache "$HOME/.local/share/icons/hicolor" 2>/dev/null || true

echo
echo "RB Squad Launcher installed for $USER."
echo "  Launch it from your applications menu (search 'RB Squad Launcher'),"
echo "  or run: rb-squad-launcher   (ensure ~/.local/bin is on your PATH)"
echo "  Uninstall with: ./uninstall.sh"
