# Arw Deck on Linux (via Wine)

Arw Deck is a Windows (WPF) app. On Linux it runs under [Wine](https://www.winehq.org/), in a Wine prefix of its own.
It doesn't need a .NET install: the .NET runtime is bundled.

## Install

1. Install Wine 9.0 or newer, winetricks and cabextract. On Debian/Ubuntu:

   ```bash
   sudo apt install wine winetricks cabextract
   ```

2. Unpack the archive and start Arw Deck:

   ```bash
   tar -xzf arwdeck-*-linux-wine.tar.gz
   bash arwdeck/arwdeck.sh
   ```

   The first start takes a minute or two. It creates the Wine prefix in `~/.local/share/arwdeck/wine` and installs
   the Microsoft core fonts there (Arial, Tahoma and others). WPF needs them to draw any text.

3. Optional: add Arw Deck to your applications menu:

   ```bash
   bash arwdeck/arwdeck.sh --install-desktop
   ```

4. Optional: turn on the AI features (such as Topics) by downloading the on-device model,
   OpenAI's CLIP ViT-B/32 (about 170 MB, MIT licence). It runs only on your computer: no photo is uploaded.

   ```bash
   bash arwdeck/arwdeck.sh --download-ai-model
   ```

## Known limitations

- Icons show as empty boxes. They use the Segoe Fluent Icons font, which only ships with Windows.
- Camera and card detection depends on how Wine maps your drives: a mounted card has to show up as a Wine drive letter.

## Troubleshooting

Start from a terminal with Wine's error log on:

```bash
WINEDEBUG=err+all bash arwdeck/arwdeck.sh
```

To start over, delete the prefix: `rm -rf ~/.local/share/arwdeck/wine`.
