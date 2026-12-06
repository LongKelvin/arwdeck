using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using A6400MediaManager.Core;

namespace A6400MediaManager;

public partial class PreviewWindow : Theming.ChromeWindow
{
    readonly List<ItemViewModel> _items;
    int _index;
    int _loadId;
    bool _playing, _seeking;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    /// <summary>Set when the user pressed Delete; the main window performs the delete.</summary>
    public ItemViewModel? DeleteRequested { get; private set; }

    public PreviewWindow(List<ItemViewModel> items, int index)
    {
        InitializeComponent();
        _items = items;
        _index = Math.Max(0, index);
        _timer.Tick += (_, _) =>
        {
            if (_seeking || !Video.NaturalDuration.HasTimeSpan) return;
            Seek.Value = Video.Position.TotalSeconds;
            TimeText.Text = $"{Video.Position:mm\\:ss} / {Video.NaturalDuration.TimeSpan:mm\\:ss}";
        };
        Loaded += (_, _) => Show(_index);
        Closed += (_, _) => { _timer.Stop(); Video.Close(); };
    }

    async void Show(int index)
    {
        if (_items.Count == 0) return;
        _index = (index + _items.Count) % _items.Count;
        var vm = _items[_index];
        var item = vm.Item;
        int id = ++_loadId;

        Video.Stop(); Video.Close(); _timer.Stop();
        Video.Visibility = Visibility.Collapsed;
        VideoControls.Visibility = Visibility.Collapsed;
        Photo.Source = vm.Thumbnail; // instant low-res placeholder
        Message.Text = "";
        DeleteBtn.IsEnabled = item.CanDelete;
        Title = $"{item.DisplayName} — {_index + 1}/{_items.Count}";
        Bar.Title = item.DisplayName;
        Bar.Subtitle = $"{_index + 1} of {_items.Count}";
        Caption.Text = $"{item.Badge} · {item.Taken:yyyy-MM-dd HH:mm:ss} · {ItemViewModel.FormatSize(item.TotalBytes)} · " +
                       string.Join(", ", item.Files.Select(Path.GetFileName));

        if (item.Kind == MediaKind.Photo)
        {
            var src = await Task.Run(() => LoadFull(item));
            if (id != _loadId) return;
            if (src != null) Photo.Source = src;
            else Message.Text = "Could not decode this image.";
        }
        else
        {
            Photo.Source = vm.Thumbnail;
            Video.Visibility = Visibility.Visible;
            VideoControls.Visibility = Visibility.Visible;
            Video.Source = new Uri(item.PrimaryFile);
            Video.Play();
            _playing = true;
            PlayBtn.Content = "❚❚";
        }
    }

    static BitmapSource? LoadFull(MediaItem item)
    {
        try
        {
            var jpg = item.Files.FirstOrDefault(MediaItem.IsJpeg);
            if (jpg != null)
            {
                EmbeddedJpeg.Thumbnail(jpg, out var orientation); // only reads the EXIF header
                return ItemViewModel.Orient(ItemViewModel.DecodeFile(jpg, 2560), orientation);
            }
            var raw = item.Files.FirstOrDefault(f => f.EndsWith(".ARW", StringComparison.OrdinalIgnoreCase));
            if (raw != null)
            {
                var bytes = EmbeddedJpeg.LargestPreview(raw, out var orientation);
                if (bytes != null) return ItemViewModel.Orient(ItemViewModel.Decode(bytes, 2560), orientation);
            }
        }
        catch { }
        return null;
    }

    void Video_MediaOpened(object sender, RoutedEventArgs e)
    {
        Photo.Source = null;
        if (Video.NaturalDuration.HasTimeSpan) Seek.Maximum = Video.NaturalDuration.TimeSpan.TotalSeconds;
        _timer.Start();
    }

    void Video_MediaFailed(object? sender, ExceptionRoutedEventArgs e) =>
        Message.Text = "Windows can't play this clip here (" + e.ErrorException.Message + "). Use 'Copy to PC' and open it in a player.";

    void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_playing) Video.Pause(); else Video.Play();
        _playing = !_playing;
        PlayBtn.Content = _playing ? "❚❚" : "▶";
    }

    void Seek_DragStarted(object sender, MouseButtonEventArgs e) => _seeking = true;
    void Seek_DragCompleted(object sender, MouseButtonEventArgs e)
    {
        Dispatcher.BeginInvoke(() => { Video.Position = TimeSpan.FromSeconds(Seek.Value); _seeking = false; }, DispatcherPriority.Input);
    }

    void Prev_Click(object sender, RoutedEventArgs e) => Show(_index - 1);
    void Next_Click(object sender, RoutedEventArgs e) => Show(_index + 1);

    void Delete_Click(object sender, RoutedEventArgs e)
    {
        DeleteRequested = _items[_index];
        Close();
    }

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left: Show(_index - 1); e.Handled = true; break;
            case Key.Right: Show(_index + 1); e.Handled = true; break;
            case Key.Escape: Close(); break;
            case Key.Space when VideoControls.Visibility == Visibility.Visible: Play_Click(sender, e); e.Handled = true; break;
            case Key.Delete when DeleteBtn.IsEnabled: Delete_Click(sender, e); break;
        }
    }
}
