using System.Diagnostics;
using System.IO;
using System.Windows;
using A6400MediaManager.Core;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace A6400MediaManager;

public sealed record ExportJob(MediaItem Item, EditSettings Settings, CubeLut? Lut);

/// <summary>Runs exports with a Fluent progress dialog. Two photos at a time (RAW develops are serialised inside ImageIO).</summary>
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

        try
        {
            await Task.Run(() =>
            {
                try
                {
                    Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct }, job =>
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
}
