#!/usr/bin/env bash
# Build the per-user .tar.gz package.
# Usage: build-tarball.sh <version> <publish-dir> <out-dir>
set -euo pipefail
VER="$1"; PUB="$2"; OUT="$3"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
NAME="rb-squad-launcher-${VER}-linux-x64"
STAGE="${OUT}/${NAME}"

mkdir -p "$STAGE"
cp "$PUB/RbSquadLauncher" "$STAGE/RbSquadLauncher"
cp "$ROOT/Assets/rb-lion-256.png" "$STAGE/rb-lion.png"
cp "$ROOT/packaging/linux/install.sh" \
   "$ROOT/packaging/linux/uninstall.sh" \
   "$ROOT/packaging/linux/rb-squad-launcher.desktop.in" \
   "$ROOT/packaging/linux/README.txt" "$STAGE/"
chmod +x "$STAGE/RbSquadLauncher" "$STAGE/install.sh" "$STAGE/uninstall.sh"

tar -czf "${OUT}/RbSquadLauncher-${VER}-linux-x64.tar.gz" -C "$OUT" "$NAME"
rm -rf "$STAGE"
echo "Built ${OUT}/RbSquadLauncher-${VER}-linux-x64.tar.gz"
