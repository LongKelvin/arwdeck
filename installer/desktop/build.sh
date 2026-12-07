#!/usr/bin/env bash
# Builds the native Arw Deck (Avalonia) packages for Linux and macOS.
#
#   installer/desktop/build.sh                     # linux-x64
#   installer/desktop/build.sh linux-arm64 osx-arm64 osx-x64
#
# Linux: installer/output/arwdeck-<version>-<rid>.tar.gz (unpack, run ./arwdeck/install.sh or ./arwdeck/app/arwdeck)
# macOS: installer/output/ArwDeck-<version>-<rid>.zip  ("Arw Deck.app", unsigned)
# Self-contained: no .NET install needed on the target machine.
set -euo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
here="$root/installer/desktop"
out="$root/installer/output"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props")
build=$(git -C "$root" rev-list --count HEAD 2>/dev/null || echo 0)
mkdir -p "$out"

# tools/models.json is the single source of the pinned model URL and hash (no jq needed).
json() { tr -d '\n' < "$root/tools/models.json" | grep -o "\"$1\": *\"[^\"]*\"" | head -1 | sed 's/.*: *"\(.*\)"/\1/'; }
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
  publish "$1" "$dir/app"
  chmod +x "$dir/app/arwdeck"
  cp "$root/brand/png/icon-256.png" "$dir/arwdeck.png"
  cp "$here/arwdeck.desktop" "$here/install.sh" "$dir/"
  model_script "$dir/download-ai-model.sh"
  chmod +x "$dir/install.sh"
  local tgz="$out/arwdeck-$version-$1.tar.gz"
  tar -C "$stage" -czf "$tgz" arwdeck
  rm -rf "$stage"
  echo "built $tgz"
}

package_mac() { # rid
  local stage; stage=$(mktemp -d)
  local app="$stage/Arw Deck.app"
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
  fi
  local zip="$out/ArwDeck-$version-$1.zip"
  rm -f "$zip"
  if command -v ditto >/dev/null; then ditto -c -k --keepParent "$app" "$zip"   # keeps permissions and bundle metadata
  else (cd "$stage" && zip -qry "$zip" "Arw Deck.app"); fi
  (cd "$stage" && zip -qj "$zip" download-ai-model.sh)
  rm -rf "$stage"
  echo "built $zip"
}

rids=("$@"); [ ${#rids[@]} -eq 0 ] && rids=(linux-x64)
for rid in "${rids[@]}"; do
  case "$rid" in
    linux-*) package_linux "$rid" ;;
    osx-*)   package_mac "$rid" ;;
    *) echo "unsupported runtime: $rid" >&2; exit 1 ;;
  esac
done
