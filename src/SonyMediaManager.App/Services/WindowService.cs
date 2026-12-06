namespace SonyMediaManager.Services;

/// <summary>Opens the app's secondary windows, so view models don't create views.</summary>
public interface IWindowService
{
    void ShowSettings(bool about = false);
    /// <summary>Modal preview. Returns the item the user asked to delete, if any.</summary>
    ItemViewModel? ShowPreview(IReadOnlyList<ItemViewModel> items, int index);
    /// <summary>Opens an independent editor window (batch = one shared look for all photos).</summary>
    void ShowEditor(IReadOnlyList<ItemViewModel> photos, ItemViewModel? start, bool batch);
}

public sealed class WindowService : IWindowService
{
    public void ShowSettings(bool about = false) => SettingsWindow.ShowSingle(DialogService.Owner, about);

    public ItemViewModel? ShowPreview(IReadOnlyList<ItemViewModel> items, int index)
    {
        var win = new PreviewWindow(items.ToList(), index) { Owner = DialogService.Owner };
        win.ShowDialog();
        return win.DeleteRequested;
    }

    public void ShowEditor(IReadOnlyList<ItemViewModel> photos, ItemViewModel? start, bool batch) =>
        new EditorWindow(photos, start, batch).Show();
}
