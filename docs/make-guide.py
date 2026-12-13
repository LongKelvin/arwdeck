# Builds the user guide from one source, so the PDF, the Word file and the web page never drift apart:
#   docs/Arw-Deck-User-Guide.docx   (export to PDF: see docs/make-guide.ps1 or Word -> Save as PDF)
#   docs/USER_GUIDE.md              (readable on GitHub, same text and screenshots)
# Screenshots live in docs/guide/. Run:  py -3 docs/make-guide.py   (needs python-docx and Pillow)
import os
from docx import Document
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Inches, Pt, RGBColor
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
VERSION = "1.3.1"
ACCENT = RGBColor(0xB5, 0x6A, 0x1F)

# ----------------------------------------------------------------------------- content
# Block types: h1/h2/h3, p, bullets, steps, table (rows, header), img (file, caption), note, tip, warn, pagebreak
B = []
def h1(t): B.append(("h1", t))
def h2(t): B.append(("h2", t))
def h3(t): B.append(("h3", t))
def p(t): B.append(("p", t))
def bullets(*i): B.append(("bullets", i))
def steps(*i): B.append(("steps", i))
def table(rows, header=None): B.append(("table", rows, header))
def img(f, cap, w=None): B.append(("img", f, cap, w))
def note(t): B.append(("note", "Note", t))
def tip(t): B.append(("note", "Tip", t))
def warn(t): B.append(("note", "Careful", t))
def pagebreak(): B.append(("pagebreak",))

# ---- 1
h1("1. Welcome to Arw Deck")
p("Arw Deck is a free Windows app for the photos and videos on a Sony Alpha camera's memory card. You plug in the camera "
  "(or put the card in a reader) and get a fast gallery grouped by shooting day. From there you can look at your shots, "
  "give them a film look, adjust light and colour, export them, copy them to your PC, and clear space on the card without "
  "upsetting the camera.")
img("01-main-window.png", "The Arw Deck main window: sidebar on the left, the gallery in the middle, the action toolbar on top.")
h3("What it does")
bullets(
    "Gallery: photos and videos grouped by day, with thumbnails that appear instantly and sharpen in the background.",
    "Safe delete: removes files the way the camera expects, so you never get “?” or error tiles in the camera's playback.",
    "Edit: 148 built-in looks (film stocks, picture styles, community recipes), light and colour sliders, crop, rotate and flip. "
    "Works on the camera JPG or on the RAW (Sony ARW).",
    "Batch look and export: apply one look to many photos, export to JPEG, TIFF or PNG with the EXIF kept.",
    "On-device AI: Topics (Winter, People, Night, Food…), Find duplicates (bursts and retakes) and Auto edit (a starting point per photo).",
    "Copy to PC: copy the original files, with a progress bar, skipping files already there.")
h3("Good to know")
bullets(
    "Everything runs on your PC. No account, no cloud. The on-device AI never uploads a photo.",
    "Editing never changes a file on the card. Your edits are saved separately and come back when you reopen the photo.",
    "Arw Deck is a personal, independent project made for the author's own Sony a6400. It is not affiliated with or endorsed "
    "by Sony. It is free and not for sale.")

# ---- 2
h1("2. Quick start")
p("If you only read one page, read this one.")
steps(
    "Install Arw Deck (section 3).",
    "On the camera choose MENU → Setup → USB Connection → Mass Storage, then plug the camera into the PC. "
    "Or put the SD card in a card reader.",
    "Start Arw Deck. The card opens by itself. If it does not, use File → Detect SD card or camera (USB).",
    "Click a photo to select it. Double-click (or press Enter) to look at it full size. Use ← and → to move through the photos.",
    "Press E to edit the selected photos: pick a look, tweak the sliders, then Export.",
    "To clear space, select what you do not want and press Delete. Arw Deck updates the camera's own database for you.",
    "Before unplugging, click Eject card in the sidebar.")

# ---- 3
h1("3. Install")
h2("3.1 What you need")
bullets(
    "Windows 10 (version 1809 or later) or Windows 11, 64-bit; or Linux x64; or macOS on Apple Silicon (experimental).",
    "A Sony Alpha camera card for browsing and safe delete (see section 4). Editing works with any JPG or HEIF photo from any folder.",
    "Extra 168 MB of disk space if you add the optional on-device AI model.")
h2("3.2 Step by step")
steps(
    "Open github.com/LongKelvin/arwdeck/releases and download the installer.",
    "Choose arwdeck-setup-<version>-standalone.exe if you want everything included. Choose the smaller "
    "arwdeck-setup-<version>.exe if you already have the .NET 10 Desktop Runtime (x64).",
    "Run the installer and follow the pages. Keep “Download the on-device AI model” ticked if you want Topics, "
    "Find duplicates and Auto edit (168 MB, checked after download). You can add it later by running setup again.",
    "Start Arw Deck from the Start menu or the desktop shortcut.")
