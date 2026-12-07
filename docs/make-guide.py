# Builds docs/Arw-Deck-User-Guide.docx. Export to PDF with:
#   soffice --headless --convert-to pdf --outdir docs docs/Arw-Deck-User-Guide.docx
import os
from docx import Document
from docx.shared import Pt, RGBColor

HERE = os.path.dirname(os.path.abspath(__file__))
d = Document()
st = d.styles["Normal"]; st.font.name = "Segoe UI"; st.font.size = Pt(10.5)

def h(t, lvl=1): d.add_heading(t, lvl)
def p(t): d.add_paragraph(t)
def bullets(*items):
    for i in items: d.add_paragraph(i, style="List Bullet")
def steps(*items):
    for i in items: d.add_paragraph(i, style="List Number")
def table(rows):
    t = d.add_table(rows=0, cols=2); t.style = "Light Grid Accent 1"
    for a, b in rows:
        c = t.add_row().cells; c[0].text = a; c[1].text = b

title = d.add_heading("Arw Deck — User Guide", 0)
p("Version 1.2 · A free Windows app to view, delete, edit and export what is on your Sony camera's memory card. "
  "Arw Deck is an independent project, not affiliated with or endorsed by Sony.")

h("1. Install")
steps("Download the installer from github.com/LongKelvin/arwdeck/releases.",
      "Choose arwdeck-setup-<version>-standalone.exe (everything included) or the smaller arwdeck-setup-<version>.exe "
      "(needs the .NET 10 Desktop Runtime, x64).",
      "Run setup. Keep “Download the on-device AI model” ticked if you want Topics, Find duplicates and Auto edit "
      "(168 MB, downloaded from huggingface.co and checked). You can add it later by running setup again.")

h("2. Connect your camera or card")
bullets("Camera: MENU → Setup → USB Connection → Mass Storage, then plug in the USB cable.",
        "Card reader: insert the SD card.",
        "The card opens by itself. If it doesn't, use File → Detect SD card or camera (USB).",
        "MTP / Auto mode and Wi-Fi can't delete files or keep the camera's database in sync; use Mass Storage.")
p("To open a copy of a card or any folder of photos: File → Open folder… (Ctrl+O). "
  "Folders you open are kept in File → Open recent and in the card dropdown under Recent folders.")

h("3. The main window")
bullets("Title bar: the menu (File, Edit, View, Help), the card dropdown, the All / Photos / Videos filter, "
        "the light/dark switch and Settings.",
        "Sidebar: Everything, Topics (on-device AI) and Shooting days grouped by month.",
        "Toolbar: Edit, Auto edit, Batch look, Duplicates, Copy to PC, Delete and More (…).",
        "Gallery: click to select, Ctrl/Shift+click for more, double-click or Enter to open the preview, right-click for all actions.",
        "Status bar: counts and the thumbnail Size slider.")

h("4. Menus")
h("File", 2)
table([("Open folder… (Ctrl+O)", "Open a card copy or any folder as a gallery."),
       ("Open recent", "Folders opened before, most recent first. Clear recent folders empties the list."),
       ("Detect SD card or camera (USB)", "Look for a camera in Mass Storage mode or a card reader now."),
       ("Refresh (F5)", "Read the card or folder again."),
       ("Copy selected to PC…", "Copy the original files to a folder on the PC."),
       ("Show in File Explorer", "Show the selected file in Explorer."),
       ("Eject card", "Safely eject the card before unplugging."),
       ("Preferences… (Ctrl+,)", "Theme, accent colour, default look group, cache, on-device AI."),
       ("Quit (Ctrl+Q)", "Close Arw Deck.")])
h("Edit", 2)
table([("Edit… (E)", "Edit each selected photo; edits are saved per photo."),
       ("Batch look / LUT… (B)", "One look on all selected photos, then export."),
       ("Auto edit…", "Exposure, tone, white balance and a look for the scene, already set and editable."),
       ("Apply look and export", "Pick a look and export the selection straight away."),
       ("Crop, Rotate left/right, Flip horizontal/vertical", "Open the editor with that tool started on the first selected photo."),
       ("Find duplicates… / Find topics", "On-device AI (see section 7)."),
       ("Select all / none / photos / videos / same day", "Change the selection."),
       ("Copy file path", "Copy the selected files' paths."),
       ("Delete… (Del) / Delete everything on the card…", "Safe delete (see section 6).")])
h("View", 2)
table([("Zoom in / out / Actual size (Ctrl +, Ctrl −, Ctrl 0)", "Thumbnail size."),
       ("Everything / Photos only / Videos only", "Filter the gallery."),
       ("Switch light / dark", "Change the theme.")])
h("Help", 2)
table([("User guide (F1)", "This document."),
       ("Release notes / Report an issue", "Open the GitHub pages."),
       ("Check for updates…", "Asks GitHub for the latest release and offers the download page. Only when you choose it."),
       ("About Arw Deck", "Version, build number and author.")])

h("5. Edit and export")
steps("Select photos and press E (or Edit → Edit…).",
      "Choose a look from the groups on the right (your own groups first, then defaults and brands), set its strength.",
      "Adjust light and colour with the sliders, or press Auto.",
      "Crop, rotate, flip and zoom from the toolbar; undo with Ctrl+Z.",
      "Choose the source (camera JPG or RAW) and export to JPEG, TIFF or PNG. Files on the card are never changed.")
p("Your own looks: add .cube files in the editor (Add .cube) into a group you name. "
  "Settings decides which group the editor opens on.")

h("6. Safe delete")
p("Deleting in Explorer leaves “?” entries in the camera's playback. Arw Deck also updates the camera's movie index "
  "and resets the photo database when it is empty; the card's metadata is backed up first. "
  "If photos remain after a delete, run MENU → Setup → Recover Image DB once on the camera. "
  "Memory cards have no Recycle Bin: deletes on a card can't be undone.")

h("7. On-device AI")
bullets("Runs on this PC only (on the graphics card when possible). Nothing is uploaded.",
        "Find topics: tags photos by season and subject (Night, City, Food…); click a chip in the sidebar to filter.",
        "Find duplicates: groups bursts and retakes, marks the best shot; you review every group before anything is deleted.",
        "Auto edit: sets exposure, tone and white balance and picks a look for the scene.",
        "Settings → On-device AI: where the model runs, GPU switch, topic confidence, clear the analysis cache.")

h("8. Keyboard shortcuts")
table([("Enter / double-click", "Open preview"), ("E", "Edit"), ("B", "Batch look"), ("Del", "Delete"),
       ("Ctrl+A", "Select all"), ("F5", "Refresh"), ("Ctrl+O", "Open folder"), ("Ctrl+,", "Preferences"),
       ("Ctrl + / − / 0", "Thumbnail size"), ("F1", "User guide"), ("Ctrl+Q", "Quit")])

h("9. Supported cameras")
p("Card browsing and safe delete need the Sony Alpha card layout (for example a6000–a6700, ZV-E10, a7 III/IV/V; "
  "tested on the a6400). Editing and looks work with any JPG or HEIF photo; RAW editing is for Sony ARW only.")

h("10. Where your data is")
p("Settings, thumbnails, saved edits and backups are in %LOCALAPPDATA%\\ArwDeck. "
  "Your own looks are in %LOCALAPPDATA%\\ArwDeck\\luts and are kept when you uninstall.")

p("Author: Long Kelvin · github.com/LongKelvin · Apache License 2.0 with the Commons Clause.")
d.save(os.path.join(HERE, "Arw-Deck-User-Guide.docx"))
