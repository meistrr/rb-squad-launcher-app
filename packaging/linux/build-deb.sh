#!/usr/bin/env bash
# Build a native .deb (needs dpkg-deb — runs on the Linux CI runner).
# Usage: build-deb.sh <version> <publish-dir> <out-dir>
set -euo pipefail
VER="$1"; PUB="$2"; OUT="$3"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PKG="$(mktemp -d)/pkg"

mkdir -p "$PKG/DEBIAN" \
         "$PKG/opt/rb-squad-launcher" \
         "$PKG/usr/share/applications" \
         "$PKG/usr/share/icons/hicolor/256x256/apps" \
         "$PKG/usr/bin"

install -m0755 "$PUB/RbSquadLauncher" "$PKG/opt/rb-squad-launcher/RbSquadLauncher"
install -m0644 "$ROOT/Assets/rb-lion-256.png" "$PKG/usr/share/icons/hicolor/256x256/apps/rb-squad-launcher.png"
sed 's|@EXEC@|/opt/rb-squad-launcher/RbSquadLauncher|g' \
    "$ROOT/packaging/linux/rb-squad-launcher.desktop.in" \
    > "$PKG/usr/share/applications/rb-squad-launcher.desktop"
chmod 0644 "$PKG/usr/share/applications/rb-squad-launcher.desktop"
ln -s /opt/rb-squad-launcher/RbSquadLauncher "$PKG/usr/bin/rb-squad-launcher"

INSTALLED_KB="$(du -sk "$PKG/opt" | cut -f1)"
{
  printf 'Package: rb-squad-launcher\n'
  printf 'Version: %s\n' "$VER"
  printf 'Section: games\n'
  printf 'Priority: optional\n'
  printf 'Architecture: amd64\n'
  printf 'Maintainer: Royal Battalion community <noreply@royalbattalion.xyz>\n'
  printf 'Installed-Size: %s\n' "$INSTALLED_KB"
  printf 'Description: RB Squad Launcher\n'
  printf ' One-click and scheduled joining of the RB | Royal Battalion [ENG] Squad server.\n'
} > "$PKG/DEBIAN/control"

mkdir -p "$OUT"
dpkg-deb --build --root-owner-group "$PKG" "${OUT}/rb-squad-launcher_${VER}_amd64.deb"
echo "Built ${OUT}/rb-squad-launcher_${VER}_amd64.deb"