h2("3.3 Linux and macOS")
bullets(
    "Linux (x64) is supported. Download arwdeck-<version>-linux-x64.tar.gz, unpack it and run ./arwdeck/install.sh. "
    "Arw Deck appears in your applications menu. Run ./install.sh --remove to uninstall.",
    "macOS (Apple Silicon) is experimental. Download ArwDeck-<version>-osx-arm64.zip, unzip it, and right-click Arw Deck.app → Open the first time, because the app is not signed.",
    "The on-device AI model is downloaded the first time you ask for it (or run download-ai-model.sh from the package).")
note("Differences from Windows: on Linux and macOS, RAW files use the preview embedded in the ARW (full RAW development needs the Windows-only bionz-cli), video clips open in your system player, and Delete removes files outright instead of using the Trash. If your card is not found, open it with File → Open folder (Ctrl+O). See docs/linux-setup.md for building from source.")
h2("3.4 Updating and uninstalling")
bullets(
    "To update, run the newer installer over the old one. Your settings, saved edits and own looks are kept.",
    "Help → Check for updates asks GitHub for the latest release. It only does this when you choose it; the app never checks by itself.",
    "Uninstall from Windows Settings → Apps. Your own looks in %LOCALAPPDATA%\\ArwDeck\\luts are kept.")

# ---- 4
h1("4. Connect your camera or card")
h2("4.1 Which cameras work")
p("Card browsing and safe delete rely on the Sony Alpha card layout: DCIM\\…MSDCF for photos, PRIVATE\\M4ROOT for clips, and "
  "the camera's own index files. That covers cameras such as the a6000, a6100, a6300, a6400, a6700, ZV-E10, ZV-E10 II, a7 III, "
  "a7 IV and a7 V. Other Sony lines with the same folders should work too, but Arw Deck has only been tested with an a6400, "
  "so try a card you have backed up first.")
p("Editing and looks work with any JPG or HEIF file; open any folder as a plain gallery. RAW editing is for Sony ARW only "
  "(no CR3, NEF and so on).")
h2("4.2 Connect with a cable")
steps(
    "On the camera press MENU → Setup → USB Connection and choose Mass Storage.",
    "Connect the camera to the PC with the USB cable and switch the camera on.",
    "Start Arw Deck. It finds the camera and opens the card.")
warn("MTP / Auto mode and Wi-Fi cannot delete files or keep the camera's database in sync. Use Mass Storage, or a card reader, "
     "whenever you want to delete.")
h2("4.3 Connect with a card reader")
steps("Take the SD card out of the camera and put it in a card reader.",
      "Start Arw Deck. The card opens by itself.")
h2("4.4 Open a folder instead")
p("To work on a copy of a card, or any folder of photos, choose File → Open folder… (Ctrl+O). Arw Deck also looks inside "
  "subfolders, so a tree of photo folders shows up as one gallery. Folders you open are kept in "
  "File → Open recent and in the card dropdown under Recent folders. In a plain folder Arw Deck does not touch any camera "
  "database; deleted files go to the Recycle Bin.")
img("03-menu-file.png", "The File menu.", 2.9)
img("07-card-menu.png", "The card dropdown at the top: pick a camera or card, open a folder, jump to a recent folder, or detect again.", 2.4)
h2("4.5 Eject before you unplug")
p("Click Eject card in the sidebar (or File → Eject card). When the card disappears from the list you can unplug the camera "
  "or remove the card. The button is greyed out for a plain folder.")

# ---- 5
h1("5. A tour of the main window")
img("01-main-window.png", "The main window.")
h2("5.1 Title bar")
table([
    ("Menu", "File, Edit, View and Help (section 6)."),
    ("Card dropdown", "Shows what is open (a card or a folder) and lets you switch, open a folder, or detect a card again."),
    ("All / Photos / Videos", "Filter the gallery by type."),
    ("Sun / moon button", "Switch between light and dark."),
    ("Gear button", "Open Settings (section 14)."),
], ("Item", "What it does"))
h2("5.2 Sidebar")
bullets(
    "Library → Everything: all photos and videos on the card or in the folder, with the total.",
    "Topics: tags from the on-device AI (Winter, People, Night…). Click “Find topics” to create them, then click a chip to filter. "
    "See section 12.",
    "Shooting days: every day with shots, grouped by month, with a count. Click a day to show just that day.",
    "Card box at the bottom: used and total space of the card, and the Eject card button.")
