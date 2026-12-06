# a6400 Media Manager

<img src="brand/png/icon-256.png" width="96" alt="a6400 Media Manager logo: a viewfinder framing a banded sunset">

Desktop app (Windows, .NET 10 WPF) to view and **permanently delete** photos/videos on a Sony a6400 card
without leaving "?" / unknown / error items in the camera's playback.

Run: `dist\A6400MediaManager.exe` (optional argument: a card/folder path, e.g. `A6400MediaManager.exe F:\`).

## Why Explorer deletion breaks camera playback

The a6400 doesn't only look at files. It also keeps its own indexes on the card:

| What | Where | Format |
|---|---|---|
| Photos | `DCIM\1xxMSDCF\DSCxxxxx.JPG / .ARW` | files |
| Photo database | `AVF_INFO\AVIN0001.BNP/INP/INT, PRV00001.BIN` | proprietary binary |
| XAVC S movies | `PRIVATE\M4ROOT\CLIP\C0001.MP4` + `C0001M01.XML`, `THMBNL\C0001T01.JPG`, `SUB\` proxy | files |
| Movie index | `PRIVATE\M4ROOT\MEDIAPRO.XML` | XML |

When Explorer deletes only `C0001.MP4` (or `DSC01234.JPG`), the indexes still list those files, so the camera
shows broken entries.

## What the app does on delete

* **Videos:** deletes the MP4, sidecar XML, thumbnail and proxy, then removes the clip's `<Material>` entry from
  `MEDIAPRO.XML`. Only that block is cut out; every other byte stays the same. The camera stays consistent with no camera step needed.
* **Photos:** deletes JPG and ARW together.
  * If **no photos remain** (for example after **Delete ALL**), the stale `AVF_INFO` database is removed, so the camera starts a clean one.
  * If some photos remain, run **MENU → Setup (toolbox) → Recover Image DB** once on the camera. It takes a few seconds and deletes nothing.
    The photo database is a closed binary format, so the app doesn't patch it.
* Before any change, `MEDIAPRO.XML` and `AVF_INFO` are backed up to
  `%LOCALAPPDATA%\A6400MediaManager\metadata-backups\<timestamp>\`.
* AVCHD clips are view/copy only. Their playlist database is binary, so delete them in the camera.

## Connection modes

| Mode | View | Delete | Notes |
|---|---|---|---|
| USB, **Mass Storage** | ✅ | ✅ | **Use this.** Camera: MENU → Setup → USB Connection → Mass Storage |
| SD card reader | ✅ | ✅ | Same as above, and faster than the camera's USB 2.0 |
| USB, MTP / Auto | partial | ❌ | Windows sees only part of the card. The app can't reach the indexes, so it doesn't use MTP |
| Wi-Fi (Send to Smartphone / Imaging Edge) | read-only | ❌ | The camera only lets you browse and download over Wi-Fi. There is no delete command |
| Bluetooth | ❌ | ❌ | BLE is only for location info and remote/power pairing. It carries no image data |

## Look and feel ("Safelight")

* Neutral "contact sheet" greys so the UI never tints how a photo is judged: true-neutral surfaces (dark grey, not black;
  print grey, not white), warmth only in the text, an ink-coloured primary button, and the accent kept for selection and focus.
  **Settings** (gear in the title bar) has three themes: **System** (follows Windows light/dark live), Light and Dark.
  The accent can be the Windows accent colour or a preset named after a photographic process (Safelight amber by default,
  Cyanotype, Darkroom red, Verdigris, Silver). Settings are saved in `%LOCALAPPDATA%\A6400MediaManager\settings.json`.
* Every window has the same custom title bar: logo, context, theme toggle, settings, and caption buttons with Snap Layouts.
  It keeps Windows 11 rounded corners and the shadow.
* Standard controls use WPF's Fluent theme. FluentDialogs (dialogs, progress, toasts) follow the same theme and accent.
* Brand files (SVG logo, small-size cut, reversed versions, `app.ico`, PNG icons) are in `brand/`.

## Gallery

* The gallery is virtualized, so only visible tiles exist. Thumbnails load on demand, visible ones first, and are cached in
  `%LOCALAPPDATA%\A6400MediaManager\thumbs`, so reopening a card is instant. The card scan reads each folder once.
* **Right-click** menu: Open, Edit, Batch look, **Quick export with look ▸ (pick a LUT)**, Copy to PC, Show in Explorer,
  Copy path, Select all / photos / videos / same day, Delete.
* The sidebar lists **shooting days**; click one to show only that day. The card chip in the title bar switches cards or opens a folder.
* Keys: `Enter` open, `E` edit, `B` batch look, `Del` delete, `F5` refresh. The **Size** slider sets the tile size.

## Edit and batch looks

Both open as **independent windows** with their own taskbar button. You can keep several open.

* **Edit…** (`E`): each selected photo has its own settings. **Copy look to all** copies the current photo's settings to the rest.
* **Batch look / LUT…** (`B`): one shared look for all selected photos. Browse the strip to check it on different shots,
  then **Apply to N photos and export**.
* **Quick export with look ▸** in the right-click menu goes straight to export with a LUT and no editor.

Controls: **Source**, **Look** (19 LUTs from `a6400-lut-app\luts` with live tile previews, **Strength**, **Add .cube…**),
**Light** (Exposure, Contrast, Highlights, Shadows, Whites, Blacks), **Color** (Temperature, Tint, Vibrance, Saturation).
Double-click a slider label to reset it. `L`/`R` rotate, hold `\` or the button to see the original, `Ctrl+0` resets.

### Source: JPG or RAW

| Source | What it does |
|---|---|
| **Camera JPG** (default) | The looks were designed on camera JPEGs. Fastest and most faithful. |
| **RAW → matched to camera colours** | Develops the ARW with `bionz-cli` (full-res directional demosaic), then fits a per-photo colour transform to the camera JPG twin (3 tone curves + 3×3 matrix). Looks then render correctly on RAW. Measured difference from the camera JPG: 1.8/255 (stock develop: 7.8). About 3–5 s per photo. |
| **RAW → Sony stock** | The plain bionz develop. It is cooler and flatter than the camera JPG, which is why looks on RAW used to look wrong. |

### Export (JPEG / TIFF / PNG / originals)

* **JPEG** with quality slider and **4:4:4 full colour resolution** (the camera uses 4:2:2, the old export used 4:2:0).
* **TIFF** (lossless ZIP) for further editing, or **PNG**.
* **Original files only**: copies the untouched ARW (or JPG). Or tick **Also copy the original RAW / JPG** next to the edit.
* Long side: original / 3840 / 2560 / 2048 / 1080 (Lanczos).
* EXIF is kept (JPEG/PNG: full EXIF with Orientation = 1 and the stale thumbnail removed; TIFF: camera data as XMP).
* Exports run 2 at a time with a cancellable progress dialog and an estimated time left. **Files on the card are never changed by editing.**

Libraries: [FluentDialogs.Wpf](https://www.nuget.org/packages/FluentDialogs.Wpf) 2.1.1 (all dialogs, progress, toasts),
[VirtualizingWrapPanel](https://github.com/sbaeumlisberger/VirtualizingWrapPanel), [Magick.NET](https://github.com/dlemstra/Magick.NET) (Apache-2.0, encoding).

Not yet: crop, settings saved between sessions, a 16-bit RAW pipeline (bionz-cli outputs 8-bit), Lumen integration (phase 2).
## Build

```
dotnet publish src -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```
