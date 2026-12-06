namespace SonyMediaManager.Core;

/// <summary>Camera and exposure details of a shot, as read from its EXIF. Every field is optional.</summary>
public sealed record PhotoMetadata
{
    public string? Camera { get; init; }          // "SONY ILCE-6400"
    public string? Lens { get; init; }
    public DateTime? Taken { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string? Aperture { get; init; }        // "f/2.8"
    public string? Shutter { get; init; }         // "1/250 s"
    public int? Iso { get; init; }
    public string? FocalLength { get; init; }     // "35 mm (52 mm equiv.)"
    public string? ExposureBias { get; init; }    // "-0.7 EV"
    public string? ExposureProgram { get; init; }
    public string? Metering { get; init; }
    public string? WhiteBalance { get; init; }
    public string? Flash { get; init; }
    public string? Software { get; init; }
}

public interface IPhotoMetadataReader
{
    /// <summary>Reads EXIF from the shot's camera JPG (or its RAW); null when there is none. Safe to call off the UI thread.</summary>
    PhotoMetadata? Read(MediaItem item);
}
