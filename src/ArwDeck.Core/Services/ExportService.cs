using System.Collections.Concurrent;
using System.Diagnostics;

namespace ArwDeck.Core;

public readonly record struct ExportProgress(int Done, int Total, TimeSpan? Remaining, string? CurrentName);

public sealed record ExportBatchResult(int Exported, IReadOnlyList<string> Files, IReadOnlyList<string> Errors, TimeSpan Elapsed, bool Cancelled);

/// <summary>
/// Renders and writes photos. Several photos at a time: decode, colour and JPEG encode are CPU work that scales with
/// cores, RAW develops overlap on the GPU (<see cref="IImageLoader.RawSlots"/>). Each photo in flight needs ~350 MB
/// (pixels + ImageMagick's 16-bit copy), so the degree is also capped by free RAM.
/// </summary>
public sealed class ExportService(IImageLoader loader, IImageEncoder encoder)
{
    /// <summary>Renders and writes one photo. Returns the files written.</summary>
    public List<string> Export(ExportJob job, ExportOptions o, CancellationToken ct)
    {
        var (item, s, lut) = job;
        Directory.CreateDirectory(o.Folder);
        var written = new List<string>();

        if (o.Format != ExportFormat.OriginalsOnly)
        {
            var img = loader.Load(item, s, 0, ct).WithGeometry(s, recycleSource: true);
            ct.ThrowIfCancellationRequested();
            ColorEngine.Apply(img.Pixels, img.Width, img.Height, img.Stride, s, lut);
            var path = ExportNaming.UniquePath(Path.Combine(o.Folder, ExportNaming.EditedName(item, s, lut, o)));
            try { encoder.Write(img, path, o, item.JpegFile); }
            finally { PixelPool.Return(img.Pixels); } // encoder copied it; the next photo reuses the buffer
            written.Add(path);
        }

        if (o.CopyOriginalRaw || o.Format == ExportFormat.OriginalsOnly)
            if (item.RawFile is { } raw) written.Add(FileCopier.CopyOriginal(raw, o.Folder));
        if (o.CopyOriginalJpeg || (o.Format == ExportFormat.OriginalsOnly && item.RawFile == null))
            if (item.JpegFile is { } jpg) written.Add(FileCopier.CopyOriginal(jpg, o.Folder));
        return written;
    }

    public async Task<ExportBatchResult> ExportBatchAsync(IReadOnlyList<ExportJob> jobs, ExportOptions options,
                                                          IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        var errors = new ConcurrentBag<string>();
        var written = new ConcurrentBag<string>();
        int done = 0;
        var sw = Stopwatch.StartNew();
        int degree = Degree(jobs);
        bool cancelled = false;

        await Task.Run(() =>
        {
            using var pool = PixelPool.Batch();
            try
            {
                // NoBuffering: hand out one photo at a time, so a slow RAW never holds back a chunk of others.
                Parallel.ForEach(Partitioner.Create(jobs, EnumerablePartitionerOptions.NoBuffering),
                                 new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = ct }, job =>
                {
                    var raw = SourceModes.IsRaw(SourceModes.Effective(job.Item, job.Settings.Source)) && options.Format != ExportFormat.OriginalsOnly;
                    progress?.Report(new(Volatile.Read(ref done), jobs.Count, null, job.Item.DisplayName + (raw ? " (developing RAW…)" : "")));
                    try { foreach (var f in Export(job, options, ct)) written.Add(f); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { errors.Add($"{job.Item.DisplayName}: {ex.Message}"); }
                    int n = Interlocked.Increment(ref done);
                    TimeSpan? eta = n < jobs.Count ? TimeSpan.FromSeconds(sw.Elapsed.TotalSeconds / n * (jobs.Count - n)) : null;
                    progress?.Report(new(n, jobs.Count, eta, null));
                });
            }
            catch (OperationCanceledException) { cancelled = true; }
        });

        return new ExportBatchResult(done - errors.Count, written.ToList(), errors.ToList(), sw.Elapsed, cancelled || ct.IsCancellationRequested);
    }

    int Degree(IReadOnlyList<ExportJob> jobs)
    {
        long freeMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024);
        int byRam = (int)Math.Max(1, (freeMb - 1500) / 400);           // leave room for Windows and the app itself
        int byCpu = Math.Max(2, Environment.ProcessorCount / 4);       // each photo already uses all cores in bursts
        int raws = jobs.Count(j => SourceModes.IsRaw(SourceModes.Effective(j.Item, j.Settings.Source)));
        int cap = raws > jobs.Count / 2 ? loader.RawSlots + 1 : 4;     // RAW: one more than the develop slots keeps the GPU fed; JPG: 4 (6 is only ~20% faster for +1 GB)
        return Math.Clamp(Math.Min(byRam, Math.Min(byCpu, cap)), 1, Math.Max(1, jobs.Count));
    }
}
