using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SonyMediaManager.Services;

/// <summary>
/// Loads gallery thumbnails on demand, newest request first (LIFO), so the tiles on screen win over tiles that were
/// scrolled past. The queue is bounded: when it overflows, the oldest requests (tiles scrolled past long ago) are dropped
/// and simply re-requested if they come back on screen, so a fast fling through a big card doesn't queue minutes of USB reads.
/// Decoded thumbnails are kept in an LRU: older ones are released and reloaded from the disk cache
/// (<see cref="ThumbnailCache"/>) when their tile comes back, so RAM stays flat however big the card is.
/// </summary>
public sealed class ThumbnailService
{
    const int Workers = 3;
    const int MaxQueued = 1000;          // > realized tiles on a maximised 4K window at the smallest zoom
    const int MaxLiveThumbnails = 320;   // well above the realized tiles (visible + one page of cache each way)

    readonly ThumbnailCache _cache;
    readonly Dispatcher _ui;
    readonly LinkedList<(MediaItemViewModel vm, int gen)> _queue = new();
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
        lock (_queue) _queue.Clear();
        while (_live.Last != null) Release(_live.Last.Value);
    }

    /// <summary>Called from the binding getter (UI thread).</summary>
    internal void Request(MediaItemViewModel vm)
    {
        if (!_started) { _started = true; for (int i = 0; i < Workers; i++) _ = Task.Run(WorkLoop); }
        vm.Requested = true;
        MediaItemViewModel? dropped = null;
        lock (_queue)
        {
            _queue.AddFirst((vm, _generation));
            if (_queue.Count > MaxQueued)
            {
                dropped = _queue.Last!.Value.vm;
                _queue.RemoveLast();
            }
        }
        if (dropped != null) { if (dropped.Thumb == null) dropped.Requested = false; } // re-requested when back on screen
        else _signal.Release();
    }

    internal void Touch(MediaItemViewModel vm)
    {
        if (vm.LruNode != null) _live.Remove(vm.LruNode);
        vm.LruNode = _live.AddFirst(vm);
    }

    void Set(MediaItemViewModel vm, ImageSource img)
    {
        vm.Thumb = img;
        Touch(vm);
        vm.RaiseThumbnailChanged();
        while (_live.Count > MaxLiveThumbnails) Release(_live.Last!.Value);
    }

    /// <summary>Drops the decoded thumbnail; a tile still showing it keeps its own reference until it is recycled.</summary>
    void Release(MediaItemViewModel vm)
    {
        if (vm.LruNode != null) { _live.Remove(vm.LruNode); vm.LruNode = null; }
        vm.Thumb = null;
        vm.Requested = false;
    }

    async Task WorkLoop()
    {
        while (true)
        {
            await _signal.WaitAsync();
            (MediaItemViewModel vm, int gen) job;
            lock (_queue)
            {
                if (_queue.First == null) continue;
                job = _queue.First.Value;
                _queue.RemoveFirst();
            }
            if (job.gen != _generation || job.vm.HasThumbnail) continue;
            ImageSource? img = null;
            try { img = _cache.Load(job.vm.Item); } catch { }
            if (img != null) _ = _ui.BeginInvoke(() => { if (job.gen == _generation) Set(job.vm, img); }, DispatcherPriority.Background);
        }
    }
}
