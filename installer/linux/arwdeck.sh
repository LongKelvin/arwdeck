#!/usr/bin/env bash
# Arw Deck on Linux: runs the Windows build under Wine in a prefix of its own.
#
#   bash arwdeck.sh                    start Arw Deck (first run sets up the Wine prefix: a minute or two)
#   bash arwdeck.sh --install-desktop  add Arw Deck to the applications menu
#   bash arwdeck.sh --download-ai-model  download the on-device AI model (@MODEL_MB@ MB; optional, enables AI features)
#
# Needs: wine (9.0+), winetricks, cabextract. Debian/Ubuntu: sudo apt install wine winetricks cabextract
# Env:   ARWDECK_WINEPREFIX  where the prefix lives (default ~/.local/share/arwdeck/wine)
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
EXE="$HERE/app/ArwDeck.exe"
export WINEPREFIX="${ARWDECK_WINEPREFIX:-${XDG_DATA_HOME:-$HOME/.local/share}/arwdeck/wine}"
export WINEARCH=win64
# The app bundles its own .NET runtime: skip Wine's Mono and Gecko install prompts. Quiet Wine's log noise.
export WINEDLLOVERRIDES="${WINEDLLOVERRIDES:-mscoree,mshtml=}"
export WINEDEBUG="${WINEDEBUG:--all}"

die() { echo "arwdeck: $*" >&2; exit 1; }

if [[ "${1:-}" == "--install-desktop" ]]; then
    apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
    mkdir -p "$apps"
    sed -e "s|@LAUNCHER@|$HERE/arwdeck.sh|g" -e "s|@ICON@|$HERE/arwdeck.png|g" "$HERE/arwdeck.desktop" > "$apps/arwdeck.desktop"
    echo "Added Arw Deck to the applications menu ($apps/arwdeck.desktop)."
    exit 0
fi

# Pinned by installer/linux/build.ps1 from tools/models.json (OpenAI CLIP ViT-B/32 vision model, ONNX, MIT licence).
MODEL_DIR="$HERE/app/models/@MODEL_FOLDER@"
MODEL="$MODEL_DIR/@MODEL_FILE@"
if [[ "${1:-}" == "--download-ai-model" ]]; then
    command -v curl >/dev/null || die "curl isn't installed"
    mkdir -p "$MODEL_DIR"
    echo "Downloading the AI model (@MODEL_MB@ MB) from Hugging Face ..."
    curl -fL --retry 3 -o "$MODEL.part" "@MODEL_URL@" || die "download failed"
    echo "@MODEL_SHA256@  $MODEL.part" | sha256sum -c --quiet - || { rm -f "$MODEL.part"; die "the download doesn't match the expected SHA-256"; }
    mv "$MODEL.part" "$MODEL"
    cp "$HERE/CLIP-LICENSE.txt" "$MODEL_DIR/LICENSE.txt"
    echo "Done. The AI features are on next time Arw Deck starts."
    exit 0
fi

command -v wine >/dev/null || die "wine isn't installed (Debian/Ubuntu: sudo apt install wine winetricks cabextract)"
[[ -f "$EXE" ]] || die "can't find $EXE"

# WPF draws text itself and reads fonts only from C:\windows\Fonts, which a new prefix leaves almost empty:
#  - the Microsoft core fonts: WPF's last resort is Arial; without it, it stops at the first text it lays out
#    (FailFast in TypefaceMap.MapUnresolvedCharacters);
#  - Wine's own fonts (its Tahoma etc.): they cover symbols the core fonts lack, such as arrows (→). They live next
#    to the wine binary: /usr/share/wine/fonts, /opt/wine-*/share/wine/fonts.
FONTS="$WINEPREFIX/drive_c/windows/Fonts"
if [[ ! -f "$FONTS/arial.ttf" || ! -f "$FONTS/tahoma.ttf" ]]; then
    command -v winetricks >/dev/null || die "winetricks isn't installed (Debian/Ubuntu: sudo apt install winetricks cabextract)"
    echo "arwdeck: first run, setting up Wine in $WINEPREFIX ..."
    mkdir -p "$WINEPREFIX"
    wineboot --init
    if [[ ! -f "$FONTS/arial.ttf" ]]; then
        winetricks -q corefonts || die "installing fonts failed (winetricks corefonts); is cabextract installed?"
    fi
    wine_bin="$(readlink -f "$(command -v wine)")"
    for d in "$(dirname "$wine_bin")/../share/wine/fonts" /usr/share/wine/fonts /usr/local/share/wine/fonts; do
        if compgen -G "$d/*.ttf" >/dev/null; then cp "$d"/*.ttf "$FONTS/"; break; fi
    done
    [[ -f "$FONTS/tahoma.ttf" ]] || echo "arwdeck: warning: couldn't find Wine's fonts; some symbols may show as boxes" >&2
    # Wine registers the fonts in C:\windows\Fonts when its server starts: stop the one setup left running
    # (this prefix is Arw Deck's alone), so the app starts a fresh one that sees every font.
    wineserver -k 2>/dev/null || true
    wineserver -w 2>/dev/null || true
    [[ -f "$MODEL" ]] || echo "arwdeck: tip: 'bash $HERE/arwdeck.sh --download-ai-model' turns on the AI features."
fi

exec wine "$EXE" "$@"
