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

Status: `[x]` done · `[~]` done with a known gap · `[ ]` todo

### P0: skeleton
- [x] T1 `ArwDeck.Infrastructure.Portable`: linked portable files, Magick AnyCPU, Sqlite.
- [x] T2 `SkiaImageLoader : IImageLoader` (JPEG DCT-scaled decode, EXIF orientation, RAW → embedded preview, bionz via `ARWDECK_BIONZ`).
- [x] T3 Skia thumbnails/previews (`SkiaBitmaps`), portable `ThumbnailCache` and `PhotoAnalyzer`.
- [x] T4 `ArwDeck.Ai.Portable` (linked sources, CPU ONNX Runtime).
- [x] T5 `ArwDeck.Desktop` Avalonia 12 app: DI, Safelight theme tokens + styles, line icons instead of Segoe glyphs.
- [x] T6 `ArwDeck.Desktop.slnx` (Core, portable projects, Desktop, Core tests). `ArwDeck.sln` unchanged and still green.

### P1: main workflow
- [x] T7 Card detection (mount polling) + open folder (Avalonia storage pickers).
- [x] T8 Gallery: virtualized `ItemsRepeater` contact-sheet grid, click / Ctrl-Cmd / Shift / right-click selection, arrows, menus.
- [~] T9 Preview (zoom/pan viewport, info, quick edit). Clips open in the system player (no built-in video player).
- [x] T10 Export, copy, delete (progress dialogs, toasts).
- [x] T11 Settings window.

### P2: editing and AI
- [x] T12 Editor + adjust panel (looks, sliders, crop/rotate/flip, undo, compare, filmstrip, batch).
- [x] T13 Cull window (duplicates).

### P3: ship
- [x] T14 `installer/desktop/build.sh`: Linux tar.gz (+ `install.sh`, desktop entry); macOS `Arw Deck.app` zip (unsigned).
      The CLIP model is not bundled; `download-ai-model.sh` fetches it into the data folder.
- [x] T15 CI: `.github/workflows/desktop.yml` builds, tests and packages on ubuntu (linux-x64) and macos (osx-arm64).

### Verified
- Windows (same Avalonia build): gallery, selection, preview, quick edit with live looks, editor, crop mode, full-size export.
- linux-x64 and osx-arm64/osx-x64 publish with all native libraries; macOS x64 binary starts in the VM (GUI test pending a login).

### Remaining
- [ ] Hands-on test on a Linux desktop (GNOME/KDE, X11 + Wayland/XWayland) and on an Apple Silicon Mac.
- [ ] macOS: native menu bar (`NativeMenu`), signing + notarization, `.dmg`.
- [ ] Linux: Flatpak or AppImage; move deletes to the freedesktop Trash instead of deleting outright.
- [ ] Built-in video playback (LibVLCSharp) if the external player isn't enough.
- [ ] Extract shared view models into `ArwDeck.Presentation` (touches the WPF app, so done later on purpose).

## Decisions and limits

- **macOS = Apple Silicon only.** Magick.NET 15 and ONNX Runtime 1.24 ship no osx-x64 natives, so an Intel Mac build would have no
  export/metadata (Magick) and no AI. Intel Macs can keep using the Wine route or an older build.
- **RAW** develops with the 1616 px preview in the ARW unless `ARWDECK_BIONZ` points at a bionz-cli launcher (e.g. a Wine wrapper).
- **Rendering**: GPU through Avalonia/Skia. `ARWDECK_RENDER=software` forces CPU rendering for broken GPU drivers or VMs.
- **Thumbnails** are handed to the grid at about tile size (Avalonia scales bitmaps without mipmaps; large downscales alias).
- Diagnostics: `ARWDECK_DATA_DIR` (isolated data), `ARWDECK_SNAPSHOT=file.png` (renders the main window to a file after 5 s).
## Build / run

```bash
dotnet run --project src/ArwDeck.Desktop
dotnet publish src/ArwDeck.Desktop -c Release -r linux-x64 --self-contained
dotnet publish src/ArwDeck.Desktop -c Release -r osx-arm64 --self-contained
bash installer/desktop/build.sh linux-x64 osx-arm64     # packages into installer/output
```

`ARWDECK_DATA_DIR` works as in the Windows app (an isolated data folder for testing).
