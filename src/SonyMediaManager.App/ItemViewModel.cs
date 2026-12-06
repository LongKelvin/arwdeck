using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SonyMediaManager.Core;

namespace SonyMediaManager;

public sealed class ItemViewModel : INotifyPropertyChanged
{
    public MediaItem Item { get; }
    public ItemViewModel(MediaItem item) => Item = item;

    public string Name => Item.DisplayName;
    public string Badge => Item.Badge;
    /// <summary>Theme resource key of the badge colour (RAW ochre, JPG paper white, video steel).</summary>
    public string BadgeKey => Item.Kind switch
    {
        MediaKind.Photo when Item.HasRaw => "BadgeRawBrush",
        MediaKind.Photo => "BadgeJpgBrush",
        _ => "BadgeVideoBrush",
    };
    public Brush BadgeBrush => Application.Current.TryFindResource(BadgeKey) as Brush ?? Brushes.White;
    public Visibility PlayIconVisibility => Item.Kind == MediaKind.Photo ? Visibility.Collapsed : Visibility.Visible;
    public string Info => $"{Item.Taken:yyyy-MM-dd HH:mm} · {ByteSize.Format(Item.TotalBytes)}";
    public string Time => Item.Taken.ToString("HH:mm");
    public string Size => $"{Item.Taken:MMM d} · {ByteSize.Format(Item.TotalBytes)}";

    ImageSource? _thumb;
    bool _requested;
    LinkedListNode<ItemViewModel>? _lru;

    // Decoded thumbnails kept in memory (UI thread only). Older ones are released and reloaded from the
    // disk cache when their tile comes back on screen, so RAM stays flat however big the card is.
    // Must stay well above the number of realized tiles (visible + one page of cache each way).
    const int MaxLiveThumbnails = 320;
    static readonly LinkedList<ItemViewModel> Live = new();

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