img("17-topics.png", "After “Find topics” the sidebar lists the topics found, each with a count.")
h2("5.3 Toolbar")
table([
    ("Edit", "Open the editor for the selected photos (E)."),
    ("Auto edit", "Open the editor with exposure, tone, white balance and a look already set by the AI, ready to review."),
    ("Batch look", "Apply one look to all selected photos, then export (B)."),
    ("Duplicates", "Find near-duplicate shots and review them."),
    ("Copy to PC", "Copy the selected original files to a folder on the PC."),
    ("Delete", "Safely delete the selected files (Del). Shown in red."),
    ("More (…)", "Select all, Select none, Refresh, Delete everything on the card, About."),
], ("Button", "What it does"))
note("Buttons are greyed out when they cannot be used, for example Edit and Delete while nothing is selected.")
img("08-more-menu.png", "The More (…) menu at the right end of the toolbar.", 2.8)
h2("5.4 The gallery")
bullets(
    "Each tile shows a thumbnail, a JPG / ARW / video badge, the file name, the time, the date and the file size.",
    "Click to select one. Ctrl+click adds or removes a tile; Shift+click selects a range; Ctrl+A selects everything.",
    "Selected tiles get an orange outline and a tick. The heading above the grid says how many are selected and their total size.",
    "Double-click a tile, or select it and press Enter, to open the full-size preview.",
    "Right-click for the full action menu (below).")
h3("The right-click menu")
table([
    ("Open (Enter)", "Preview the selected file."),
    ("Edit / Batch look", "Open the editor for the selection."),
    ("Quick export with look", "Pick a look from the list and export straight away, no editing window."),
    ("Auto edit / Find duplicates", "On-device AI actions for the selection."),
    ("Copy to PC…", "Copy the originals to a folder."),
    ("Show in File Explorer / Copy file path", "Find the file on disk, or copy its path."),
    ("Select all / photos / videos / same day", "Change the selection quickly."),
    ("Delete… (Del)", "Safe delete."),
])
h2("5.5 Status bar")
p("The left side shows the number of photos and videos and a reminder of the main shortcuts. The Size slider on the right "
  "changes the thumbnail size; Ctrl +, Ctrl − and Ctrl 0 do the same from the keyboard.")
h2("5.6 Light and dark")
p("Use the sun / moon button, View → Switch light / dark, or choose System, Light or Dark in Settings. The setting applies to every window.")
img("02-light-theme.png", "The light theme.")

# ---- 6
h1("6. The menus")
h2("6.1 File")
table([
    ("Open folder… (Ctrl+O)", "Open a card copy or any folder as a gallery."),
    ("Open recent", "Folders opened before, most recent first. “Clear recent folders” empties the list."),
    ("Detect SD card or camera (USB)", "Look for a camera in Mass Storage mode or a card reader now."),
    ("Refresh (F5)", "Read the card or folder again."),
    ("Copy selected to PC…", "Copy the original files of the selection."),
    ("Show in File Explorer", "Show the selected file in Explorer."),
    ("Eject card", "Safely eject the card before you unplug it."),
    ("Preferences… (Ctrl+,)", "Open Settings."),
    ("Quit (Ctrl+Q)", "Close Arw Deck."),
], ("Item", "What it does"))
h2("6.2 Edit")
img("04-menu-edit.png", "The Edit menu.", 2.3)
table([
    ("Edit… (E)", "Edit each selected photo; edits are saved per photo."),
    ("Batch look / LUT… (B)", "One look on all selected photos, then export."),
    ("Auto edit…", "Exposure, tone, white balance and a look chosen for the scene, already set and still editable."),
    ("Apply look and export", "Pick a look from the list and export the selection straight away."),
    ("Crop, Rotate left / right, Flip horizontal / vertical",
     "Open the editor with that tool started on the first selected photo."),
    ("Find duplicates… / Find topics", "On-device AI (section 12)."),
    ("Select all / none / all photos / all videos / same day", "Change the selection."),
    ("Copy file path", "Copy the selected files' paths."),
    ("Delete… (Del)", "Safe delete (section 11)."),
    ("Delete everything on the card…", "Remove every photo and video shown, after a confirmation."),
], ("Item", "What it does"))
h2("6.3 View")
img("05-menu-view.png", "The View menu.", 2.3)
table([
    ("Zoom in / Zoom out / Actual size (Ctrl +, Ctrl −, Ctrl 0)", "Thumbnail size."),
    ("Everything / Photos only / Videos only", "Filter the gallery."),
    ("Switch light / dark", "Change the theme."),
], ("Item", "What it does"))
h2("6.4 Help")
img("06-menu-help.png", "The Help menu.", 2.9)
table([
    ("User guide (PDF) (F1)", "Open this guide."),
    ("Release notes / Report an issue", "Open the GitHub pages in your browser."),
    ("Check for updates…", "Ask GitHub for the latest release and offer the download page. Only when you choose it."),
    ("About Arw Deck", "Version, edition, build information and credits."),
], ("Item", "What it does"))

# ---- 7
h1("7. Look at photos and videos")
steps(
    "Double-click a tile (or select it and press Enter). The preview opens in its own window.",
    "Use ← and → (or the arrow buttons) to move to the previous or next file. The title shows “9 of 29”.",
    "For a video press Space to play and pause.",
    "Click Info (or press I) for details; click Edit (or press E) for quick editing in the same window.",
    "Press Esc to close.")
