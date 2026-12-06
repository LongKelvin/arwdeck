using System.Windows.Media;
using System.Windows.Threading;

namespace SonyMediaManager;

/// <summary>
/// Loads thumbnails on demand, newest request first (LIFO), so the tiles on screen win over
/// tiles that were scrolled past. The queue is bounded: when it overflows, the oldest requests
/// (tiles scrolled past long ago) are dropped and simply re-requested if they come back on screen,
/// so a fast fling through a big card doesn't queue minutes of USB reads.
/// Decoding and the disk cache are in <see cref="ThumbnailCache"/>.
/// </summary>
public static class ThumbnailService
{
    const int Workers = 3;
    const int MaxQueued = 1000; // > realized tiles on a maximised 4K window at the smallest zoom
    static readonly LinkedList<(MediaItemViewModel vm, int gen)> Queue = new();
    static readonly SemaphoreSlim Signal = new(0);
    static int _generation;
    static Dispatcher? _ui;
    static ThumbnailCache _cache = null!;

    public static void Start(Dispatcher ui, ThumbnailCache cache)
    {
        _ui = ui;
        _cache = cache;
        for (int i = 0; i < Workers; i++) _ = Task.Run(WorkLoop);
    }

    /// <summary>Drops every pending request (card changed / closed).</summary>
    public static void Reset()
    {
        Interlocked.Increment(ref _generation);
        lock (Queue) Queue.Clear();
    }

    public static void Request(MediaItemViewModel vm)
    {
        MediaItemViewModel? dropped = null;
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
            (MediaItemViewModel vm, int gen) job;
            lock (Queue)
            {
                if (Queue.First == null) continue;
                job = Queue.First.Value;
                Queue.RemoveFirst();
            }
            if (job.gen != _generation || job.vm.HasThumbnail) continue;
            ImageSource? img = null;
            try { img = _cache.Load(job.vm.Item); } catch { }
            if (img != null) _ui?.BeginInvoke(() => job.vm.SetThumbnail(img), DispatcherPriority.Background);
        }
    }
}
