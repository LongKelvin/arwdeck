#!/usr/bin/env bash
# Optional: downloads the on-device AI model (OpenAI CLIP ViT-B/32, MIT licence, about 170 MB) that turns on Topics and
# scene detection in Arw Deck. It runs only on your computer: no photo is uploaded. Checked against a pinned SHA-256.
set -euo pipefail
if [ "$(uname)" = "Darwin" ]; then data="$HOME/Library/Application Support/ArwDeck"; else data="${XDG_DATA_HOME:-$HOME/.local/share}/ArwDeck"; fi
dir="$data/models/clip-vit-b32"
file="$dir/vision_model_fp16.onnx"
mkdir -p "$dir"
echo "Downloading the AI model to $dir ..."
curl -fL --retry 3 -o "$file.part" "@MODEL_URL@"
sum=$( (command -v sha256sum >/dev/null && sha256sum "$file.part" || shasum -a 256 "$file.part") | cut -d' ' -f1)
if [ "$sum" != "@MODEL_SHA256@" ]; then rm -f "$file.part"; echo "The download doesn't match the expected SHA-256." >&2; exit 1; fi
mv "$file.part" "$file"
echo "Done. The AI features are on next time Arw Deck starts."
