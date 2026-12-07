using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace ArwDeck.Services;

public sealed class WindowService(IServiceProvider services) : IWindowService
{
    SettingsWindow? _settings;

    public Task ShowAboutAsync() => DialogWindow.ShowModal(new AboutWindow(services.GetRequiredService<IShellService>()));

    public void ShowSettings()
    {
        if (_settings != null)
        {
            _settings.Activate();
            return;
        }
        var win = _settings = new SettingsWindow(services.GetRequiredService<SettingsViewModel>());
        win.Closed += (_, _) => _settings = null;
        if (DialogWindow.ActiveWindow is { IsVisible: true } owner) win.Show(owner); else win.Show();
    }

    public async Task<MediaItemViewModel?> ShowPreviewAsync(IReadOnlyList<MediaItemViewModel> items, int index)
    {
        var vm = ActivatorUtilities.CreateInstance<PreviewViewModel>(services, items, index);
        await DialogWindow.ShowModal(new PreviewWindow(vm));
        return vm.DeleteRequested;
    }

    public void ShowEditor(IReadOnlyList<MediaItemViewModel> photos, MediaItemViewModel? start, bool batch, bool auto = false, EditorTool tool = EditorTool.None)
    {
        var vm = services.GetRequiredService<EditorViewModel>();
        vm.StartTool = batch ? EditorTool.None : tool;
        vm.Load(photos, start, batch);
        new EditorWindow(vm).Show();
        if (auto) _ = vm.AutoEditAllAsync();
    }

    public async Task<IReadOnlyList<MediaItemViewModel>?> ShowCullAsync(CullViewModel vm)
    {
        await DialogWindow.ShowModal(new CullWindow(vm));
        return vm.Result;
    }
}
