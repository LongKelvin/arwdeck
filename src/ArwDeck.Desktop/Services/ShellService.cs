using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;

namespace ArwDeck.Services;

/// <summary>xdg-open / open / explorer, the clipboard, and unmounting a card (udisksctl / diskutil / Shell eject).</summary>
public sealed class ShellService : IShellService
{
    public void Reveal(string file)
    {
        if (OperatingSystem.IsWindows()) Start("explorer.exe", "/select,", file);
        else if (OperatingSystem.IsMacOS()) Start("open", "-R", file);
        else if (!TryDbusShowItem(file)) OpenFolder(Path.GetDirectoryName(file)!);
    }

    public void OpenFolder(string folder) => Open(folder);
    public void OpenUrl(string url) => Open(url);

    static void Open(string target)
    {
        if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        else Start(OperatingSystem.IsMacOS() ? "open" : "xdg-open", target);
    }

    /// <summary>Linux file managers (Nautilus, Dolphin, Nemo…) select the file through the FileManager1 D-Bus interface.</summary>
    static bool TryDbusShowItem(string file)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("dbus-send")
            {
                ArgumentList = { "--session", "--dest=org.freedesktop.FileManager1", "--type=method_call", "/org/freedesktop/FileManager1",
                                 "org.freedesktop.FileManager1.ShowItems", $"array:string:{new Uri(file).AbsoluteUri}", "string:" },
                UseShellExecute = false, RedirectStandardError = true,
            });
            if (p == null) return false;
            p.WaitForExit(2000);
            return p.HasExited && p.ExitCode == 0;
        }
        catch { return false; }
    }

    public void CopyText(string text)
    {
        if ((Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow is { } w &&
            TopLevel.GetTopLevel(w)?.Clipboard is { } clipboard)
            _ = clipboard.SetTextAsync(text);
    }

    public void Eject(string root)
    {
        if (OperatingSystem.IsWindows())
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application")!;
            dynamic shell = Activator.CreateInstance(shellType)!;
            shell.Namespace(17).ParseName(root).InvokeVerb("Eject");
            return;
        }
        var (exe, args) = OperatingSystem.IsMacOS()
            ? ("diskutil", new[] { "eject", root })
            : ("gio", new[] { "mount", "-e", root });
        using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardError = true })
                      ?? throw new InvalidOperationException($"{exe} not found");
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        if (p.ExitCode != 0) throw new InvalidOperationException(err.Trim().Length > 0 ? err.Trim() : $"{exe} failed ({p.ExitCode})");
    }

    static void Start(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        Process.Start(psi)?.Dispose();
    }
}
