
namespace SonyMediaManager.Core;

public static class SourceModes
{
    /// <summary>Resolves Auto / impossible choices to what will really be used for this shot.</summary>
    public static SourceMode Effective(MediaItem item, SourceMode wanted)
    {
        bool raw = item.HasRaw, jpg = item.HasJpeg;
        return wanted switch
        {
            SourceMode.CameraJpeg or SourceMode.Auto when jpg => SourceMode.CameraJpeg,
            SourceMode.RawMatched when raw && jpg => SourceMode.RawMatched,
            SourceMode.RawStock or SourceMode.RawMatched when raw => SourceMode.RawStock,
            _ => jpg ? SourceMode.CameraJpeg : SourceMode.RawStock,
        };
    }

    public static bool IsRaw(SourceMode effective) => effective is SourceMode.RawMatched or SourceMode.RawStock;

    public static string Describe(SourceMode m) => m switch
    {
        SourceMode.Auto => "Auto (camera JPG when available)",
        SourceMode.CameraJpeg => "Camera JPG",
        SourceMode.RawMatched => "RAW → matched to camera colours (best for looks)",
        SourceMode.RawStock => "RAW → Sony stock develop (no matching)",
        _ => m.ToString(),
    };

    public static string ShortName(SourceMode m) => m switch
    {
        SourceMode.RawMatched => "RAW (matched)",
        SourceMode.RawStock => "RAW (stock)",
        _ => "JPG",
    };
}
