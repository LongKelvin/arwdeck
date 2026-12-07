using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck.Services;

/// <summary>Opens the app's secondary windows, so view models don't create views.</summary>
public interface IWindowService
{
    void ShowSettings(bool about = false);
    /// <summary>Modal preview. Returns the item the user asked to delete, if any.</summary>
    MediaItemViewModel? ShowPreview(IReadOnlyList<MediaItemViewModel> items, int index);
    /// <summary>Opens an independent editor window (batch = one shared look for all photos; auto = auto edit each photo on open).</summary>
    /// <param name="tool">Started on the first photo once it has loaded (Edit menu: Crop, Rotate, Flip).</param>
    void ShowEditor(IReadOnlyList<MediaItemViewModel> photos, MediaItemViewModel? start, bool batch, bool auto = false, EditorTool tool = EditorTool.None);
    /// <summary>Modal duplicate review. Returns the shots the user marked for deletion, or null when closed without deleting.</summary>
    IReadOnlyList<MediaItemViewModel>? ShowCull(CullViewModel vm);
}

public sealed class WindowService(IServiceProvider services) : IWindowService
{
    SettingsWindow? _settings;

    /// <summary>One settings window at a time; brings it forward if already open.</summary>
    public void ShowSettings(bool about = false)
    {
        if (_settings != null)
        {
            _settings.Activate();
            if (about) _settings.ShowAbout();
            return;
        }
        var win = _settings = new SettingsWindow(services.GetRequiredService<SettingsViewModel>());
        if (about) win.Loaded += (_, _) => win.ShowAbout();
        if (DialogService.Owner is { IsVisible: true } owner) win.Owner = owner;
        win.Closed += (_, _) => _settings = null;
        win.Show();
    }

    public MediaItemViewModel? ShowPreview(IReadOnlyList<MediaItemViewModel> items, int index)
    {
        var vm = ActivatorUtilities.CreateInstance<PreviewViewModel>(services, items, index);
        new PreviewWindow(vm) { Owner = DialogService.Owner }.ShowDialog();
        return vm.DeleteRequested;
    }

    public void ShowEditor(IReadOnlyList<MediaItemViewModel> photos, MediaItemViewModel? start, bool batch, bool auto = false, EditorTool tool = EditorTool.None)
    {
        var vm = services.GetRequiredService<EditorViewModel>();
        vm.StartTool = batch ? EditorTool.None : tool;
        vm.Load(photos, start, batch);
        var win = new EditorWindow(vm);
        win.Show();
        if (auto) _ = vm.AutoEditAllAsync();
    }

    public IReadOnlyList<MediaItemViewModel>? ShowCull(CullViewModel vm)
    {
        new CullWindow(vm) { Owner = DialogService.Owner }.ShowDialog();
        return vm.Result;
    }
}
