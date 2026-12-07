# Arw Deck

<img src="brand/png/icon-256.png" width="96" alt="Arw Deck logo: a viewfinder framing a banded sunset">

A personal project: the Windows app I use with my own Sony a6400 to view, delete, edit and export what's on the card.
It's free, not sponsored by anyone and not for sale. Arw Deck is an independent project, not affiliated with or endorsed by Sony.

![Arw Deck gallery](docs/screenshot.png)

**New here?** Read the [illustrated user guide](docs/USER_GUIDE.md) (also available as a [PDF](docs/Arw-Deck-User-Guide.pdf) and from **Help → User guide** in the app): install, connect the camera, edit, export, safe delete and the on-device AI, step by step.


## Which cameras

* **Card browsing and safe delete are for Sony Alpha cards only.** They rely on the Sony card layout
  (`DCIM\…MSDCF` for photos, `PRIVATE\M4ROOT` for clips, plus the camera's own index files), for example
  a6000, a6100, a6300, a6400, a6700, ZV-E10, ZV-E10 II, a7 III, a7 IV and a7 V. Other Sony lines that use the same folder
  structure should work too. It's only tested with my a6400, so check on a card you've backed up first.
* **Editing and looks work with any JPG or HEIF photo** (open any folder as a plain gallery), but photos from other
  camera brands or lines haven't been tested. RAW editing is for Sony ARW only (no CR3, NEF and so on).

## Features

* **Safe delete.** Deleting files in Explorer leaves "?" / error entries in the camera's playback, because the camera keeps its own
  indexes on the card. The app also updates the movie index (`MEDIAPRO.XML`) and resets the photo database when it's empty.
  Card metadata is backed up first to `%LOCALAPPDATA%\ArwDeck\metadata-backups`.
  If photos remain after a delete, run **MENU → Setup → Recover Image DB** once on the camera.
* **Gallery** of photos and videos grouped by shooting day: thumbnails appear instantly, sharpen in the background and are cached.
* **Edit and batch looks**: 148 LUTs in separate groups: your own groups first, the 19 default looks, then the brands (film stocks, Sony / Canon / Nikon picture styles, Sony community recipes, S-Log to Rec.709). Add your own `.cube` files into a group you name (a folder in `%LOCALAPPDATA%\ArwDeck\luts`, kept apart from the built-in brands) and choose in Settings which group the editor opens on. Light and colour sliders, from the camera JPG or the RAW.
  RAW is developed with `bionz-cli` and colour-matched to the camera JPG.
* **Export** to JPEG (4:4:4), TIFF or PNG with EXIF kept, several photos in parallel. Files on the card are never changed by editing.
  Edits are saved per photo (in `%LOCALAPPDATA%\ArwDeck\analysis.db`) and come back when you open the photo again.
* **On-device AI** (CLIP ViT-B/32, runs on this PC only, on the graphics card when it can):
  * **Find duplicates**: groups bursts and retakes, marks the best shot (sharpness, exposure, then a quality tie-break) and the rest for
    deletion; you review every group, and deleting goes through the usual safe delete.
  * **Topics**: tags photos by season and subject (Winter, People, Night, Food…) to filter the gallery.
  * **Auto edit**: sets exposure, tone and white balance from the photo's histogram and picks a default look for the scene it recognises
    (portrait, golden hour, night, landscape…). Works on one photo (Auto in the editor) or many, and every value stays editable.

  Analysis is cached per photo; Settings → On-device AI shows where the model runs and can clear the cache.
* **Menu bar**: File (open folder, recent folders, detect card or camera, preferences), Edit (edit, batch look, auto edit, crop, rotate, flip), View (zoom, filter, theme), Help (user guide, check for updates, about).
* Light / dark / system theme.

Connect the camera with **MENU → Setup → USB Connection → Mass Storage**, or use an SD card reader. MTP and Wi-Fi can't delete.

## Install

Download from [Releases](https://github.com/LongKelvin/arwdeck/releases):

* `arwdeck-setup-<version>-standalone.exe`: everything included, nothing else to install.
* `arwdeck-setup-<version>.exe`: smaller, needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).

* **Linux** (x64): `arwdeck-<version>-linux-x64.tar.gz`. Unpack it and run `./arwdeck/install.sh` (no root needed).
* **macOS** (Apple Silicon, **experimental**): `ArwDeck-<version>-osx-arm64.zip`, an unsigned app: right-click → Open the first time.

On Linux and macOS the on-device AI model is downloaded on first use (`download-ai-model.sh`). To build from source, see [docs/linux-setup.md](docs/linux-setup.md).

## Build


One entry point, one switch per operating system (Linux and macOS are native Avalonia builds, no Wine):

```
installer\build.ps1                Windows setup .exe, small and standalone (default; needs Inno Setup 6)
installer\build.ps1 -Linux         Linux tar.gz (-LinuxArch x64,arm64)
installer\build.ps1 -Mac           macOS .app zip (-MacArch arm64,x64; needs a Mac)
installer\build.ps1 -All           everything this machine can build
bash installer/desktop/build.sh linux|mac|all     the Linux/macOS part on its own
```

Packages land in `installer\output`; on Windows the Linux build runs through Git Bash.
The model's URL and SHA-256 for setup come from `tools\models.json`, which `tools\fetch-models.ps1` uses too.
For a quick build: `dotnet build ArwDeck.sln`, or `.\dev_build.ps1` to build Debug and run the app (`-Release`, `-NoRun`, `-Clean`; see the script header). The version number is in `Directory.Build.props`.

The AI model is not in git. `tools\fetch-models.ps1` downloads it (168 MB, pinned revision, SHA-256 checked) into `models\`; without it
the app builds and runs, just without Topics and scene detection. `-Dev` also fetches the text model the prompt generator and the AI tests need.
After editing the prompts in `src/ArwDeck.Ai/Prompts/clip-prompts.json`, regenerate their embeddings with `dotnet run --project tools/promptgen`.

Tests: `dotnet test --solution ArwDeck.sln` (tests that need the model skip when it isn't downloaded).

## Dependencies

* [.NET 10](https://dotnet.microsoft.com/) WPF
* [CommunityToolkit.Mvvm](https://www.nuget.org/packages/CommunityToolkit.Mvvm): view models, commands
* [FluentDialogs.Wpf](https://www.nuget.org/packages/FluentDialogs.Wpf): dialogs, progress, toasts
* [Magick.NET](https://github.com/dlemstra/Magick.NET): image encoding
* [VirtualizingWrapPanel](https://github.com/sbaeumlisberger/VirtualizingWrapPanel): gallery layout
* [Microsoft.Extensions.DependencyInjection](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection)
* [ONNX Runtime with DirectML](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime.DirectML): on-device AI on any DirectX 12 GPU, CPU fallback
* [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite): analysis cache and saved edits
* [CLIP ViT-B/32](https://github.com/openai/CLIP) (OpenAI, MIT), [ONNX export by Xenova](https://huggingface.co/Xenova/clip-vit-base-patch32)
* [xUnit v3](https://xunit.net/): tests
* `bionz-cli` (optional, for RAW development)

## Author

Kelvin (Long Kelvin), [github.com/LongKelvin](https://github.com/LongKelvin)

## License

Source-available under the [Apache License 2.0 with the Commons Clause](LICENSE): free to use, modify and share, including inside companies, but not to sell the software or offer it as a paid service. Third-party LUTs keep their own license (CC BY-SA 4.0), see [NOTICE](NOTICE).
