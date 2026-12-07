using System.ComponentModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ArwDeck.ViewModels;

public sealed class MediaItemViewModel : INotifyPropertyChanged
{
    public MediaItem Item { get; }
    readonly ThumbnailService _thumbs;

    public MediaItemViewModel(MediaItem item, ThumbnailService thumbs) { Item = item; _thumbs = thumbs; }

    public string Name => Item.DisplayName;
    public string Badge => Item.Badge;
    public enum BadgeKinds { Raw, Jpg, Video }
    /// <summary>Badge colour family (RAW ochre, JPG paper white, video steel); the view maps it to theme brushes.</summary>
    public BadgeKinds BadgeKind => Item.Kind switch
    {
        MediaKind.Photo when Item.HasRaw => BadgeKinds.Raw,
        MediaKind.Photo => BadgeKinds.Jpg,
        _ => BadgeKinds.Video,
    };
    public bool IsVideo => Item.Kind != MediaKind.Photo;
    /// <summary>Topic tags from the last analysis (empty until analysed).</summary>
    public IReadOnlyList<string> Topics { get; set; } = [];
    public string Info => $"{Item.Taken:yyyy-MM-dd HH:mm} · {ByteSize.Format(Item.TotalBytes)}";
    public string Time => Item.Taken.ToString("HH:mm");
    public string Size => $"{Item.Taken:MMM d} · {ByteSize.Format(Item.TotalBytes)}";

    // Thumbnail state, managed by ThumbnailService (UI thread only).
    internal Bitmap? Thumb;
    internal bool Sharp;      // Thumb is the full-res cached version, not the low-res EXIF placeholder
    internal bool Requested;
    internal LinkedListNode<MediaItemViewModel>? LruNode;

    /// <summary>Lazy: the first time a tile binds to it (i.e. becomes visible) a load is queued.</summary>
    public Bitmap? Thumbnail
    {
        get
        {
            if (Thumb != null) _thumbs.Touch(this);
            else if (!Requested && Item.ThumbnailSource != null) _thumbs.Request(this);
            return Thumb;
        }
    }

    public bool HasThumbnail => Thumb != null;

    bool _isSelected;
    /// <summary>Shown by the gallery tile; the gallery (not the binding) changes it and reports to <see cref="SelectionModel{T}"/>.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected == value) return; _isSelected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); }
    }

    internal void RaiseThumbnailChanged() => PropertyChanged?.Invoke(this, new(nameof(Thumbnail)));

    public event PropertyChangedEventHandler? PropertyChanged;
}
