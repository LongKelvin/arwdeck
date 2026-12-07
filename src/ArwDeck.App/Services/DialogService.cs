using System.IO;
using System.Windows;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using FluentDialogs.Models;

namespace ArwDeck.Services;

public sealed class DialogService(IMessageBoxService box, ISettingsStore settings) : IDialogService
{
    /// <summary>The window dialogs belong to: the active one, else the main window.</summary>
    public static Window? Owner =>
        Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;

    public Task InfoAsync(string message, string title) => box.InfoAsync(message, title);
    public Task WarningAsync(string message, string title) => box.WarningAsync(message, title);
    public Task ErrorAsync(string message, Exception? ex = null) => box.ErrorAsync(message, ex!);

    public async Task<bool> ConfirmAsync(string message, string title) => await box.ConfirmAsync(message, title) == MessageBoxResult.Yes;

    public async Task<bool> ConfirmDangerAsync(string title, string message, string action) =>
        await box.ShowAsync(new FluentMessageBoxOptions
        {
            Owner = Owner,
            Title = title,
            Message = message,
            Icon = MessageBoxIcon.Warning,
            CustomButtons =
            [
                new() { Text = action, Result = MessageBoxResult.Yes, Style = ButtonStyle.Danger },
                new() { Text = "Cancel", Result = MessageBoxResult.Cancel, IsCancel = true, IsDefault = true },
            ],
        }) == MessageBoxResult.Yes;

    public async Task<bool> TypeToConfirmAsync(string title, string message, string word) =>
        await box.ShowAsync(new FluentMessageBoxOptions
        {
            Owner = Owner,
            Title = title,
            Message = message,
            Icon = MessageBoxIcon.Error,
            Buttons = MessageBoxButtons.OKCancel,
            InputPlaceholder = word,
            InputIsRequired = true,
            InputValidator = t => t?.Trim() == word ? null : $"Type {word} in capital letters.",
        }) == MessageBoxResult.OK;

    public Task<IProgressController> ShowProgressAsync(string title, string message, bool cancellable) =>
        box.ShowProgressAsync(new ProgressOptions { Owner = Owner, Title = title, Message = message, IsCancellable = cancellable });

    public async Task<ExportOptions?> AskExportOptionsAsync(string title, string message)
    {
        var opts = settings.Current.Export.Clone();
        var result = await box.ShowAsync(new FluentMessageBoxOptions
        {
            Owner = Owner,
            Title = title,
            Message = message,
            Content = new Views.ExportOptionsView { DataContext = new ExportOptionsViewModel(opts, this) },
            ContentWidth = 460,
            Buttons = MessageBoxButtons.OKCancel,
        });
        if (result != MessageBoxResult.OK || string.IsNullOrWhiteSpace(opts.Folder)) return null;
        settings.Current.Export = opts.Clone();
        settings.Save();
        return opts;
    }

    public async Task<string?> AskLookGroupAsync(IReadOnlyList<string> existing, string suggested, int fileCount)
    {
        var picker = new LookGroupPickerViewModel(existing, suggested);
        var result = await box.ShowAsync(new FluentMessageBoxOptions
        {
            Owner = Owner,
            Title = "Add to which group?",
            Message = fileCount == 1 ? "Choose where to put this look." : $"Choose where to put these {fileCount} looks.",
            Content = new Views.LookGroupPickerView { DataContext = picker },
            ContentWidth = 420,
            Buttons = MessageBoxButtons.OKCancel,
        });
        return result == MessageBoxResult.OK ? picker.Result : null;
    }

    public string? PickFolder(string title, string? initialFolder = null)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = title,
            InitialDirectory = initialFolder != null && Directory.Exists(initialFolder) ? initialFolder : null,
        };
        return dlg.ShowDialog(Owner) == true ? dlg.FolderName : null;
    }

    public IReadOnlyList<string>? PickFiles(string filter, string title)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = filter, Multiselect = true, Title = title };
        return dlg.ShowDialog(Owner) == true ? dlg.FileNames : null;
    }
}
