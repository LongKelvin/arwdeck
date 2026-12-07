using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArwDeck.ViewModels;

public sealed record Choice<T>(T Value, string Label);

/// <summary>Edits an <see cref="ExportOptions"/> in place (writes through on every change).</summary>
public sealed partial class ExportOptionsViewModel(ExportOptions options, IDialogService dialogs) : ObservableObject
{
    public ExportOptions Options { get; } = options;

    public static IReadOnlyList<Choice<ExportFormat>> Formats { get; } =
    [
        new(ExportFormat.Jpeg, "JPEG"),
        new(ExportFormat.Tiff, "TIFF (lossless, for further editing)"),
        new(ExportFormat.Png, "PNG (lossless)"),
        new(ExportFormat.OriginalsOnly, "Original files only (copy ARW / JPG, no edits)"),
    ];

    public static IReadOnlyList<Choice<int>> Sizes { get; } =
        [new(0, "Original (6000 px)"), new(3840, "3840 px (4K)"), new(2560, "2560 px"), new(2048, "2048 px (web)"), new(1080, "1080 px (social)")];

    public ExportFormat Format
    {
        get => Options.Format;
        set { if (SetProperty(Options.Format, value, Options, (o, v) => o.Format = v)) { OnPropertyChanged(nameof(IsJpeg)); OnPropertyChanged(nameof(CanResize)); } }
    }

    public bool IsJpeg => Format == ExportFormat.Jpeg;
    public bool CanResize => Format != ExportFormat.OriginalsOnly;

    public int JpegQuality { get => Options.JpegQuality; set => SetProperty(Options.JpegQuality, value, Options, (o, v) => o.JpegQuality = v); }
    public bool FullChroma { get => Options.FullChroma; set => SetProperty(Options.FullChroma, value, Options, (o, v) => o.FullChroma = v); }
    public int LongSide { get => Options.LongSide; set => SetProperty(Options.LongSide, value, Options, (o, v) => o.LongSide = v); }
    public bool CopyOriginalRaw { get => Options.CopyOriginalRaw; set => SetProperty(Options.CopyOriginalRaw, value, Options, (o, v) => o.CopyOriginalRaw = v); }
    public bool CopyOriginalJpeg { get => Options.CopyOriginalJpeg; set => SetProperty(Options.CopyOriginalJpeg, value, Options, (o, v) => o.CopyOriginalJpeg = v); }
    public string Folder { get => Options.Folder; set => SetProperty(Options.Folder, value.Trim(), Options, (o, v) => o.Folder = v); }

    [RelayCommand]
    async Task Browse()
    {
        if (await dialogs.PickFolderAsync("Export to…", Folder) is { } f) Folder = f;
    }
}
