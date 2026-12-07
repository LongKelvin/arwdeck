# Arw Deck on Linux and macOS: native port

The Wine build works, but it is slow and looks wrong (no Segoe icons, no card detection, no GPU path).
This port adds a **second, native desktop client** built with **Avalonia** (Skia rendering, XAML + MVVM like WPF).
The WPF app (`src/ArwDeck.App`) and its Windows-only infrastructure stay as they are. The new client does not
touch them.

## What is already portable

| Project | Target | Status |
|---|---|---|
| `ArwDeck.Core` | `net10.0` | Portable. Domain, colour engine, LUTs, culling, export orchestration. |
| `ArwDeck.Ai` | `net10.0` | Portable code, but the `OnnxRuntime.DirectML` package only ships Windows natives. |
| `ArwDeck.Infrastructure` | `net10.0-windows` + WPF | About 70 % portable. Only `WicImageLoader`, `WpfBitmaps` and `ThumbnailCache` use WIC/WPF, plus one line in `PhotoAnalyzer`. |
| `ArwDeck.App` | WPF | Windows only. The ViewModels are mostly plain (CommunityToolkit.Mvvm), but they hold `ImageSource`, `Brush` and `Dispatcher`. |

## Approach

The goal is something fast to ship, so: **no refactor of the Windows projects; link and fork instead.**

```
src/
  ArwDeck.Core                      (shared, unchanged)
  ArwDeck.Ai                        (unchanged; Windows/DirectML)
  ArwDeck.Infrastructure            (unchanged; Windows/WIC)
  ArwDeck.App                       (unchanged; WPF)
  ArwDeck.Ai.Portable          NEW  links ../ArwDeck.Ai/*.cs, uses Microsoft.ML.OnnxRuntime (CPU; CoreML on macOS)
  ArwDeck.Infrastructure.Portable  NEW  links the portable infra files, adds Skia decoding instead of WIC
  ArwDeck.Desktop              NEW  Avalonia app: forked ViewModels + new Views
```

- **Linked source** (`<Compile Include="..\ArwDeck.Infrastructure\LutLibrary.cs" Link=... />`): one copy of the code,
  and Windows csproj files untouched. Fixes in shared files reach both apps.
- **Image decoding**: SkiaSharp (already shipped with Avalonia). JPEG decode with DCT scaling (`SKCodec` scaled
  dimensions), the equivalent of WIC's `DecodePixelWidth`. Output stays `PixelImage` (BGRA), so `ColorEngine`/`CubeLut`
  run unchanged.
- **Display**: `PixelImage` → Avalonia `WriteableBitmap` (one memcpy of BGRA). No intermediate encode.
- **RAW**: `bionz-cli.exe` is Windows only. On Linux and macOS, RAW uses the embedded 1616 px preview (the existing
  fallback when `HasRawDeveloper == false`). Optional later: run bionz via Wine when `ARWDECK_BIONZ` is set.
- **Encode / metadata**: Magick.NET `Q16-AnyCPU` (Linux x64/arm64, macOS x64/arm64 natives).
- **AI**: plain `Microsoft.ML.OnnxRuntime`. `AppendExecutionProvider_DML` fails at runtime and the existing CPU
  fallback takes over.
- **ViewModels**: forked into `ArwDeck.Desktop/ViewModels`. The only changes are `ImageSource`→`Bitmap`,
  `Brush`→`IBrush` and `Dispatcher`→`Dispatcher.UIThread`. Extracting a shared `ArwDeck.Presentation` project is
  deferred: it would mean editing the WPF app.
- **Platform services**: card detection by polling `DriveInfo` (`/media`, `/run/media`, `/Volumes`); `xdg-open` /
  `open` in place of `explorer.exe`; Avalonia `StorageProvider` for file and folder pickers; Fluent icons from a
  bundled font, not Segoe.
- **Performance**: ReadyToRun + TieredPGO as in WPF, `VirtualizingStackPanel`/`ItemsRepeater` for the gallery,
  thumbnails decoded off the UI thread and handed over as finished bitmaps, a pooled `PixelImage` buffer reused.

## Tasks

Status: `[ ]` todo · `[x]` done

### P0: skeleton (runs and shows a folder)
- [ ] T1 `ArwDeck.Infrastructure.Portable`: link portable files, Magick AnyCPU, Sqlite.
- [ ] T2 `SkiaImageLoader : IImageLoader` (JPEG decode with scaling, EXIF orientation, RAW → embedded preview).
- [ ] T3 `SkiaBitmaps` + `PortableThumbnailCache` (quick EXIF thumbnail, sharp 360 px, disk cache), `PortablePhotoAnalyzer`.
- [ ] T4 `ArwDeck.Ai.Portable` (linked sources, CPU OnnxRuntime).
- [ ] T5 `ArwDeck.Desktop` Avalonia app: DI host, theme (port `Theme.xaml` colours), `MainWindow` shell.
- [ ] T6 Add the new projects to `ArwDeck.sln`; `dotnet build` stays green for the WPF app.

### P1: main workflow
- [ ] T7 Card detection (`PortableDriveMonitor`, poll) + open folder.
- [ ] T8 Gallery: virtualized thumbnail grid, selection, filters, quick looks.
- [ ] T9 Preview window (zoom/pan `ImageStage` port) + video thumbnail placeholder.
- [ ] T10 Export (options dialog, progress, `ExportService`).
- [ ] T11 Settings window (theme, cache, AI toggle).

### P2: editing and AI
- [ ] T12 Editor + Adjust panel (looks, tone, crop/rotate overlay).
- [ ] T13 Cull window (AI scores, duplicates).

### P3: ship
- [ ] T14 Publish scripts: `linux-x64` tar.gz + `.desktop`; `osx-arm64`/`osx-x64` `.app` bundle (unsigned).
- [ ] T15 CI job: build the Desktop project on ubuntu + macos runners.

## Build / run

```bash
dotnet run --project src/ArwDeck.Desktop
dotnet publish src/ArwDeck.Desktop -c Release -r linux-x64 --self-contained
dotnet publish src/ArwDeck.Desktop -c Release -r osx-arm64 --self-contained
```

`ARWDECK_DATA_DIR` works as in the Windows app (an isolated data folder for testing).
