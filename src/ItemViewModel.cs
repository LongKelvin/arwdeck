using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using A6400MediaManager.Core;

namespace A6400MediaManager;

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
    public string Info => $"{Item.Taken:yyyy-MM-dd HH:mm} · {FormatSize(Item.TotalBytes)}";
    public string Time => Item.Taken.ToString("HH:mm");
    public string Size => $"{Item.Taken:MMM d} · {FormatSize(Item.TotalBytes)}";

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

    /// <summary>Runs on a worker thread; returns a frozen bitmap.</summary>
    public static ImageSource? LoadThumbnail(MediaItem item)
    {
        var src = item.ThumbnailSource;
        if (src == null) return null;
        try
        {
            // Video THMBNL jpgs are small already; for stills use the embedded EXIF/ARW thumbnail.
            int orientation = 1;
            byte[]? bytes = item.Kind == MediaKind.Photo ? EmbeddedJpeg.Thumbnail(src, out orientation) : null;
            var bmp = bytes != null ? Decode(bytes, 0) : DecodeFile(src, 240);
            // Sony EXIF thumbnails are 160x120 (4:3) with black bars around a 3:2 picture: crop them off.
            if (bytes != null && bmp.PixelWidth == 160 && bmp.PixelHeight == 120)
            {
                var crop = new CroppedBitmap(bmp, new Int32Rect(0, 7, 160, 106));
                crop.Freeze();
                bmp = crop;
            }
            return Compact(Orient(bmp, orientation));
        }
        catch { return null; }
    }

    /// <summary>Applies EXIF orientation (embedded previews are stored unrotated).</summary>
    public static BitmapSource Orient(BitmapSource bmp, int orientation)
    {
        int angle = orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        if (angle == 0) return bmp;
        var tb = new TransformedBitmap(bmp, new RotateTransform(angle));
        tb.Freeze();
        return tb;
    }

    public static BitmapSource Decode(byte[] bytes, int width)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bmp.DecodePixelWidth = width;
        bmp.StreamSource = new MemoryStream(bytes, writable: false);
        bmp.EndInit();
        return Compact(bmp);
    }

    /// <summary>
    /// Copies a decoded image into a standalone, frozen Bgr32 bitmap. A BitmapImage keeps its StreamSource
    /// (and so the whole compressed file) alive as long as the image lives; for thousands of thumbnails that
    /// doubles their memory. Also flattens Cropped/Transformed chains into one buffer.
    /// </summary>
    public static BitmapSource Compact(BitmapSource src)
    {
        if (src.Format != PixelFormats.Bgr32) src = new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        src.CopyPixels(px, stride, 0);
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, stride);
        b.Freeze();
        return b;
    }

    public static BitmapSource DecodeFile(string path, int width)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;   // read fully so the file handle is released
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bmp.DecodePixelWidth = width;
        bmp.StreamSource = fs;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public static string FormatSize(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.00} GB" :
        b >= 1L << 20 ? $"{b / (double)(1L << 20):0.0} MB" :
        $"{b / 1024.0:0} KB";
}
