using System.Collections.Concurrent;

namespace SonyMediaManager.Core;

/// <summary>
/// Reuses full-size pixel buffers during batch export. Every a6400 photo is the same size, so a handful of
/// 96 MB arrays can serve a whole batch instead of allocating (and leaving the GC to reclaim) three per photo,
/// which is what made export memory climb past a gigabyte.
/// Only return a buffer when nothing else can still be reading it.
/// </summary>
public static class PixelPool
{
    const int MinPooled = 1 << 20;   // small images aren't worth pooling
    const int MaxKept = 8;
    static readonly ConcurrentBag<byte[]> Bag = new();

    public static byte[] Rent(int length)
    {
        if (length >= MinPooled)
        {
            var tried = new List<byte[]>();
            while (Bag.TryTake(out var b))
            {
                if (b.Length == length) { foreach (var t in tried) Bag.Add(t); return b; }
                tried.Add(b);
            }
            foreach (var t in tried) if (Bag.Count < MaxKept) Bag.Add(t);
        }
        return GC.AllocateUninitializedArray<byte>(length);
    }

    static int _batches;

    public static void Return(byte[]? buffer)
    {
        // Only while an export batch runs: outside of one nothing would rent them again and they'd just hold RAM.
        if (buffer != null && buffer.Length >= MinPooled && Volatile.Read(ref _batches) > 0 && Bag.Count < MaxKept) Bag.Add(buffer);
    }

    /// <summary>Enables pooling for the lifetime of the returned scope; the pool is emptied when the last batch ends.</summary>
    public static IDisposable Batch()
    {
        Interlocked.Increment(ref _batches);
        return new Scope();
    }

    sealed class Scope : IDisposable
    {
        int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0 && Interlocked.Decrement(ref _batches) == 0)
                while (Bag.TryTake(out _)) { }
        }
    }
}
