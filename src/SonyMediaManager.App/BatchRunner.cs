using System.Diagnostics;
using System.Windows;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace SonyMediaManager;

/// <summary>Runs <see cref="ExportService.ExportBatchAsync"/> behind a Fluent progress dialog, then reports the result.</summary>
public static class BatchRunner
{
    public static async Task RunAsync(Window owner, IReadOnlyList<ExportJob> jobs, ExportOptions options)
    {
        if (jobs.Count == 0) return;
        var dlg = await App.Dialogs.ShowProgressAsync(new ProgressOptions
        {
            Owner = owner,
            Title = jobs.Count == 1 ? "Exporting" : $"Exporting {jobs.Count} photos",
            Message = $"0 of {jobs.Count}",
            IsCancellable = true,
        });
        var progress = new Progress<ExportProgress>(p =>
        {
            if (p.CurrentName != null) dlg.SetDetail(p.CurrentName);
            else dlg.Report(p.Done * 100.0 / p.Total, $"{p.Done} of {p.Total}" + (p.Remaining is { } eta ? $" · about {eta:m\\:ss} left" : ""));
        });
        ExportBatchResult r;
        try { r = await App.Get<ExportService>().ExportBatchAsync(jobs, options, progress, dlg.CancellationToken); }
        finally { await dlg.CloseAsync(); }

        if (r.Errors.Count > 0)
        {
            await App.Dialogs.WarningAsync($"{r.Exported} exported, {r.Errors.Count} failed:\n" + string.Join("\n", r.Errors.Take(8)), "Export");
            return;
        }
        var folder = options.Folder;
        App.Toasts.Show(new ToastOptions
        {
            Type = ToastType.Success,
            Title = r.Cancelled ? "Export stopped" : "Exported",
            Message = $"{r.Exported} photo(s), {r.Files.Count} file(s) in {r.Elapsed.TotalSeconds:0} s\n{folder}",
            ActionText = "Open folder",
            OnAction = () => Process.Start("explorer.exe", r.Files.Count == 1 ? $"/select,\"{r.Files[0]}\"" : $"\"{folder}\""),
        });
    }
}
