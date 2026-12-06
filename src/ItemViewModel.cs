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
    public Brush BadgeBrush => Item.Kind switch
    {
        MediaKind.Photo when Item.HasRaw => Brushes.Gold,
        MediaKind.Photo => Brushes.White,
        _ => Brushes.LightSkyBlue,
    };
    public Visibility PlayIconVisibility => Item.Kind == MediaKind.Photo ? Visibility.Collapsed : Visibility.Visible;
    public string Info => $"{Item.Taken:yyyy-MM-dd HH:mm} · {FormatSize(Item.TotalBytes)}";
    public string Time => Item.Taken.ToString("HH:mm");
    public string Size => $"{Item.Taken:MMM d} · {FormatSize(Item.TotalBytes)}";

    ImageSource? _thumb;
    bool _requested;

    /// <summary>Lazy: the first time a tile binds to it (i.e. becomes visible) a load is queued.</summary>
    public ImageSource? Thumbnail
    {
        get
        {
            if (_thumb == null && !_requested && Item.ThumbnailSource != null)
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
        PropertyChanged?.Invoke(this, new(nameof(Thumbnail)));
    }

    /// <summary>Allows a new request after a card reload cancelled the pending one.</summary>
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
            return Orient(bmp, orientation);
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
        bmp.DecodePixelWidth = width;
        bmp.StreamSource = new MemoryStream(bytes);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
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
