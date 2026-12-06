using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace A6400MediaManager;

/// <summary>
/// Loads thumbnails on demand, newest request first (LIFO), so the tiles on screen win over
/// tiles that were scrolled past. Results are cached on disk keyed by path + size + date,
/// so reopening the same card is instant.
/// </summary>
public static class ThumbnailService
{
    const int Workers = 3;
    static readonly ConcurrentStack<(ItemViewModel vm, int gen)> Stack = new();
    static readonly SemaphoreSlim Signal = new(0);
    static int _generation;
    static Dispatcher? _ui;

    public static string CacheDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "A6400MediaManager", "thumbs");

    public static void Start(Dispatcher ui)
    {
        _ui = ui;
        Directory.CreateDirectory(CacheDir);
        for (int i = 0; i < Workers; i++) _ = Task.Run(WorkLoop);
    }

    /// <summary>Drops every pending request (card changed / closed).</summary>
    public static void Reset() { Interlocked.Increment(ref _generation); Stack.Clear(); }

    public static void Request(ItemViewModel vm)
    {
        Stack.Push((vm, _generation));
        Signal.Release();
    }

    static async Task WorkLoop()
    {
        while (true)
        {
            await Signal.WaitAsync();
            if (!Stack.TryPop(out var job)) continue;
            if (job.gen != _generation || job.vm.HasThumbnail) continue;
            ImageSource? img = null;
            try { img = LoadCached(job.vm); } catch { }
            if (img != null) _ui?.BeginInvoke(() => job.vm.SetThumbnail(img), DispatcherPriority.Background);
        }
    }

    static ImageSource? LoadCached(ItemViewModel vm)
    {
        var src = vm.Item.ThumbnailSource;
        if (src == null) return null;
        var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(
            $"{src}|{vm.Item.TotalBytes}|{vm.Item.Taken.Ticks}|v2")));
        var cached = Path.Combine(CacheDir, key + ".jpg");
        if (File.Exists(cached))
            return ItemViewModel.Decode(File.ReadAllBytes(cached), 0);

        var bmp = ItemViewModel.LoadThumbnail(vm.Item);
        if (bmp is BitmapSource bs)
        {
            try
            {
                var enc = new JpegBitmapEncoder { QualityLevel = 85 };
                enc.Frames.Add(BitmapFrame.Create(bs));
                using var ms = new MemoryStream();
                enc.Save(ms);
                File.WriteAllBytes(cached, ms.ToArray());
            }
            catch { }
        }
        return bmp;
    }
}