img("09-preview.png", "The preview window. The bar at the bottom shows the file's type, date, size and name, and has Info, Edit, previous / next and Delete.")
h2("7.1 The Info tab")
p("Info lists the file and the shot: file name, type, date taken and dimensions, then camera, lens, focal length, aperture, shutter "
  "speed, ISO, exposure compensation, metering, white balance and flash, and finally file size and folder.")
img("10-preview-info.png", "The Info tab of the preview.")
h2("7.2 Quick edit")
p("The Edit tab in the preview is the same editor as in section 8, handy for fixing one photo without leaving the preview.")
img("09b-preview-quick-edit.png", "Quick edit inside the preview.")
tip("Press and hold the backslash key (\\) in any editor to see the original while you hold it. Release to see your edit again.")

# ---- 8
h1("8. Edit a photo, step by step")
p("The editor works on one photo at a time but can hold a whole selection: the strip of thumbnails along the bottom lets you "
  "jump between them, and each photo keeps its own settings.")
h2("8.1 Open the editor")
steps(
    "Select one or more photos in the gallery.",
    "Press E, click Edit in the toolbar, or choose Edit → Edit….",
    "The editor opens with the photo in the middle and the controls on the right.")
img("11-editor.png", "The editor: tools on the left, the photo in the middle, looks and sliders on the right, a strip of thumbnails at the bottom.")
h2("8.2 Choose the source")
p("At the top right, Source tells the editor what to start from:")
table([
    ("Camera JPG", "The JPG the camera made. The looks were designed on it, so this is the usual choice."),
    ("RAW matched", "The ARW is developed and colour-matched to the camera JPG, so it looks like the camera's picture but with RAW's headroom."),
    ("RAW stock", "The ARW developed with plain defaults, without matching the camera's processing."),
], ("Option", "Meaning"))
note("RAW options appear only when an ARW with the same name is on the card. For JPG-only shots the editor says “JPG only: no RAW for this shot.” RAW is developed with the optional bionz-cli tool.")
h2("8.3 Pick a look")
steps(
    "Under Look, open the group list and choose which looks to show. Your own groups come first, then the 19 default looks, then the brands: film stocks, Sony / Canon / Nikon picture styles, Sony community recipes and S-Log to Rec.709.",
    "Click a thumbnail. Each thumbnail previews the look on your photo. Choose None to remove the look.",
    "Drag the Strength slider to blend the look with the original, from 0 to 100%.")
h2("8.4 Adjust light and colour")
p("Scroll the right-hand panel down to the sliders.")
img("12-editor-sliders.png", "The Light and Colour sliders.")
table([
    ("Exposure", "Overall brightness."),
    ("Contrast", "Difference between light and dark."),
    ("Highlights / Shadows", "Recover bright or dark areas."),
    ("Whites / Blacks", "Set the brightest and darkest points."),
    ("Temperature / Tint", "Warm or cool the picture; shift towards green or magenta."),
    ("Vibrance / Saturation", "Colour strength: vibrance protects colours that are already strong."),
], ("Slider", "Effect"))
tip("Double-click a slider's name to put that slider back to its default. Click Auto next to Light to let the AI set exposure, tone and white balance (section 10).")
h2("8.5 Crop, rotate and flip")
p("The tools on the left edge: rotate left, rotate right, flip horizontally, flip vertically and crop; below them, undo and redo.")
steps(
    "Click Crop (or press C). A frame with a grid appears on the photo.",
    "Drag the frame or its handles. “Whole picture” resets it.",
    "Click Apply (or press Enter) to keep the crop, or Cancel to leave it.")
img("13-crop.png", "Cropping with the grid frame and the Drag / Whole picture / Cancel / Apply bar.")
h2("8.6 Zoom and compare")
bullets(
    "Use the bar at the bottom of the photo: zoom out, Fit, zoom in, full view. From the keyboard: + and − zoom, 0 fits.",
    "Hold \\ (backslash), or hold the “Hold \\ to compare” button, to see the original; release to return to your edit.")
h2("8.7 Undo and reset")
p("Ctrl+Z undoes and Ctrl+Y (or Ctrl+Shift+Z) redoes. Reset at the bottom right puts the current photo back as it was. "
  "Edits are saved automatically per photo, so they are there when you open it again.")
h2("8.8 Several photos at once")
p("When more than one photo is open, the buttons at the bottom of the panel change:")
table([
    ("Export all N photos…", "Export every photo in the strip, each with its own settings."),
    ("This photo", "Export only the photo you are looking at."),
    ("Copy look to all", "Copy the current look and sliders to every photo in the strip."),
], ("Button", "What it does"))
img("16-auto-edit.png", "Two photos open at once: note the second thumbnail in the strip and the Export all / This photo / Copy look to all buttons.")

