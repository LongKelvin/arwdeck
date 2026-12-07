using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ArwDeck.Controls;

namespace ArwDeck.Services;

/// <summary>
/// Loads gallery thumbnails on demand in two passes (same design as the WPF app): quick (disk cache, else the tiny EXIF
/// thumbnail), then sharp (360 px decode, stored in the disk cache). Both queues are newest first and bounded; decoded
/// bitmaps live in an LRU so memory stays flat on big cards. Decoding and bitmap creation run on worker threads; the UI
/// thread only swaps references.
/// </summary>
public sealed class ThumbnailService
{
    const int Workers = 3;
    const int MaxQueued = 1000;
    const int MaxLiveThumbnails = 320;

    readonly ThumbnailCache _cache;
    readonly LinkedList<(MediaItemViewModel vm, int gen)> _quick = new();
    readonly LinkedList<(MediaItemViewModel vm, int gen)> _sharp = new();
    readonly object _lock = new();
    readonly SemaphoreSlim _signal = new(0);
    readonly LinkedList<MediaItemViewModel> _live = new(); // UI thread only
    int _generation;
    bool _started;

    public ThumbnailService(ThumbnailCache cache) => _cache = cache;

    public void Reset()
    {
        Interlocked.Increment(ref _generation);
        lock (_lock) { _quick.Clear(); _sharp.Clear(); }
        while (_live.Last != null) Release(_live.Last.Value);
    }

    internal void Request(MediaItemViewModel vm)
    {
        if (!_started) { _started = true; for (int i = 0; i < Workers; i++) _ = Task.Run(WorkLoop); }
        vm.Requested = true;
        var dropped = Enqueue(_quick, vm);
        if (dropped != null && dropped.Thumb == null) dropped.Requested = false;
    }

    MediaItemViewModel? Enqueue(LinkedList<(MediaItemViewModel vm, int gen)> queue, MediaItemViewModel vm)
    {
        MediaItemViewModel? dropped = null;
        lock (_lock)
        {
            queue.AddFirst((vm, _generation));
            if (queue.Count > MaxQueued) { dropped = queue.Last!.Value.vm; queue.RemoveLast(); }
        }
        if (dropped == null) _signal.Release();
        return dropped;
    }

    internal void Touch(MediaItemViewModel vm)
    {
        if (vm.LruNode != null) _live.Remove(vm.LruNode);
        vm.LruNode = _live.AddFirst(vm);
    }

    void Set(MediaItemViewModel vm, Bitmap img, bool sharp)
    {
        vm.Thumb = img;
        vm.Sharp = sharp;
        Touch(vm);
        vm.RaiseThumbnailChanged();
        if (!sharp) Enqueue(_sharp, vm);
        while (_live.Count > MaxLiveThumbnails) Release(_live.Last!.Value);
    }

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

    /// <summary>
    /// The tile bitmap: at most 360Ã—240, i.e. portraits shrunk to the tile height. Avalonia scales bitmaps without mipmaps, so a
    /// portrait drawn 3Ã— smaller would alias fine highlights into sparkles; this keeps the on-screen scale near 2Ã— or less.
    /// </summary>
    static Bitmap ForTile(PixelImage img) => SkiaBitmaps.FitWithin(img, ThumbnailCache.SharpWidth, ThumbnailCache.SharpWidth * 2 / 3).ToBitmap();

    void LoadFirst(MediaItemViewModel vm, int gen)
    {
        if (vm.HasThumbnail) return;
        if (_cache.LoadCached(vm.Item) is { } cached) { Post(vm, gen, ForTile(cached), sharp: true); return; }
        if (_cache.LoadQuick(vm.Item) is { } quick) { Post(vm, gen, ForTile(quick), sharp: false); return; }
        if (_cache.LoadSharp(vm.Item) is { } sharp) Post(vm, gen, ForTile(sharp), sharp: true);
    }

    void Sharpen(MediaItemViewModel vm, int gen)
    {
        if (vm.Thumb == null || vm.Sharp) return;
        if (_cache.LoadSharp(vm.Item) is not { } px) return;
        var img = ForTile(px);
        Dispatcher.UIThread.Post(() =>
        {
            if (gen == _generation && vm.Thumb != null && !vm.Sharp) Set(vm, img, sharp: true);
        }, DispatcherPriority.Background);
    }

    void Post(MediaItemViewModel vm, int gen, Bitmap img, bool sharp) =>
        Dispatcher.UIThread.Post(() => { if (gen == _generation && !vm.HasThumbnail) Set(vm, img, sharp); }, DispatcherPriority.Background);
}
