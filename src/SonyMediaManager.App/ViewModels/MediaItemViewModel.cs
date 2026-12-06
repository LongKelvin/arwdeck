using System.ComponentModel;
using System.Windows.Media;

namespace SonyMediaManager.ViewModels;

public sealed class MediaItemViewModel : INotifyPropertyChanged
{
    public MediaItem Item { get; }
    public MediaItemViewModel(MediaItem item) => Item = item;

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
    public string Info => $"{Item.Taken:yyyy-MM-dd HH:mm} · {ByteSize.Format(Item.TotalBytes)}";
    public string Time => Item.Taken.ToString("HH:mm");
    public string Size => $"{Item.Taken:MMM d} · {ByteSize.Format(Item.TotalBytes)}";

    ImageSource? _thumb;
    bool _requested;
    LinkedListNode<MediaItemViewModel>? _lru;

    // Decoded thumbnails kept in memory (UI thread only). Older ones are released and reloaded from the
    // disk cache when their tile comes back on screen, so RAM stays flat however big the card is.
    // Must stay well above the number of realized tiles (visible + one page of cache each way).
    const int MaxLiveThumbnails = 320;
    static readonly LinkedList<MediaItemViewModel> Live = new();

    /// <summary>Lazy: the first time a tile binds to it (i.e. becomes visible) a load is queued.</summary>
    public ImageSource? Thumbnail
    {
        get
        {
            if (_thumb != null) Touch();
            else if (!_requested && Item.ThumbnailSource != null)
            {
                _requested = true;
                ThumbnailService.Request(this);
            }
            return _thumb;
        }
    }

    public bool HasThumbnail => _thumb != null;

    public void SetThumbnail(ImageSource img)
    {
        _thumb = img;
        Touch();
        PropertyChanged?.Invoke(this, new(nameof(Thumbnail)));
        while (Live.Count > MaxLiveThumbnails) Live.Last!.Value.Release();
    }

    void Touch()
    {
        if (_lru != null) Live.Remove(_lru);
        _lru = Live.AddFirst(this);
    }

    /// <summary>Drops the decoded thumbnail; a tile still showing it keeps its own reference until it is recycled.</summary>
    void Release()
    {
        if (_lru != null) { Live.Remove(_lru); _lru = null; }
        _thumb = null;
        _requested = false;
    }

    /// <summary>Forgets every in-memory thumbnail (card changed).</summary>
    public static void ReleaseAll()
    {
        while (Live.Last != null) Live.Last.Value.Release();
    }

    /// <summary>Allows a new request after a card reload or a queue overflow dropped the pending one.</summary>
    public void ResetRequest() { if (_thumb == null) _requested = false; }

    public event PropertyChangedEventHandler? PropertyChanged;
}