# ---- 9
h1("9. Batch look: one look for many photos")
steps(
    "Select the photos (Ctrl+click, Shift+click or Ctrl+A).",
    "Press B, click Batch look, or choose Edit → Batch look / LUT…. The window title says how many photos are included.",
    "Pick a look and a strength. The preview shows the current photo; use the arrows to check others.",
    "Optionally adjust the sliders. They are applied to every photo.",
    "Click “Apply to N photos and export…” and choose the export options (section 11).")
img("15-batch.png", "Batch look. The preview shows how the look will turn out on one of the photos.")
tip("For the fastest route, right-click the selection, choose Quick export with look, pick a look, and confirm the export options. No editing window opens.")

# ---- 10
h1("10. Auto edit")
p("Auto edit uses the on-device AI to recognise the scene (portrait, golden hour, night, landscape and so on), sets exposure, tone and "
  "white balance from the photo's histogram, and picks a default look to match. It is a starting point: every value stays editable.")
steps(
    "Select one or more photos.",
    "Click Auto edit in the toolbar (or Edit → Auto edit…). The editor opens with the values already set.",
    "Review each photo with the thumbnails at the bottom. The line under Light says what was detected, for example “Auto: Night (67%) · look Sony Night Scene”.",
    "Change anything you like, then export.")
note("To auto edit a single photo you are already editing, click Auto next to Light in the editor.")
note("Auto edit, Topics and Find duplicates need the on-device AI model, which setup can download for you (section 3).")

# ---- 11
h1("11. Export, copy and delete")
h2("11.1 Export")
steps(
    "In the editor (or Batch look) click Export photo… / Export all N photos….",
    "Choose the options below, then click OK.",
    "Arw Deck exports several photos in parallel and shows a progress dialog. When it finishes, a message offers to open the folder.")
img("14-export.png", "The export options.", 3.4)
table([
    ("Format", "JPEG, TIFF or PNG."),
    ("JPEG quality", "70–100; 95 is a good default."),
    ("Full colour resolution (4:4:4)", "Keeps sharper reds and blues than the camera's own 4:2:2 JPEG."),
    ("Long side", "Original size, or shrink so the long edge is a set number of pixels."),
    ("Also copy the original RAW / camera JPG", "Copy the untouched originals next to the exports."),
    ("Folder", "Where to save. Browse… to change it. The default comes from Settings."),
], ("Option", "Meaning"))
p("The EXIF information is kept in the exported files. The files on the card are never changed.")
h2("11.2 Copy to PC")
steps(
    "Select the files (or press Ctrl+A for everything).",
    "Click Copy to PC, or File → Copy selected to PC….",
    "Choose the destination folder.",
    "A progress dialog shows each file. When done, a message tells you how many files were copied and how many were already there, with an Open folder button.")
note("Files that already exist in the destination are skipped, so you can run the copy again after a shoot to bring over only the new ones. You can cancel while it runs.")
h2("11.3 Safe delete")
p("When you delete files in Windows Explorer, the camera keeps its own index of what is on the card, and it ends up showing “?” "
  "or error tiles in playback. Arw Deck deletes the files and also updates the camera's indexes: it fixes the movie index "
  "(MEDIAPRO.XML) and resets the photo database when the card has no photos left. The card's metadata is backed up first, to "
  "%LOCALAPPDATA%\\ArwDeck\\metadata-backups.")
steps(
    "Select the files you want to remove.",
    "Press Del, click Delete, or use the right-click menu.",
    "Read the confirmation. It tells you how many files and how much space.",
    "Click Delete to confirm, or Cancel to change your mind.")
img("19-delete.png", "The delete confirmation. On a camera card the message also says that a card has no Recycle Bin.", 3.0)
warn("Memory cards have no Recycle Bin: deletes on a card cannot be undone. In a plain folder on your PC, files go to the Recycle Bin.")
note("If photos remain in the camera's playback after a delete, run MENU → Setup (toolbox) → Recover Image DB once on the camera. Arw Deck shows a banner reminding you when this applies.")
h3("Delete everything")
p("Edit → Delete everything on the card… (or More → Delete everything on the card…) removes every photo and video shown, after "
  "a clear confirmation. In a plain folder it removes every photo and video in that folder.")

# ---- 12
h1("12. On-device AI")
p("Three features use a small AI model (CLIP ViT-B/32) that runs on this PC only, on the graphics card when it can and on the CPU "
  "otherwise. No photo is ever uploaded. Results are cached per photo, so each photo is analysed once.")
h2("12.1 Topics")
steps(
    "Click Find topics in the sidebar (or Edit → Find topics). A progress dialog shows the analysis.",
    "Chips appear under Topics, each with a count: for example Sea & beach, Scenery, Night, City.",
    "Click a chip to show only those photos. Click All to see everything again.")
