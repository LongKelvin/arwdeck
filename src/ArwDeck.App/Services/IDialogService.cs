using FluentDialogs.Models;

namespace ArwDeck.Services;

/// <summary>Modal dialogs and pickers, owned by the active window. View models never touch Window/MessageBox directly.</summary>
public interface IDialogService
{
    Task InfoAsync(string message, string title);
    Task WarningAsync(string message, string title);
    Task ErrorAsync(string message, Exception? ex = null);
    Task<bool> ConfirmAsync(string message, string title);
    /// <summary>Warning dialog with a red action button; Cancel is the default.</summary>
    Task<bool> ConfirmDangerAsync(string title, string message, string action);
    /// <summary>Asks the user to type <paramref name="word"/> to go ahead.</summary>
    Task<bool> TypeToConfirmAsync(string title, string message, string word);
    Task<IProgressController> ShowProgressAsync(string title, string message, bool cancellable);
    /// <summary>Export options dialog, pre-filled with the last used options; null when cancelled.</summary>
    Task<ExportOptions?> AskExportOptionsAsync(string title, string message);
    string? PickFolder(string title, string? initialFolder = null);
    IReadOnlyList<string>? PickFiles(string filter, string title);
    /// <summary>Asks which of the user's look groups new looks go to (a typed name creates one). Returns "" for My looks, null when cancelled.</summary>
    Task<string?> AskLookGroupAsync(IReadOnlyList<string> existing, string suggested, int fileCount);
}
