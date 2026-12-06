using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace SonyMediaManager.Services;

/// <summary>Runs <see cref="ExportService.ExportBatchAsync"/> behind a progress dialog, then reports the result.</summary>
public sealed class ExportCoordinator(IDialogService dialogs, IToastService toasts, IShellService shell, ExportService export)
{
    public async Task RunAsync(IReadOnlyList<ExportJob> jobs, ExportOptions options)
    {
        if (jobs.Count == 0) return;
        var dlg = await dialogs.ShowProgressAsync(jobs.Count == 1 ? "Exporting" : $"Exporting {jobs.Count} photos", $"0 of {jobs.Count}", cancellable: true);
        var progress = new Progress<ExportProgress>(p =>
        {
            if (p.CurrentName != null) dlg.SetDetail(p.CurrentName);
            else dlg.Report(p.Done * 100.0 / p.Total, $"{p.Done} of {p.Total}" + (p.Remaining is { } eta ? $" · about {eta:m\\:ss} left" : ""));
        });
        ExportBatchResult r;
        try { r = await export.ExportBatchAsync(jobs, options, progress, dlg.CancellationToken); }
        finally { await dlg.CloseAsync(); }

        if (r.Errors.Count > 0)
        {
            await dialogs.WarningAsync($"{r.Exported} exported, {r.Errors.Count} failed:\n" + string.Join("\n", r.Errors.Take(8)), "Export");
            return;
        }
        var folder = options.Folder;
        toasts.Show(new ToastOptions
        {
            Type = ToastType.Success,
            Title = r.Cancelled ? "Export stopped" : "Exported",
            Message = $"{r.Exported} photo(s), {r.Files.Count} file(s) in {r.Elapsed.TotalSeconds:0} s\n{folder}",
            ActionText = "Open folder",
            OnAction = () => { if (r.Files.Count == 1) shell.Reveal(r.Files[0]); else shell.OpenFolder(folder); },
        });
    }
}
