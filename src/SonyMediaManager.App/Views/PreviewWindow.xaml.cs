using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace SonyMediaManager.Views;

/// <summary>Preview view. The code here only drives the MediaElement (it has no bindable play state).</summary>
public partial class PreviewWindow : Theming.ChromeWindow
{
    readonly PreviewViewModel _vm;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    bool _seeking;

    public PreviewWindow(PreviewViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        vm.PropertyChanged += Vm_PropertyChanged;
        vm.CloseRequested += Close;
        _timer.Tick += (_, _) =>
        {
            if (_seeking || !Video.NaturalDuration.HasTimeSpan) return;
            Seek.Value = Video.Position.TotalSeconds;
            TimeText.Text = $"{Video.Position:mm\\:ss} / {Video.NaturalDuration.TimeSpan:mm\\:ss}";
        };
        Loaded += async (_, _) => await vm.ShowCurrentAsync();
        Closed += (_, _) => { _timer.Stop(); Video.Close(); vm.PropertyChanged -= Vm_PropertyChanged; };
    }

    void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PreviewViewModel.VideoSource):
                Video.Stop(); Video.Close(); _timer.Stop();
                if (_vm.VideoSource is { } uri) { Video.Source = uri; Video.Play(); }
                break;
            case nameof(PreviewViewModel.IsPlaying) when _vm.IsVideo:
                if (_vm.IsPlaying) Video.Play(); else Video.Pause();
                break;
        }
    }

    void Video_MediaOpened(object sender, RoutedEventArgs e)
    {
        _vm.OnMediaOpened();
        if (Video.NaturalDuration.HasTimeSpan) Seek.Maximum = Video.NaturalDuration.TimeSpan.TotalSeconds;
        _timer.Start();
    }

    void Video_MediaFailed(object? sender, ExceptionRoutedEventArgs e) => _vm.OnMediaFailed(e.ErrorException.Message);

    void Seek_DragStarted(object sender, MouseButtonEventArgs e) => _seeking = true;
    void Seek_DragCompleted(object sender, MouseButtonEventArgs e) =>
        Dispatcher.BeginInvoke(() => { Video.Position = TimeSpan.FromSeconds(Seek.Value); _seeking = false; }, DispatcherPriority.Input);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        base.OnKeyDown(e);
    }
}