tip("In Settings, the Topic confidence slider decides how sure the AI must be before it tags a photo. Lower it to see more tags, raise it to see fewer.")
h2("12.2 Find duplicates")
p("Groups bursts and retakes, marks the best shot in each group (sharpness first, then exposure, then a quality tie-break) and marks "
  "the rest for deletion. You review every group before anything is removed.")
steps(
    "Select two or more photos, or select nothing to check everything shown. Click Duplicates.",
    "Wait for the analysis. If nothing is found, a message says there are no near-duplicates.",
    "In the Find duplicates window, each group shows its photos with a score. BEST is the suggested keeper; DELETE marks the ones that would go.",
    "Click a photo to change its mark. “Suggested” puts the AI's marks back for that group, “Keep all” clears them.",
    "At the bottom, “Mark suggestions” and “Clear marks” apply to every group. The count and size of what is marked is shown.",
    "Click “Delete marked…”. The usual safe-delete confirmation appears; only then are files removed.")
img("18-duplicates.png", "Find duplicates: the suggested keeper is marked BEST, the rest DELETE. Click any photo to change its mark.")
h2("12.3 Auto edit")
p("See section 10.")
h2("12.4 Settings for the AI")
p("Settings → On-device AI shows whether the model is ready and whether it runs on the GPU. You can turn the graphics card off "
  "(takes effect after a restart), set the topic confidence, and clear the analysis cache. Clearing the cache only means photos are "
  "analysed again when needed; your saved edits are kept.")

# ---- 13
h1("13. Your own looks (.cube files)")
p("A look is a .cube LUT file. Arw Deck lists its built-in looks and any you add, each group in its own place.")
steps(
    "Open the editor and click Add .cube… above the look list.",
    "Pick one or more .cube files.",
    "Choose a group to put them in, or type a new group name.",
    "Your group appears first in the group list. Click a thumbnail to use the look.")
bullets(
    "Each group is a folder in %LOCALAPPDATA%\\ArwDeck\\luts. A folder of .cube files is one group, so you can also manage them in Explorer.",
    "Settings → Looks has Open my looks folder and Reload looks, and a setting for which group the editor opens on.",
    "Your own looks are kept when you uninstall.")
note("The built-in looks include film emulations by Pat David (HaldCLUT Presets collection, CC BY-SA 4.0), converted to .cube. Film stock names only describe the look and imply no affiliation with their owners.")

# ---- 14
h1("14. Settings")
p("Open Settings with the gear button or Ctrl+, and click Done when finished. Changes apply right away.")
img("20-settings.png", "Settings: the gear button opens it from any window.", 3.8)
table([
    ("Appearance", "System (follows Windows), Light, or Dark. Applies to every window, title bars and dialogs."),
    ("Accent colour", "Pick a colour, or use your Windows accent colour."),
    ("Export defaults", "Format, JPEG quality, full colour resolution, long side, copying originals and the folder. Used by Quick export, the editor and batch looks."),
    ("Looks", "Which group of looks the editor opens on; Open my looks folder; Reload looks."),
    ("On-device AI", "Status of the model, graphics card switch, topic confidence, and Clear analysis."),
    ("Thumbnail cache", "How big the cache is, and Clear cache. Clearing only means thumbnails are rebuilt next time."),
], ("Section", "What it controls"))
img("21-settings-ai.png", "The lower half of Settings: looks, on-device AI and the thumbnail cache.", 3.8)

# ---- 15
h1("15. Keyboard shortcuts")
h3("Main window")
table([
    ("Enter / double-click", "Open the preview"),
    ("E", "Edit"),
    ("B", "Batch look"),
    ("Del", "Delete"),
    ("Ctrl+A", "Select all"),
    ("F5", "Refresh"),
    ("Ctrl+O", "Open folder"),
    ("Ctrl+,", "Settings"),
    ("Ctrl +  /  Ctrl −  /  Ctrl 0", "Thumbnail size"),
    ("F1", "User guide"),
    ("Ctrl+Q", "Quit"),
], ("Key", "Action"))
h3("Preview")
table([
    ("←  /  →", "Previous / next"),
    ("Space", "Play or pause a video"),
    ("E", "Quick edit"),
    ("I", "Info"),
    ("Del", "Delete"),
    ("Esc", "Close"),
], ("Key", "Action"))
h3("Editor")
table([
    ("←  /  →", "Previous / next photo"),
    ("R  /  L", "Rotate right / left"),
    ("H  /  V", "Flip horizontally / vertically"),
    ("C", "Crop (Enter applies)"),
    ("+  /  −  /  0", "Zoom in / out / fit"),
    ("Hold \\", "Compare with the original"),
    ("Ctrl+Z  /  Ctrl+Y", "Undo / redo"),
    ("Ctrl+0", "Reset"),
    ("Esc", "Close"),
], ("Key", "Action"))

