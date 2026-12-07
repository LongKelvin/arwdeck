using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ArwDeck.Views;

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
        Closed += (_, _) => { _timer.Stop(); Video.Close(); vm.PropertyChanged -= Vm_PropertyChanged; vm.Dispose(); };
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
        _vm.OnMediaOpened(Video.NaturalDuration.HasTimeSpan ? Video.NaturalDuration.TimeSpan : null, Video.NaturalVideoWidth, Video.NaturalVideoHeight);
        if (Video.NaturalDuration.HasTimeSpan) Seek.Maximum = Video.NaturalDuration.TimeSpan.TotalSeconds;
        _timer.Start();
    }

    void Video_MediaFailed(object? sender, ExceptionRoutedEventArgs e) => _vm.OnMediaFailed(e.ErrorException.Message);

    void Seek_DragStarted(object sender, MouseButtonEventArgs e) => _seeking = true;
    void Seek_DragCompleted(object sender, MouseButtonEventArgs e) =>
        Dispatcher.BeginInvoke(() => { Video.Position = TimeSpan.FromSeconds(Seek.Value); _seeking = false; }, DispatcherPriority.Input);

    /// <summary>Letter shortcuts (KeyBinding can't take a letter without a modifier); Esc closes the panel first, then the window.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // Edit panel open: rotate / flip / crop / zoom / undo keys, same as the editor window (Esc closes the crop box first)
        if (_vm.IsEdit && _vm.Editor != null && EditorShortcuts.Handle(e, _vm.Editor)) return;

        bool typing = e.OriginalSource is System.Windows.Controls.TextBox or System.Windows.Controls.ComboBox;
        if (!typing && Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.E: if (_vm.ToggleEditCommand.CanExecute(null)) _vm.ToggleEditCommand.Execute(null); e.Handled = true; break;
                case Key.I: _vm.ToggleInfoCommand.Execute(null); e.Handled = true; break;
                case Key.OemBackslash or Key.Oem5 when _vm.IsEdit && _vm.Editor != null: if (!e.IsRepeat) _vm.Editor.IsComparing = true; e.Handled = true; break;
            }
        }
        if (e.Key == Key.Escape)
        {
            if (_vm.IsPanelOpen) _vm.ClosePanelCommand.Execute(null); else Close();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (e.Key is Key.OemBackslash or Key.Oem5 && _vm.Editor != null) _vm.Editor.IsComparing = false;
        base.OnPreviewKeyUp(e);
    }
}
