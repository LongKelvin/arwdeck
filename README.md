# Sony Media Manager

<img src="brand/png/icon-256.png" width="96" alt="Sony Media Manager logo: a viewfinder framing a banded sunset">

A personal project: the Windows app I use with my own Sony a6400 to view, delete, edit and export what's on the card.

## Features

* **Safe delete.** Deleting files in Explorer leaves "?" / error entries in the camera's playback, because the camera keeps its own
  indexes on the card. The app also updates the movie index (`MEDIAPRO.XML`) and resets the photo database when it's empty.
  Card metadata is backed up first to `%LOCALAPPDATA%\SonyMediaManager\metadata-backups`.
  If photos remain after a delete, run **MENU → Setup → Recover Image DB** once on the camera.
* **Gallery** of photos and videos grouped by shooting day: thumbnails appear instantly, sharpen in the background and are cached.
* **Edit and batch looks**: 148 LUTs grouped by brand (film stocks, Sony / Canon / Nikon picture styles, Sony community recipes, S-Log to Rec.709) plus your own `.cube` files, light and colour sliders, from the camera JPG or the RAW.
  RAW is developed with `bionz-cli` and colour-matched to the camera JPG.
* **Export** to JPEG (4:4:4), TIFF or PNG with EXIF kept, several photos in parallel. Files on the card are never changed by editing.
* Light / dark / system theme.

Connect the camera with **MENU → Setup → USB Connection → Mass Storage**, or use an SD card reader. MTP and Wi-Fi can't delete.

## Install

Download from [Releases](https://github.com/LongKelvin/sony-media-manager/releases):

* `sony-media-manager-setup-<version>-standalone.exe`: everything included, nothing else to install.
* `sony-media-manager-setup-<version>.exe`: smaller, needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).

## Build

```
installer\build.ps1
```

This publishes the app and builds both installers into `installer\output` (requires [Inno Setup 6](https://jrsoftware.org/isdl.php)).
For a quick build: `dotnet build SonyMediaManager.sln`, or `.\dev_build.ps1` to build Debug and run the app (`-Release`, `-NoRun`, `-Clean`; see the script header). The version number is in `Directory.Build.props`.

## Architecture

| Project | What's in it |
|---|---|
| `src/SonyMediaManager.Core` | No UI. Card scan and safe delete (`SonyCard`), colour engine, LUTs, pixel buffers, export options and naming, settings model, interfaces (`IImageLoader`, `IImageEncoder`, `ILutLibrary`, `ISettingsStore`) and use cases (`ExportService`, `FileCopier`). |
| `src/SonyMediaManager.Infrastructure` | WIC decoding and bionz-cli RAW develop, ImageMagick encoding, LUT library, JSON settings, thumbnail disk cache, DI registration (`AddMediaServices`). |
| `src/SonyMediaManager.App` | WPF, MVVM ([CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/)). `Views` (windows and XAML only), `ViewModels`, `Services` (dialogs, windows, shell, drive monitor, thumbnails, export), `Behaviors`, `Converters`, `Themes`. |

`tools/lutgen` generates the built-in camera-maker and recipe looks (`dotnet run tools/lutgen/LutGen.cs`); sources and credits are in `luts/SOURCES.md`.

Dependencies point inwards: App → Infrastructure → Core. View models get their services through constructor injection (`App.xaml.cs` is the composition root) and never create windows or dialogs themselves. A new feature usually means a use case in Core, an implementation in Infrastructure if it needs IO, then a view model and a view.

## Dependencies

* [.NET 10](https://dotnet.microsoft.com/) WPF
* [CommunityToolkit.Mvvm](https://www.nuget.org/packages/CommunityToolkit.Mvvm): view models, commands
* [FluentDialogs.Wpf](https://www.nuget.org/packages/FluentDialogs.Wpf): dialogs, progress, toasts
* [Magick.NET](https://github.com/dlemstra/Magick.NET): image encoding
* [VirtualizingWrapPanel](https://github.com/sbaeumlisberger/VirtualizingWrapPanel): gallery layout
* [Microsoft.Extensions.DependencyInjection](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection)
* `bionz-cli` (optional, for RAW development)

## Author

Kelvin (Long Kelvin), [github.com/LongKelvin](https://github.com/LongKelvin)

## License

Source-available under the [Apache License 2.0 with the Commons Clause](LICENSE): free to use, modify and share, including inside companies, but not to sell the software or offer it as a paid service. Third-party LUTs keep their own license (CC BY-SA 4.0), see [NOTICE](NOTICE).
