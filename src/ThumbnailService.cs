using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace A6400MediaManager;

/// <summary>
/// Loads thumbnails on demand, newest request first (LIFO), so the tiles on screen win over
/// tiles that were scrolled past. The queue is bounded: when it overflows, the oldest requests
/// (tiles scrolled past long ago) are dropped and simply re-requested if they come back on screen,
/// so a fast fling through a big card doesn't queue minutes of USB reads.
/// Results are cached on disk keyed by path + size + date, so reopening the same card is instant.
/// </summary>
public static class ThumbnailService
{
    const int Workers = 3;
    const int MaxQueued = 1000; // > realized tiles on a maximised 4K window at the smallest zoom
    static readonly LinkedList<(ItemViewModel vm, int gen)> Queue = new();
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
    public static void Reset()
    {
        Interlocked.Increment(ref _generation);
        lock (Queue) Queue.Clear();
    }

    public static void Request(ItemViewModel vm)
    {
        ItemViewModel? dropped = null;
        lock (Queue)
        {
            Queue.AddFirst((vm, _generation));
            if (Queue.Count > MaxQueued)
            {
                dropped = Queue.Last!.Value.vm;
                Queue.RemoveLast();
            }
        }
        if (dropped != null) dropped.ResetRequest(); // UI thread (Request is called from the binding getter)
        else Signal.Release();
    }

    static async Task WorkLoop()
    {
        while (true)
        {
            await Signal.WaitAsync();
            (ItemViewModel vm, int gen) job;
            lock (Queue)
            {
                if (Queue.First == null) continue;
                job = Queue.First.Value;
                Queue.RemoveFirst();
            }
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
                using var fs = new FileStream(cached, FileMode.Create, FileAccess.Write, FileShare.None, 16384);
                enc.Save(fs);
            }
            catch { try { File.Delete(cached); } catch { } }
        }
        return bmp;
    }
}
