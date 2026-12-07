namespace ArwDeck.Services;

// The WPF app gets these from FluentDialogs (Windows only); the Avalonia client has its own small versions.

public enum ToastType { Info, Success, Warning, Error }

public sealed class ToastOptions
{
    public ToastType Type { get; init; }
    public string Title { get; init; } = "";
    public string Message { get; init; } = "";
    /// <summary>Clicking the toast runs this (the WPF version shows it as a button labelled <see cref="ActionText"/>).</summary>
    public string? ActionText { get; init; }
    public Action? OnAction { get; init; }
}

public interface IToastService
{
    void Show(ToastOptions options);
    void ShowInfo(string message, string title) => Show(new ToastOptions { Type = ToastType.Info, Title = title, Message = message });
    void ShowSuccess(string message, string title) => Show(new ToastOptions { Type = ToastType.Success, Title = title, Message = message });
    void ShowWarning(string message, string title) => Show(new ToastOptions { Type = ToastType.Warning, Title = title, Message = message });
    void ShowError(string message, string title) => Show(new ToastOptions { Type = ToastType.Error, Title = title, Message = message });
}

/// <summary>A running progress dialog.</summary>
public interface IProgressController
{
    CancellationToken CancellationToken { get; }
    void Report(double percent, string? message = null);
    void SetDetail(string detail);
    Task CloseAsync();
}

/// <summary>Modal dialogs and pickers, owned by the active window. View models never touch windows directly.</summary>
public interface IDialogService
{
    Task InfoAsync(string message, string title);
    Task WarningAsync(string message, string title);
    Task ErrorAsync(string message, Exception? ex = null);
    Task<bool> ConfirmAsync(string message, string title);
    Task<bool> ConfirmDangerAsync(string title, string message, string action);
    Task<bool> TypeToConfirmAsync(string title, string message, string word);
    Task<IProgressController> ShowProgressAsync(string title, string message, bool cancellable);
    Task<ExportOptions?> AskExportOptionsAsync(string title, string message);
    Task<string?> PickFolderAsync(string title, string? initialFolder = null);
    /// <param name="patterns">e.g. "*.cube"</param>
    Task<IReadOnlyList<string>?> PickFilesAsync(string typeName, string[] patterns, string title);
    Task<string?> AskLookGroupAsync(IReadOnlyList<string> existing, string suggested, int fileCount);
}

/// <summary>File manager, browser, clipboard and drive eject.</summary>
public interface IShellService
{
    void Reveal(string file);
    void OpenFolder(string folder);
    void OpenUrl(string url);
    void CopyText(string text);
    /// <summary>Unmounts / ejects the volume holding <paramref name="root"/>. Throws on failure.</summary>
    void Eject(string root);
}

/// <summary>Watches for camera cards / card readers appearing and disappearing.</summary>
public interface IDriveMonitor
{
    IReadOnlyList<DriveInfo> Drives { get; }
    event Action? DrivesChanged;
    bool Paused { get; set; }
    void Start();
    void Refresh(bool force = false);
}

/// <summary>Opens the app's secondary windows, so view models don't create views.</summary>
public interface IWindowService
{
    void ShowSettings();
    /// <summary>Modal About dialog: logo, version, credits.</summary>
    Task ShowAboutAsync();
    Task<MediaItemViewModel?> ShowPreviewAsync(IReadOnlyList<MediaItemViewModel> items, int index);
    void ShowEditor(IReadOnlyList<MediaItemViewModel> photos, MediaItemViewModel? start, bool batch, bool auto = false, EditorTool tool = EditorTool.None);
    Task<IReadOnlyList<MediaItemViewModel>?> ShowCullAsync(CullViewModel vm);
}