# ---- 16
h1("16. Where your data is")
table([
    ("%LOCALAPPDATA%\\ArwDeck", "Settings, thumbnail cache and the analysis database."),
    ("%LOCALAPPDATA%\\ArwDeck\\analysis.db", "Saved edits per photo and the AI analysis cache."),
    ("%LOCALAPPDATA%\\ArwDeck\\luts", "Your own looks. Kept when you uninstall."),
    ("%LOCALAPPDATA%\\ArwDeck\\metadata-backups", "Card metadata saved before every safe delete."),
], ("Folder", "What is in it"))
p("Arw Deck does not change files on the card when you edit. Nothing is sent over the network except the optional update check "
  "and the AI model download at setup.")

# ---- 17
h1("17. Troubleshooting")
table([
    ("The card does not show up.",
     "Check the camera is on and set to MENU → Setup → USB Connection → Mass Storage, then use File → Detect SD card or camera (USB). Try a card reader or another USB port."),
    ("Delete is greyed out or does not remove files from the camera's playback.",
     "You may be in MTP / Auto mode or on Wi-Fi. Switch to Mass Storage, or use a card reader."),
    ("The camera shows “?” tiles or says the image database needs repair.",
     "On the camera run MENU → Setup → Recover Image DB once."),
    ("Topics, Find duplicates or Auto edit are missing or do nothing.",
     "The AI model is not installed. Run the installer again with “Download the on-device AI model” ticked."),
    ("RAW source choices are missing.",
     "There is no ARW with the same name next to the JPG, or RAW development (bionz-cli) is not available."),
    ("An edit looks too strong.",
     "Lower the look's Strength, or click Reset to start again."),
    ("Thumbnails look wrong.",
     "Settings → Thumbnail cache → Clear cache. They are rebuilt on the next view."),
    ("Something else.",
     "Help → Report an issue opens the GitHub page. Please say which camera and Windows version you use."),
], ("Problem", "What to try"))

# ---- 18
h1("18. About Arw Deck")
img("22-about.png", "Help → About Arw Deck.", 2.7)
p("Arw Deck is made by Kelvin (Long Kelvin), github.com/LongKelvin. It is a personal project, source-available under the "
  "Apache License 2.0 with the Commons Clause: free to use, modify and share, including inside companies, but not to sell the "
  "software or to offer it as a paid service. Third-party looks keep their own licence (CC BY-SA 4.0); see the NOTICE file. "
  "Arw Deck is not affiliated with or endorsed by Sony.")

# ----------------------------------------------------------------------------- docx
def shade(cell, hex_):
    tcPr = cell._tc.get_or_add_tcPr()
    s = OxmlElement("w:shd"); s.set(qn("w:val"), "clear"); s.set(qn("w:color"), "auto"); s.set(qn("w:fill"), hex_)
    tcPr.append(s)

