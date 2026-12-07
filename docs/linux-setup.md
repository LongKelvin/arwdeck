# Arw Deck on Linux: build from source

Most people just need the `arwdeck-<version>-linux-x64.tar.gz` from [Releases](https://github.com/LongKelvin/arwdeck/releases)
(unpack, run `./arwdeck/install.sh`). This page is for building the Avalonia client (`src/ArwDeck.Desktop`) yourself.
It is a second client next to the Windows (WPF) app and shares `ArwDeck.Core` with it. Tested on Ubuntu 24.04 (WSL2 with WSLg).

## Requirements

- Linux x64 with a desktop session (X11 or Wayland/XWayland).
- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The 9.0 SDK from some distro repositories can't build it
  (`NETSDK1045`); install 10.0 from Microsoft's packages or with `dotnet-install.sh`.
- Git. If the app fails to start for lack of native libraries, install them (Debian/Ubuntu):
  `sudo apt install -y libfontconfig1 libx11-6 libice6 libsm6 libgl1`

## Run from source

```bash
git clone https://github.com/LongKelvin/arwdeck.git
cd arwdeck
dotnet run --project src/ArwDeck.Desktop -c Release
```

## Publish a self-contained build

The result needs no .NET runtime on the machine that runs it.

```bash
dotnet publish src/ArwDeck.Desktop -c Release -r linux-x64 --self-contained -o dist-desktop-linux
./dist-desktop-linux/arwdeck
```

## Install into your applications menu

```bash
bash installer/desktop/build.sh linux-x64       # writes installer/output/arwdeck-<version>.<build>-linux-x64.tar.gz
# on Windows: .installerbuild.ps1 -Linux       (runs the same script through Git Bash)
tar xzf installer/output/arwdeck-*-linux-x64.tar.gz
cd arwdeck && bash install.sh                 # per user, no root; "./install.sh --remove" uninstalls
```

## On-device AI model (optional)

The CLIP model is not bundled. `download-ai-model.sh` (in the package, and in `installer/desktop`) fetches it into the data folder.
Without it everything else works; only the AI features are off.

## Test on WSL2

Windows 11 runs Linux GUI apps through WSLg. Publish on Windows if your WSL has only the 9.0 SDK, then run inside WSL:

```bash
cd /mnt/c/<path-to-repo>/dist-desktop-linux
ARWDECK_DATA_DIR=~/arwdeck-test ./arwdeck
```

Copy test photos onto the Linux filesystem (`~/photos`); reading from `/mnt/c` is slow.

## Environment variables

| Variable | Effect |
|---|---|
| `ARWDECK_DATA_DIR` | Use this folder for settings, thumbnails and the analysis database (isolated test data). |
| `ARWDECK_RENDER=software` | Force CPU rendering when the GPU driver or VM misbehaves. |
| `ARWDECK_SNAPSHOT=file.png` | Render the main window to a PNG after 5 seconds. Handy for headless checks. |
| `ARWDECK_BIONZ` | Path to a `bionz-cli` launcher (for example a Wine wrapper) to develop RAW files at full size. |

## Known limits

- **RAW** files use the 1616 px preview embedded in the ARW, because `bionz-cli.exe` is Windows only (see `ARWDECK_BIONZ`).
- **Cards** are detected by polling mounted drives under `/media`, `/run/media` and `/mnt`. If yours isn't found, open the folder with Ctrl+O.
- **Video clips** open in the system player; there is no built-in player.
- **Delete** removes files outright; the freedesktop Trash is not used yet.
- There is no Flatpak or AppImage yet.
- **macOS** builds only for Apple Silicon (`osx-arm64`): Magick.NET and ONNX Runtime ship no Intel natives. The same
  `installer/desktop/build.sh osx-arm64` produces an unsigned `Arw Deck.app` zip.

## Layout

```
src/ArwDeck.Core                     shared with the Windows app
src/ArwDeck.Infrastructure.Portable  Skia decoding, Magick.NET, SQLite (linked from the Windows infrastructure where portable)
src/ArwDeck.Ai.Portable              CPU ONNX Runtime
src/ArwDeck.Desktop                  Avalonia app
ArwDeck.Desktop.slnx                 solution for the Linux/macOS client (the Windows app is in ArwDeck.sln)
```

CI (`.github/workflows/desktop.yml`) builds, tests and packages on Ubuntu and macOS for every pull request.
