using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SonyMediaManager.ViewModels;

/// <summary>Full-screen-ish viewer for photos and clips, with prev/next and delete.</summary>
public sealed partial class PreviewViewModel : ObservableObject
{
    readonly IReadOnlyList<MediaItemViewModel> _items;
    int _loadId;

    public PreviewViewModel(IReadOnlyList<MediaItemViewModel> items, int index)
    {
        _items = items;
        _index = Math.Max(0, index);
    }

    [ObservableProperty] int _index;
    [ObservableProperty] ImageSource? _photo;
    [ObservableProperty] Uri? _videoSource;
    [ObservableProperty] bool _isPlaying;
    [ObservableProperty] string _message = "";

    public MediaItemViewModel? Current => _items.Count == 0 ? null : _items[Index];
    public bool IsVideo => VideoSource != null;
    public bool CanDelete => Current?.Item.CanDelete == true;
    public string Title => Current is { } c ? $"{c.Name} — {Index + 1}/{_items.Count}" : "Preview";
    public string Subtitle => $"{Index + 1} of {_items.Count}";
    public string Caption => Current?.Item is { } i
        ? $"{i.Badge} · {i.Taken:yyyy-MM-dd HH:mm:ss} · {ByteSize.Format(i.TotalBytes)} · {string.Join(", ", i.Files.Select(Path.GetFileName))}"
        : "";

    /// <summary>Set when the user pressed Delete; the gallery performs the delete after the window closes.</summary>
    public MediaItemViewModel? DeleteRequested { get; private set; }
    public event Action? CloseRequested;

    partial void OnVideoSourceChanged(Uri? value) => OnPropertyChanged(nameof(IsVideo));

    public Task ShowCurrentAsync() => ShowAsync(Index);

    async Task ShowAsync(int index)
    {
        if (_items.Count == 0) return;
        Index = (index + _items.Count) % _items.Count;
        var vm = _items[Index];
        int id = ++_loadId;

        OnPropertyChanged(nameof(Current)); OnPropertyChanged(nameof(CanDelete)); OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle)); OnPropertyChanged(nameof(Caption));
        DeleteCommand.NotifyCanExecuteChanged();
        VideoSource = null;
        IsPlaying = false;
        Message = "";
        Photo = vm.Thumbnail; // instant low-res placeholder

        if (vm.Item.Kind == MediaKind.Photo)
        {
            var src = await Task.Run(() => WpfBitmaps.LoadPreview(vm.Item));
            if (id != _loadId) return;
            if (src != null) Photo = src;
            else Message = "Could not decode this image.";
        }
        else
        {
            VideoSource = new Uri(vm.Item.PrimaryFile);
            IsPlaying = true;
        }
    }

    [RelayCommand] Task Previous() => ShowAsync(Index - 1);
    [RelayCommand] Task Next() => ShowAsync(Index + 1);
    [RelayCommand] void TogglePlay() { if (IsVideo) IsPlaying = !IsPlaying; }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    void Delete()
    {
        DeleteRequested = Current;
        CloseRequested?.Invoke();
    }

    /// <summary>Video opened: drop the placeholder frame.</summary>
    public void OnMediaOpened() => Photo = null;

    public void OnMediaFailed(string error) =>
        Message = "Windows can't play this clip here (" + error + "). Use 'Copy to PC' and open it in a player.";
}
