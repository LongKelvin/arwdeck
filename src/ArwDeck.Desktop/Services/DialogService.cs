using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace ArwDeck.Services;

public sealed class DialogService(ISettingsStore settings) : IDialogService
{
    static readonly DialogButton[] Ok = [new("ok", "OK", "primary", IsDefault: true, IsCancel: true)];

    public Task InfoAsync(string message, string title) => DialogWindow.ShowAsync(title, message, Ok);
    public Task WarningAsync(string message, string title) => DialogWindow.ShowAsync(title, message, Ok);

    public Task ErrorAsync(string message, Exception? ex = null) =>
        DialogWindow.ShowAsync("Something went wrong", ex == null ? message : $"{message}\n\n{ex.Message}", Ok);

    public async Task<bool> ConfirmAsync(string message, string title) =>
        await DialogWindow.ShowAsync(title, message, [new("yes", "Yes", "primary", IsDefault: true), new("no", "No", IsCancel: true)]) == "yes";

    public async Task<bool> ConfirmDangerAsync(string title, string message, string action) =>
        await DialogWindow.ShowAsync(title, message, [new("yes", action, "danger"), new("no", "Cancel", IsDefault: true, IsCancel: true)]) == "yes";

    public async Task<bool> TypeToConfirmAsync(string title, string message, string word)
    {
        var box = new TextBox { PlaceholderText = word };
        var hint = new TextBlock { FontSize = 12, Foreground = Brushes.IndianRed };
        var panel = new StackPanel { Spacing = 6, Children = { box, hint } };
        while (true)
        {
            if (await DialogWindow.ShowAsync(title, message, [new("ok", "OK", "danger", IsDefault: true), new("no", "Cancel", IsCancel: true)], panel) != "ok") return false;
            if (box.Text?.Trim() == word) return true;
            hint.Text = $"Type {word} in capital letters.";
            panel = new StackPanel { Spacing = 6, Children = { (box = new TextBox { PlaceholderText = word }), (hint = new TextBlock { Text = hint.Text, FontSize = 12, Foreground = Brushes.IndianRed }) } };
        }
    }

    public Task<IProgressController> ShowProgressAsync(string title, string message, bool cancellable)
    {
        var w = new ProgressWindow(title, message, cancellable);
        if (DialogWindow.ActiveWindow is { IsVisible: true } owner) _ = w.ShowDialog(owner);
        else w.Show();
        return Task.FromResult<IProgressController>(w);
    }

    public async Task<ExportOptions?> AskExportOptionsAsync(string title, string message)
    {
        var opts = settings.Current.Export.Clone();
        var view = new ExportOptionsView { DataContext = new ExportOptionsViewModel(opts, this) };
        var r = await DialogWindow.ShowAsync(title, message, [new("ok", "Export", "primary", IsDefault: true), new("no", "Cancel", IsCancel: true)], view, 500);
        if (r != "ok" || string.IsNullOrWhiteSpace(opts.Folder)) return null;
        settings.Current.Export = opts.Clone();
        settings.Save();
        return opts;
    }

    public async Task<string?> AskLookGroupAsync(IReadOnlyList<string> existing, string suggested, int fileCount)
    {
        var picker = new LookGroupPickerViewModel(existing, suggested);
        var r = await DialogWindow.ShowAsync("Add to which group?",
            fileCount == 1 ? "Choose where to put this look." : $"Choose where to put these {fileCount} looks.",
            [new("ok", "OK", "primary", IsDefault: true), new("no", "Cancel", IsCancel: true)], new LookGroupPickerView { DataContext = picker }, 440);
        return r == "ok" ? picker.Result : null;
    }

    static IStorageProvider? Storage => DialogWindow.ActiveWindow is { } w ? TopLevel.GetTopLevel(w)?.StorageProvider : null;

    public async Task<string?> PickFolderAsync(string title, string? initialFolder = null)
    {
        if (Storage is not { } sp) return null;
        var start = initialFolder != null && Directory.Exists(initialFolder) ? await sp.TryGetFolderFromPathAsync(initialFolder) : null;
        var r = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false, SuggestedStartLocation = start });
        return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }

    public async Task<IReadOnlyList<string>?> PickFilesAsync(string typeName, string[] patterns, string title)
    {
        if (Storage is not { } sp) return null;
        var r = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(typeName) { Patterns = patterns }],
        });
        var paths = r.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        return paths.Count > 0 ? paths : null;
    }
}
