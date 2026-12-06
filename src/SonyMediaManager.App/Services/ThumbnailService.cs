using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SonyMediaManager.Services;

/// <summary>
/// Loads gallery thumbnails on demand in two passes:
///  1. quick: the sharp version from the disk cache if it exists, else the tiny EXIF thumbnail (header read only),
///     so a fresh card fills the grid as fast as before;
///  2. sharp: tiles that got the low-res placeholder are queued for a <see cref="ThumbnailCache.SharpWidth"/>px
///     decode of the real image, which then lands in the disk cache.
/// Workers always drain the quick queue first, so scrolling to new tiles is never stuck behind sharpening.
/// Both queues are newest first (LIFO), so the tiles on screen win over tiles that were scrolled past, and bounded:
/// when one overflows, the oldest requests are dropped and simply re-requested if their tile comes back on screen,
/// so a fast fling through a big card doesn't queue minutes of USB reads.
/// Decoded thumbnails are kept in an LRU: older ones are released and reloaded from the disk cache when their tile
/// comes back, so RAM stays flat however big the card is.
/// </summary>
public sealed class ThumbnailService
{
    const int Workers = 3;
    const int MaxQueued = 1000;          // > realized tiles on a maximised 4K window at the smallest zoom
    const int MaxLiveThumbnails = 320;   // well above the realized tiles (visible + one page of cache each way)

    readonly ThumbnailCache _cache;
    readonly Dispatcher _ui;
    readonly LinkedList<(MediaItemViewModel vm, int gen)> _quick = new(); // guarded by _lock
    readonly LinkedList<(MediaItemViewModel vm, int gen)> _sharp = new(); // guarded by _lock
    readonly object _lock = new();
    readonly SemaphoreSlim _signal = new(0);
    readonly LinkedList<MediaItemViewModel> _live = new(); // UI thread only
    int _generation;
    bool _started;

    public ThumbnailService(ThumbnailCache cache)
    {
        _cache = cache;
        _ui = Application.Current.Dispatcher;
    }

    /// <summary>Drops every pending request and every decoded thumbnail (card changed / closed).</summary>
    public void Reset()
    {
        Interlocked.Increment(ref _generation);
        lock (_lock) { _quick.Clear(); _sharp.Clear(); }
        while (_live.Last != null) Release(_live.Last.Value);
    }

    /// <summary>Called from the binding getter (UI thread).</summary>
    internal void Request(MediaItemViewModel vm)
    {
        if (!_started) { _started = true; for (int i = 0; i < Workers; i++) _ = Task.Run(WorkLoop); }
        vm.Requested = true;
        var dropped = Enqueue(_quick, vm);
        if (dropped != null && dropped.Thumb == null) dropped.Requested = false; // re-requested when back on screen
    }

    /// <summary>UI thread. Returns the request pushed out of a full queue, if any.</summary>
    MediaItemViewModel? Enqueue(LinkedList<(MediaItemViewModel vm, int gen)> queue, MediaItemViewModel vm)
    {
        MediaItemViewModel? dropped = null;
        lock (_lock)
        {
            queue.AddFirst((vm, _generation));
            if (queue.Count > MaxQueued)
            {
                dropped = queue.Last!.Value.vm;
                queue.RemoveLast();
            }
        }
        if (dropped == null) _signal.Release(); // one signal per queued job; a drop keeps the count unchanged
        return dropped;
    }

    internal void Touch(MediaItemViewModel vm)
    {
        if (vm.LruNode != null) _live.Remove(vm.LruNode);
        vm.LruNode = _live.AddFirst(vm);
    }

    void Set(MediaItemViewModel vm, ImageSource img, bool sharp)
    {
        vm.Thumb = img;
        vm.Sharp = sharp;
        Touch(vm);
        vm.RaiseThumbnailChanged();
        if (!sharp) Enqueue(_sharp, vm); // a placeholder: sharpen it once the on-screen quick loads are done
        while (_live.Count > MaxLiveThumbnails) Release(_live.Last!.Value);
    }

    /// <summary>Drops the decoded thumbnail; a tile still showing it keeps its own reference until it is recycled.</summary>
    void Release(MediaItemViewModel vm)
    {
        if (vm.LruNode != null) { _live.Remove(vm.LruNode); vm.LruNode = null; }
        vm.Thumb = null;
        vm.Sharp = false;
        vm.Requested = false;
    }

    async Task WorkLoop()
    {
        while (true)
        {
            await _signal.WaitAsync();
            (MediaItemViewModel vm, int gen) job;
            bool sharpen;
            lock (_lock)
            {
                var queue = _quick.First != null ? _quick : _sharp;
                if (queue.First == null) continue;
                job = queue.First.Value;
                queue.RemoveFirst();
                sharpen = queue == _sharp;
            }
            if (job.gen != _generation) continue;
            try
            {
                if (sharpen) Sharpen(job.vm, job.gen);
                else LoadFirst(job.vm, job.gen);
            }
            catch { }
        }
    }

    void LoadFirst(MediaItemViewModel vm, int gen)
    {
        if (vm.HasThumbnail) return;
        if (_cache.LoadCached(vm.Item) is { } cached) { Post(vm, gen, cached, sharp: true); return; }
        if (_cache.LoadQuick(vm.Item) is { } quick) { Post(vm, gen, quick, sharp: false); return; }
        // Videos (THMBNL jpg is small anyway) and photos without an embedded thumbnail: go straight to the sharp one.
        if (_cache.LoadSharp(vm.Item) is { } sharp) Post(vm, gen, sharp, sharp: true);
    }

    void Sharpen(MediaItemViewModel vm, int gen)
    {
        // Released from the LRU since it was queued (scrolled far away): skip, it starts over when it comes back.
        if (vm.Thumb == null || vm.Sharp) return;
        if (_cache.LoadSharp(vm.Item) is { } img)
            _ = _ui.BeginInvoke(() =>
            {
                if (gen == _generation && vm.Thumb != null && !vm.Sharp) Set(vm, img, sharp: true);
            }, DispatcherPriority.Background);
    }

    void Post(MediaItemViewModel vm, int gen, ImageSource img, bool sharp) =>
        _ = _ui.BeginInvoke(() => { if (gen == _generation && !vm.HasThumbnail) Set(vm, img, sharp); }, DispatcherPriority.Background);
}
