using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ArwDeck.Services;

/// <summary>One button of a <see cref="DialogWindow"/>. Class: "" (secondary), "primary" or "danger".</summary>
public sealed record DialogButton(string Id, string Text, string Class = "", bool IsDefault = false, bool IsCancel = false);

/// <summary>
/// The app's message box: title, message, optional content, a row of buttons. Built in code (no XAML) and styled by the
/// app's tokens, so every dialog looks the same on Linux, macOS and Windows. Returns the id of the button pressed (null = closed).
/// </summary>
public sealed class DialogWindow : Window
{
    string? _result;

    DialogWindow(string title, string message, Control? content, IReadOnlyList<DialogButton> buttons, double width)
    {
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(BackgroundProperty, this.GetResourceObservable("RaisedBrush"));

        var stack = new StackPanel { Margin = new Thickness(24, 20, 24, 20), Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(message))
        {
            var msg = new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            msg.Bind(SelectableTextBlock.ForegroundProperty, msg.GetResourceObservable("MutedBrush"));
            stack.Children.Add(msg);
        }
        if (content != null) stack.Children.Add(content);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var b in buttons)
        {
            var btn = new Button { Content = b.Text, IsDefault = b.IsDefault, IsCancel = b.IsCancel, MinWidth = 90 };
            if (b.Class.Length > 0) btn.Classes.Add(b.Class);
            btn.Click += (_, _) => { _result = b.Id; Close(); };
            row.Children.Add(btn);
            if (b.IsDefault) Opened += (_, _) => btn.Focus();
        }
        stack.Children.Add(row);
        Content = stack;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { _result = null; Close(); } };
    }

    /// <summary>The window dialogs belong to: the active one, else the main window.</summary>
    public static Window? ActiveWindow
    {
        get
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime d) return null;
            return d.Windows.FirstOrDefault(w => w.IsActive) ?? d.MainWindow;
        }
    }

    public static async Task<string?> ShowAsync(string title, string message, IReadOnlyList<DialogButton> buttons, Control? content = null, double width = 460)
    {
        var w = new DialogWindow(title, message, content, buttons, width);
        await ShowModal(w);
        return w._result;
    }

    /// <summary>Modal to the active window when there is one, else a plain window awaited until it closes.</summary>
    public static Task ShowModal(Window w)
    {
        if (ActiveWindow is { IsVisible: true } owner && owner != w) return w.ShowDialog(owner);
        var tcs = new TaskCompletionSource();
        w.Closed += (_, _) => tcs.TrySetResult();
        w.Show();
        return tcs.Task;
    }
}

/// <summary>Progress dialog: bar, message, current file, optional Cancel. Closing it with the window button cancels.</summary>
public sealed class ProgressWindow : Window, IProgressController
{
    readonly CancellationTokenSource _cts = new();
    readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 100, Height = 6 };
    readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _detail = new() { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
    bool _closing;

    public ProgressWindow(string title, string message, bool cancellable)
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(BackgroundProperty, this.GetResourceObservable("RaisedBrush"));
        _detail.Bind(TextBlock.ForegroundProperty, _detail.GetResourceObservable("MutedBrush"));
        _message.Text = message;
        _bar.IsIndeterminate = true;

        var stack = new StackPanel { Margin = new Thickness(24, 20, 24, 20), Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(_message);
        stack.Children.Add(_bar);
        stack.Children.Add(_detail);
        if (cancellable)
        {
            var cancel = new Button { Content = "Cancel", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 90 };
            cancel.Click += (_, _) => { _cts.Cancel(); cancel.IsEnabled = false; _message.Text = "Stopping…"; };
            stack.Children.Add(cancel);
        }
        Content = stack;
        Closing += (_, e) =>
        {
            if (_closing) return;
            e.Cancel = true;                 // the work decides when the dialog goes away
            if (cancellable) _cts.Cancel();
        };
    }

    public CancellationToken CancellationToken => _cts.Token;

    public void Report(double percent, string? message = null)
    {
        _bar.IsIndeterminate = false;
        _bar.Value = percent;
        if (message != null) _message.Text = message;
    }

    public void SetDetail(string detail) => _detail.Text = detail;

    public Task CloseAsync()
    {
        _closing = true;
        Close();
        return Task.CompletedTask;
    }
}
