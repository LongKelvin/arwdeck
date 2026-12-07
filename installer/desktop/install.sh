#!/usr/bin/env bash
# Installs Arw Deck for the current user: ~/.local/share/arwdeck + an applications-menu entry. No root needed.
#   ./install.sh            install / update
#   ./install.sh --remove   uninstall (your settings and thumbnails in ~/.local/share/ArwDeck stay)
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
dest="${XDG_DATA_HOME:-$HOME/.local/share}/arwdeck"
apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
icons="${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/256x256/apps"

if [ "${1:-}" = "--remove" ]; then
  rm -rf "$dest" "$apps/arwdeck.desktop" "$icons/arwdeck.png"
  echo "Arw Deck removed."
  exit 0
fi

mkdir -p "$dest" "$apps" "$icons"
rm -rf "$dest/app"
cp -r "$here/app" "$dest/app"
chmod +x "$dest/app/arwdeck"   # the archive may come from a Windows build host, which drops the bit
cp "$here/arwdeck.png" "$icons/arwdeck.png"
sed "s|@EXEC@|$dest/app/arwdeck|" "$here/arwdeck.desktop" > "$apps/arwdeck.desktop"
command -v update-desktop-database >/dev/null && update-desktop-database "$apps" >/dev/null 2>&1 || true
echo "Arw Deck installed. Start it from your applications menu, or run: $dest/app/arwdeck"
