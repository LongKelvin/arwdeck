using Avalonia.Media;

namespace ArwDeck.Theming;

/// <summary>
/// Toolbar icons on a 24×24 grid with a 2 px round stroke (Lucide-style, ISC licence). They replace the Segoe Fluent Icons
/// glyphs of the WPF app, which only ship with Windows.
/// </summary>
public static class Icons
{
    static Geometry G(string data) => Geometry.Parse(data);

    public static readonly Geometry Edit = G("M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z");
    public static readonly Geometry AutoEdit = G("M15 4V2 M15 16v-2 M8 9h2 M20 9h2 M17.8 11.8L19 13 M15 9h.01 M17.8 6.2L19 5 M3 21l9-9 M12.2 6.2L11 5");
    public static readonly Geometry Batch = G("M12 2l10 5-10 5L2 7z M2 17l10 5 10-5 M2 12l10 5 10-5");
    public static readonly Geometry Duplicates = G("M8 8h12a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H10a2 2 0 0 1-2-2z M4 16a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2");
    public static readonly Geometry Download = G("M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5 M12 15V3");
    public static readonly Geometry Delete = G("M3 6h18 M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6 M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2 M10 11v6 M14 11v6");
    public static readonly Geometry More = G("M12 11a1 1 0 1 0 0 2a1 1 0 1 0 0-2z M19 11a1 1 0 1 0 0 2a1 1 0 1 0 0-2z M5 11a1 1 0 1 0 0 2a1 1 0 1 0 0-2z");
    public static readonly Geometry Info = G("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z M12 16v-4 M12 8h.01");
    public static readonly Geometry Export = G("M4 12v8a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-8 M16 6l-4-4-4 4 M12 2v13");
    public static readonly Geometry Reset = G("M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5");
    public static readonly Geometry CopyLook = G("M20 9h-9a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h9a2 2 0 0 0 2-2v-9a2 2 0 0 0-2-2z M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1");
    public static readonly Geometry Grid = G("M3 3h7v7H3z M14 3h7v7h-7z M14 14h7v7h-7z M3 14h7v7H3z");
    public static readonly Geometry Settings = G("M12 15a3 3 0 1 0 0-6a3 3 0 1 0 0 6z M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06A1.65 1.65 0 0 0 4.6 15a1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06A1.65 1.65 0 0 0 9 4.6a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06A1.65 1.65 0 0 0 19.4 9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z");
    public static readonly Geometry Play = G("M7 4l13 8-13 8z");
    public static readonly Geometry Folder = G("M22 19a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5l2 3h9a2 2 0 0 1 2 2z");
    public static readonly Geometry ChevronLeft = G("M15 18l-6-6 6-6");
    public static readonly Geometry ChevronRight = G("M9 18l6-6-6-6");
    public static readonly Geometry ChevronDown = G("M6 9l6 6 6-6");
    public static readonly Geometry Close = G("M6 6l12 12 M18 6L6 18");
    public static readonly Geometry Check = G("M5 12l5 5 9-10");
    public static readonly Geometry Notice = G("M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20z M12 8v5 M12 16h.01");
    public static readonly Geometry RotateLeft = G("M3 12a9 9 0 1 0 3-6.7L3 8 M3 3v5h5");
    public static readonly Geometry RotateRight = G("M21 12a9 9 0 1 1-3-6.7L21 8 M21 3v5h-5");
    public static readonly Geometry FlipH = G("M8 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h3 M16 3h3a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-3 M12 2v2 M12 8v2 M12 14v2 M12 20v2");
    public static readonly Geometry FlipV = G("M21 8V5a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2v3 M21 16v3a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-3 M2 12h2 M8 12h2 M14 12h2 M20 12h2");
    public static readonly Geometry Crop = G("M6 2v14a2 2 0 0 0 2 2h14 M18 22V8a2 2 0 0 0-2-2H2");
    public static readonly Geometry Undo = G("M9 14L4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 0 11H11");
    public static readonly Geometry Redo = G("M15 14l5-5-5-5 M20 9H9.5a5.5 5.5 0 0 0 0 11H13");
    public static readonly Geometry ZoomOut = G("M11 3a8 8 0 1 0 0 16 8 8 0 0 0 0-16z M21 21l-4.35-4.35 M8 11h6");
    public static readonly Geometry ZoomIn = G("M11 3a8 8 0 1 0 0 16 8 8 0 0 0 0-16z M21 21l-4.35-4.35 M11 8v6 M8 11h6");
    public static readonly Geometry Fit = G("M8 3H5a2 2 0 0 0-2 2v3 M21 8V5a2 2 0 0 0-2-2h-3 M3 16v3a2 2 0 0 0 2 2h3 M16 21h3a2 2 0 0 0 2-2v-3");
    public static readonly Geometry Sun = G("M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8z M12 2v2 M12 20v2 M4.93 4.93l1.41 1.41 M17.66 17.66l1.41 1.41 M2 12h2 M20 12h2 M6.34 17.66l-1.41 1.41 M19.07 4.93l-1.41 1.41");
}
