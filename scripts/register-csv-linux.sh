#!/usr/bin/env sh
set -eu

APP_EXECUTABLE="$(realpath "${1:-./Siesvy}")"
APP_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
mkdir -p "$APP_DIR"
sed "s|Exec=siesvy %f|Exec=$APP_EXECUTABLE %f|" "$(dirname "$0")/../packaging/linux/siesvy.desktop" > "$APP_DIR/siesvy.desktop"
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database "$APP_DIR" || true
fi
if command -v xdg-mime >/dev/null 2>&1; then
  xdg-mime default siesvy.desktop text/csv || true
  xdg-mime default siesvy.desktop text/comma-separated-values || true
fi
printf '%s\n' "Siesvy is installed as a CSV open-with application for this user."
