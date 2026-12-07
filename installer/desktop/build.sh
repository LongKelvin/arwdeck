#!/usr/bin/env bash
# Builds the native Arw Deck (Avalonia) packages for Linux and macOS. Self-contained: no .NET install needed to run.
#
#   installer/desktop/build.sh                       # linux-x64
#   installer/desktop/build.sh linux                 # linux-x64 + linux-arm64
#   installer/desktop/build.sh mac                   # osx-arm64 + osx-x64
#   installer/desktop/build.sh all                   # every target above
#   installer/desktop/build.sh linux-arm64 osx-arm64 # explicit runtime ids
#
# Linux: installer/output/arwdeck-<version>.<build>-<rid>.tar.gz   (unpack, run ./arwdeck/install.sh)
# macOS: installer/output/ArwDeck-<version>.<build>-<rid>.zip      ("Arw Deck.app", unsigned; build on a Mac to get
#        the icon and the executable bit)
# The Windows installers come from installer/build.ps1, which also calls this script for -Linux / -Mac.
set -euo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
here="$root/installer/desktop"
out="$root/installer/output"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props" | head -1 | tr -d '\r')
# Build number = commit count, same scheme as installer/build.ps1.
build=$(git -C "$root" rev-list --count HEAD 2>/dev/null || echo 0)
full="$version.$build"
mkdir -p "$out"

# tools/models.json is the single source of the pinned model URL and hash (no jq needed).
json() { tr -d '\n\r' < "$root/tools/models.json" | grep -o "\"$1\": *\"[^\"]*\"" | head -1 | sed 's/.*: *"\(.*\)"/\1/'; }
model_script() { # dest
  local url="https://huggingface.co/$(json repo)/resolve/$(json revision)/$(json path)"
  sed -e "s|@MODEL_URL@|$url|" -e "s|@MODEL_SHA256@|$(json sha256)|" "$here/download-ai-model.sh" > "$1"
  chmod +x "$1"
}

publish() { # rid dir
  dotnet publish "$root/src/ArwDeck.Desktop/ArwDeck.Desktop.csproj" -c Release -r "$1" --self-contained \
    -p:BuildNumber="$build" -p:IncludeAiModel=false -o "$2" -nologo -v q
}

package_linux() { # rid
  local stage; stage=$(mktemp -d)
  local dir="$stage/arwdeck"
  echo "== Linux $1 ($full)"
  publish "$1" "$dir/app"
  chmod +x "$dir/app/arwdeck"
  cp "$root/brand/png/icon-256.png" "$dir/arwdeck.png"
  cp "$here/arwdeck.desktop" "$here/install.sh" "$dir/"
  model_script "$dir/download-ai-model.sh"
  chmod +x "$dir/install.sh"
  local tgz="$out/arwdeck-$full-$1.tar.gz"
  # relative archive name: GNU tar on Git Bash reads "C:" in an absolute path as a remote host
  (cd "$out" && tar -czf "$(basename "$tgz")" -C "$stage" arwdeck)
  rm -rf "$stage"
  echo "-> $tgz"
}

package_mac() { # rid
  local stage; stage=$(mktemp -d)
  local app="$stage/Arw Deck.app"
  echo "== macOS $1 ($full)"
  mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
  publish "$1" "$app/Contents/MacOS"
  chmod +x "$app/Contents/MacOS/arwdeck"
  model_script "$stage/download-ai-model.sh"
  sed -e "s/@VERSION@/$version/g" -e "s/@BUILD@/$build/g" "$here/Info.plist" > "$app/Contents/Info.plist"
  if command -v iconutil >/dev/null; then   # macOS only: build the .icns from the brand PNGs
    local set="$stage/arwdeck.iconset"; mkdir -p "$set"
    for s in 16 32 64 128 256; do cp "$root/brand/png/icon-$s.png" "$set/icon_${s}x${s}.png"; done
    cp "$root/brand/png/icon-32.png" "$set/icon_16x16@2x.png"; cp "$root/brand/png/icon-64.png" "$set/icon_32x32@2x.png"
    cp "$root/brand/png/icon-256.png" "$set/icon_128x128@2x.png"
    iconutil -c icns "$set" -o "$app/Contents/Resources/arwdeck.icns"
  else
    echo "   (not on macOS: no .icns icon in this bundle)"
  fi
  local zip="$out/ArwDeck-$full-$1.zip"
  rm -f "$zip"
  if command -v ditto >/dev/null; then ditto -c -k --keepParent "$app" "$zip"   # keeps permissions and bundle metadata
  else (cd "$stage" && zip -qry "$zip" "Arw Deck.app"); fi
  (cd "$stage" && zip -qj "$zip" download-ai-model.sh)
  rm -rf "$stage"
  echo "-> $zip"
}

rids=()
for a in "$@"; do
  case "$a" in
    linux) rids+=(linux-x64 linux-arm64) ;;
    mac|macos|osx) rids+=(osx-arm64 osx-x64) ;;
    all) rids+=(linux-x64 linux-arm64 osx-arm64 osx-x64) ;;
    *) rids+=("$a") ;;
  esac
done
[ ${#rids[@]} -eq 0 ] && rids=(linux-x64)

for rid in "${rids[@]}"; do
  case "$rid" in
    linux-x64|linux-arm64) package_linux "$rid" ;;
    osx-x64|osx-arm64)     package_mac "$rid" ;;
    *) echo "unsupported target: $rid (use linux, mac, all, linux-x64, linux-arm64, osx-arm64, osx-x64)" >&2; exit 1 ;;
  esac
done