def build_docx(path):
    d = Document()
    sec = d.sections[0]
    sec.left_margin = sec.right_margin = Inches(0.9)
    sec.top_margin = sec.bottom_margin = Inches(0.8)
    st = d.styles["Normal"]; st.font.name = "Segoe UI"; st.font.size = Pt(10.5)
    st.paragraph_format.space_after = Pt(6)
    for name, size in (("Heading 1", 18), ("Heading 2", 13.5), ("Heading 3", 11.5)):
        s = d.styles[name]; s.font.name = "Segoe UI Semibold"; s.font.size = Pt(size); s.font.color.rgb = ACCENT
        s.paragraph_format.space_before = Pt(14 if name == "Heading 1" else 10)
        s.paragraph_format.keep_with_next = True

    # cover
    t = d.add_paragraph(); t.alignment = WD_ALIGN_PARAGRAPH.LEFT
    r = t.add_run("Arw Deck"); r.font.size = Pt(34); r.bold = True; r.font.color.rgb = ACCENT
    t = d.add_paragraph(); r = t.add_run("User Guide"); r.font.size = Pt(20)
    d.add_paragraph(f"Version {VERSION} · A free Windows app to view, edit, export and safely clear what is on your Sony camera's memory card. "
                    "Arw Deck is an independent project, not affiliated with or endorsed by Sony.")
    d.add_paragraph("Contents").runs[0].bold = True
    for kind, *rest in B:
        if kind == "h1":
            d.add_paragraph(rest[0], style="List Bullet").paragraph_format.space_after = Pt(0)
    d.add_page_break()

    def paragraph(text, style=None, bold_prefix=None):
        para = d.add_paragraph(style=style)
        if bold_prefix:
            r = para.add_run(bold_prefix + " "); r.bold = True
        para.add_run(text); return para

    for kind, *a in B:
        if kind == "h1":
            d.add_heading(a[0], 1)
        elif kind == "h2":
            d.add_heading(a[0], 2)
        elif kind == "h3":
            d.add_heading(a[0], 3)
        elif kind == "p":
            paragraph(a[0])
        elif kind == "bullets":
            for i in a[0]: d.add_paragraph(i, style="List Bullet")
        elif kind == "steps":
            for n, i in enumerate(a[0], 1):
                para = d.add_paragraph()
                para.paragraph_format.left_indent = Inches(0.3); para.paragraph_format.first_line_indent = Inches(-0.3)
                para.paragraph_format.space_after = Pt(3)
                r = para.add_run(f"{n}.\t"); r.bold = True; r.font.color.rgb = ACCENT
                para.add_run(i)
                para.paragraph_format.tab_stops.add_tab_stop(Inches(0.3))
        elif kind == "table":
            rows, header = a
            t = d.add_table(rows=0, cols=2); t.style = "Table Grid"; t.autofit = False
            if header:
                c = t.add_row().cells
                for cell, txt in zip(c, header):
                    cell.text = ""; run = cell.paragraphs[0].add_run(txt); run.bold = True; shade(cell, "F3E6D6")
            for x, y in rows:
                c = t.add_row().cells
                c[0].text = ""; run = c[0].paragraphs[0].add_run(x); run.bold = True
                c[1].text = y
            for row in t.rows:
                row.cells[0].width = Inches(2.2); row.cells[1].width = Inches(4.5)
                for cell in row.cells:
                    for para in cell.paragraphs:
                        para.paragraph_format.space_after = Pt(2)
            d.add_paragraph().paragraph_format.space_after = Pt(2)
        elif kind == "img":
            f, cap, w = a
            fp = os.path.join(HERE, "guide", f)
            width = w if w else 6.6
            para = d.add_paragraph(); para.alignment = WD_ALIGN_PARAGRAPH.CENTER; para.paragraph_format.keep_with_next = True
            para.paragraph_format.space_after = Pt(2)
            para.add_run().add_picture(fp, width=Inches(width))
            c = d.add_paragraph(); c.alignment = WD_ALIGN_PARAGRAPH.CENTER
            r = c.add_run(cap); r.italic = True; r.font.size = Pt(9); r.font.color.rgb = RGBColor(0x66, 0x66, 0x66)
        elif kind == "note":
            label, text = a
            t = d.add_table(rows=1, cols=1); t.style = "Table Grid"
            cell = t.rows[0].cells[0]; shade(cell, "FBF1E4" if label != "Careful" else "FBE5E0")
            cell.text = ""; para = cell.paragraphs[0]
            r = para.add_run(label + ": "); r.bold = True
            para.add_run(text)
            d.add_paragraph().paragraph_format.space_after = Pt(2)
        elif kind == "pagebreak":
            d.add_page_break()
    d.save(path)

# ----------------------------------------------------------------------------- markdown
def build_md(path):
    out = [f"# Arw Deck User Guide\n\nVersion {VERSION}. A free Windows app to view, edit, export and safely clear what is on your Sony camera's "
           "memory card. Arw Deck is an independent project, not affiliated with or endorsed by Sony.\n",
           "*This page is generated from `docs/make-guide.py`, together with the PDF and Word versions of the guide.*\n",
           "## Contents\n"]
    anchors = []
    for kind, *a in B:
        if kind == "h1":
            title = a[0]
            slug = "".join(ch for ch in title.lower() if ch.isalnum() or ch in " -").replace(" ", "-")
            out.append(f"- [{title}](#{slug})")
    out.append("")
    for kind, *a in B:
        if kind == "h1": out.append(f"\n## {a[0]}\n")
        elif kind == "h2": out.append(f"\n### {a[0]}\n")
        elif kind == "h3": out.append(f"\n#### {a[0]}\n")
        elif kind == "p": out.append(a[0] + "\n")
        elif kind == "bullets": out += [f"- {i}" for i in a[0]] + [""]
        elif kind == "steps": out += [f"{n}. {i}" for n, i in enumerate(a[0], 1)] + [""]
        elif kind == "table":
            rows, header = a
            hdr = header or ("", "")
            out.append(f"| {hdr[0]} | {hdr[1]} |"); out.append("|---|---|")
            for x, y in rows: out.append(f"| **{x.replace('|', '/')}** | {y.replace('|', '/')} |")
            out.append("")
        elif kind == "img":
            f, cap, w = a
            with Image.open(os.path.join(HERE, "guide", f)) as im:
                px = im.width
            width = min(px, 900) if not w else int(w * 140)
            out.append(f'<p align="center"><img src="guide/{f}" width="{width}" alt="{cap}"><br><sub><i>{cap}</i></sub></p>\n')
        elif kind == "note":
            label, text = a
            icon = {"Note": "NOTE", "Tip": "TIP", "Careful": "WARNING"}[label]
            out.append(f"> [!{icon}]\n> {text}\n")
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        fh.write("\n".join(out))

if __name__ == "__main__":
    build_docx(os.path.join(HERE, "Arw-Deck-User-Guide.docx"))
    build_md(os.path.join(HERE, "USER_GUIDE.md"))
    print("built")
