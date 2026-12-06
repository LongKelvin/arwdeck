using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FluentDialogs.Models;

namespace SonyMediaManager;

/// <summary>Export settings UI, bound to an <see cref="ExportOptions"/>.</summary>
public sealed class ExportOptionsPanel : StackPanel
{
    public ExportOptions Options { get; }
    readonly StackPanel _jpegOnly;
    readonly TextBox _folder;
    readonly bool _darkText;

    public ExportOptionsPanel(ExportOptions options, bool darkText = false)
    {
        Options = options;
        _darkText = darkText; // inside FluentDialogs the theme provides the colours

        var format = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (f, label) in new[]
        {
            (ExportFormat.Jpeg, "JPEG"),
            (ExportFormat.Tiff, "TIFF (lossless, for further editing)"),
            (ExportFormat.Png, "PNG (lossless)"),
            (ExportFormat.OriginalsOnly, "Original files only (copy ARW / JPG, no edits)"),
        }) format.Items.Add(new ComboBoxItem { Content = label, Tag = f });
        format.SelectedItem = format.Items.Cast<ComboBoxItem>().First(i => (ExportFormat)i.Tag == options.Format);
        Children.Add(Label("Format"));
        Children.Add(format);

        _jpegOnly = new StackPanel();
        var qValue = new TextBlock { Text = options.JpegQuality.ToString(), HorizontalAlignment = HorizontalAlignment.Right };
        var qHead = new DockPanel();
        DockPanel.SetDock(qValue, Dock.Right);
        qHead.Children.Add(qValue);
        qHead.Children.Add(Label("JPEG quality"));
        var q = new Slider { Minimum = 70, Maximum = 100, Value = options.JpegQuality, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 0, 0, 6) };
        q.ValueChanged += (_, e) => { options.JpegQuality = (int)e.NewValue; qValue.Text = options.JpegQuality.ToString(); };
        var chroma = Check("Full colour resolution (4:4:4 — sharper reds/blues; camera uses 4:2:2)", options.FullChroma, v => options.FullChroma = v);
        _jpegOnly.Children.Add(qHead);
        _jpegOnly.Children.Add(q);
        _jpegOnly.Children.Add(chroma);
        Children.Add(_jpegOnly);

        var size = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (px, label) in new[] { (0, "Original (6000 px)"), (3840, "3840 px (4K)"), (2560, "2560 px"), (2048, "2048 px (web)"), (1080, "1080 px (social)") })
            size.Items.Add(new ComboBoxItem { Content = label, Tag = px });
        size.SelectedItem = size.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == options.LongSide) ?? size.Items[0];
        size.SelectionChanged += (_, _) => options.LongSide = (int)((ComboBoxItem)size.SelectedItem).Tag;
        Children.Add(Label("Long side"));
        Children.Add(size);

        Children.Add(Check("Also copy the original RAW (.ARW)", options.CopyOriginalRaw, v => options.CopyOriginalRaw = v));
        Children.Add(Check("Also copy the original camera JPG", options.CopyOriginalJpeg, v => options.CopyOriginalJpeg = v));

        Children.Add(Label("Folder"));
        var browse = new Button { Content = "Browse…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };
        _folder = new TextBox { Text = options.Folder, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(4, 3, 4, 3) };
        _folder.TextChanged += (_, _) => options.Folder = _folder.Text.Trim();
        browse.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Export to…", InitialDirectory = Directory.Exists(options.Folder) ? options.Folder : null };
            if (dlg.ShowDialog(Window.GetWindow(this)) == true) _folder.Text = dlg.FolderName;
        };
        var row = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(_folder);
        Children.Add(row);

        format.SelectionChanged += (_, _) =>
        {
            options.Format = (ExportFormat)((ComboBoxItem)format.SelectedItem).Tag;
            UpdateVisibility(size);
        };
        UpdateVisibility(size);
    }

    void UpdateVisibility(ComboBox size)
    {
        _jpegOnly.Visibility = Options.Format == ExportFormat.Jpeg ? Visibility.Visible : Visibility.Collapsed;
        size.IsEnabled = Options.Format != ExportFormat.OriginalsOnly;
    }

    TextBlock Label(string t)
    {
        var tb = new TextBlock { Text = t, FontSize = 12, Margin = new Thickness(0, 6, 0, 4) };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return tb;
    }

    CheckBox Check(string text, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = value, Margin = new Thickness(0, 2, 0, 6) };
        cb.Checked += (_, _) => set(true);
        cb.Unchecked += (_, _) => set(false);
        return cb;
    }

    /// <summary>Asks for export options in a Fluent dialog. Returns null when cancelled.</summary>
    public static async Task<ExportOptions?> AskAsync(Window owner, string title, string message)
    {
        var opts = JsonSettingsStore.Instance.Current.Export.Clone();
        var panel = new ExportOptionsPanel(opts);
        var result = await App.Dialogs.ShowAsync(new FluentMessageBoxOptions
        {
            Owner = owner,
            Title = title,
            Message = message,
            Content = panel,
            ContentWidth = 460,
            Buttons = FluentDialogs.Enums.MessageBoxButtons.OKCancel,
        });
        if (result != MessageBoxResult.OK) return null;
        if (string.IsNullOrWhiteSpace(opts.Folder)) return null;
        JsonSettingsStore.Instance.Current.Export = opts.Clone(); JsonSettingsStore.Instance.Save();
        return opts;
    }
}
