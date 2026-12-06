using System.Windows.Media;

namespace SonyMediaManager.Themes;

/// <summary>
/// Line icons for the edit panel, drawn on a 24×24 grid with a 2 px round stroke (Lucide-style; Lucide is ISC licensed).
/// Geometries are frozen so every slider row can share them.
/// </summary>
public static class EditIcons
{
    static Geometry G(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }

    /// <summary>Sun: overall brightness.</summary>
    public static readonly Geometry Exposure = G("M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8z M12 2v2 M12 20v2 M4.93 4.93l1.41 1.41 M17.66 17.66l1.41 1.41 M2 12h2 M20 12h2 M6.34 17.66l-1.41 1.41 M19.07 4.93l-1.41 1.41");
    /// <summary>Half-filled circle.</summary>
    public static readonly Geometry Contrast = G("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z M12 18a6 6 0 0 0 0-12z");
    /// <summary>Rising sun over the horizon.</summary>
    public static readonly Geometry Highlights = G("M12 2v8 M4.93 10.93l1.41 1.41 M2 18h2 M20 18h2 M19.07 10.93l-1.41 1.41 M22 22H2 M8 6l4-4l4 4 M16 18a4 4 0 0 0-8 0");
    /// <summary>Moon.</summary>
    public static readonly Geometry Shadows = G("M12 3a6 6 0 0 0 9 9a9 9 0 1 1-9-9z");
    /// <summary>Empty circle (paper white).</summary>
    public static readonly Geometry Whites = G("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18z");
    /// <summary>Circle with a solid core (ink black).</summary>
    public static readonly Geometry Blacks = G("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18z M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8z M12 10a2 2 0 1 0 0 4a2 2 0 1 0 0-4z");
    /// <summary>Thermometer.</summary>
    public static readonly Geometry Temperature = G("M14 4v10.54a4 4 0 1 1-4 0V4a2 2 0 0 1 4 0z");
    /// <summary>Droplet.</summary>
    public static readonly Geometry Tint = G("M12 22a7 7 0 0 0 7-7c0-2-1-3.9-3-5.5s-3.5-4-4-6.5c-.5 2.5-2 4.9-4 6.5C6 11.1 5 13 5 15a7 7 0 0 0 7 7z");
    /// <summary>Four-point sparkle.</summary>
    public static readonly Geometry Vibrance = G("M12 3l1.9 5.8L20 11l-6.1 2.2L12 19l-1.9-5.8L4 11l6.1-2.2z M19 3v4 M17 5h4");
    /// <summary>Three overlapping circles (RGB).</summary>
    public static readonly Geometry Saturation = G("M9 3.5a5 5 0 1 0 0 10a5 5 0 1 0 0-10z M15 3.5a5 5 0 1 0 0 10a5 5 0 1 0 0-10z M12 9.5a5 5 0 1 0 0 10a5 5 0 1 0 0-10z");
    /// <summary>Two blending circles: how much of the look is mixed in.</summary>
    public static readonly Geometry Strength = G("M9.5 4a6 6 0 1 0 0 12a6 6 0 1 0 0-12z M14.5 8a6 6 0 1 0 0 12a6 6 0 1 0 0-12z");

    // Section headers
    /// <summary>Camera body: which file the photo is developed from.</summary>
    public static readonly Geometry Source = G("M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3z M12 10a3 3 0 1 0 0 6a3 3 0 1 0 0-6z");
    /// <summary>Film frame.</summary>
    public static readonly Geometry Look = G("M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M7 3v18 M17 3v18 M3 7.5h4 M3 12h4 M3 16.5h4 M17 7.5h4 M17 12h4 M17 16.5h4");
    /// <summary>Palette.</summary>
    public static readonly Geometry Colour = G("M12 2a10 10 0 0 0 0 20c1.1 0 2-.9 2-2c0-.5-.2-1-.5-1.3c-.3-.4-.5-.8-.5-1.3c0-1.1.9-2 2-2h2.3A5.5 5.5 0 0 0 22 10c0-4.4-4.5-8-10-8z M7.5 11a1 1 0 1 0 0 .01z M10.5 7a1 1 0 1 0 0 .01z M15.5 7.5a1 1 0 1 0 0 .01z");
}
