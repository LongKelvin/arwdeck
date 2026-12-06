using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using A6400MediaManager.Core;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace A6400MediaManager;

public sealed record ExportJob(MediaItem Item, EditSettings Settings, CubeLut? Lut);

/// <summary>
/// Runs exports with a Fluent progress dialog. Several photos at a time: decode, colour and JPEG encode are
/// CPU work that scales with cores, RAW develops overlap on the GPU (<see cref="ImageIO.RawSlots"/>).
/// Each photo in flight needs ~350 MB (pixels + ImageMagick's 16-bit copy), so the degree is also capped by free RAM.
/// </summary>
public static class BatchRunner
{
    public static async Task RunAsync(Window owner, IReadOnlyList<ExportJob> jobs, ExportOptions options)
    {
        if (jobs.Count == 0) return;
        var progress = await App.Dialogs.ShowProgressAsync(new ProgressOptions
        {
            Owner = owner,
            Title = jobs.Count == 1 ? "Exporting" : $"Exporting {jobs.Count} photos",
            Message = $"0 of {jobs.Count}",
            IsCancellable = true,
        });
        var ct = progress.CancellationToken;
        var errors = new List<string>();
        var written = new List<string>();
        int done = 0;
        var sw = Stopwatch.StartNew();

        int degree = Degree(jobs);
        try
        {
            await Task.Run(() =>
            {
                using var pool = PixelPool.Batch();
                try
                {
                    // NoBuffering: hand out one photo at a time, so a slow RAW never holds back a chunk of others.
                    Parallel.ForEach(Partitioner.Create(jobs, EnumerablePartitionerOptions.NoBuffering),
                                     new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = ct }, job =>
                    {
                        var raw = ImageIO.IsRaw(ImageIO.Effective(job.Item, job.Settings.Source));
                        progress.SetDetail(job.Item.DisplayName + (raw && options.Format != ExportFormat.OriginalsOnly ? " (developing RAW…)" : ""));
                        try
                        {
                            var files = Exporter.Export(job.Item, job.Settings, job.Lut, options, ct);
                            lock (written) written.AddRange(files);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { lock (errors) errors.Add($"{job.Item.DisplayName}: {ex.Message}"); }
                        int n = Interlocked.Increment(ref done);
                        var eta = n < jobs.Count ? TimeSpan.FromSeconds(sw.Elapsed.TotalSeconds / n * (jobs.Count - n)) : TimeSpan.Zero;
                        progress.Report(n * 100.0 / jobs.Count, $"{n} of {jobs.Count}" + (n < jobs.Count ? $" · about {eta:m\\:ss} left" : ""));
                    });
                }
                catch (OperationCanceledException) { }
            });
        }
        finally { await progress.CloseAsync(); }

        int ok = done - errors.Count;
        if (errors.Count > 0)
        {
            await App.Dialogs.WarningAsync($"{ok} exported, {errors.Count} failed:\n" + string.Join("\n", errors.Take(8)), "Export");
            return;
        }
        var folder = options.Folder;
        App.Toasts.Show(new ToastOptions
        {
            Type = ToastType.Success,
            Title = ct.IsCancellationRequested ? "Export stopped" : "Exported",
            Message = $"{ok} photo(s), {written.Count} file(s) in {sw.Elapsed.TotalSeconds:0} s\n{folder}",
            ActionText = "Open folder",
            OnAction = () => Process.Start("explorer.exe",
                written.Count == 1 ? $"/select,\"{written[0]}\"" : $"\"{folder}\""),
        });
    }

    static int Degree(IReadOnlyList<ExportJob> jobs)
    {
        long freeMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024);
        int byRam = (int)Math.Max(1, (freeMb - 1500) / 400);           // leave room for Windows and the app itself
        int byCpu = Math.Max(2, Environment.ProcessorCount / 4);       // each photo already uses all cores in bursts
        int raws = jobs.Count(j => ImageIO.IsRaw(ImageIO.Effective(j.Item, j.Settings.Source)));
        int cap = raws > jobs.Count / 2 ? ImageIO.RawSlots + 1 : 4;    // RAW: one more than the develop slots keeps the GPU fed; JPG: 4 (6 is only ~20% faster for +1 GB)
        return Math.Clamp(Math.Min(byRam, Math.Min(byCpu, cap)), 1, Math.Max(1, jobs.Count));
    }
}
