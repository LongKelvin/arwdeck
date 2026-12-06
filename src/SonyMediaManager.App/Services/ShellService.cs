using System.Diagnostics;
using System.Windows;

namespace SonyMediaManager.Services;

/// <summary>Explorer, browser, clipboard and drive eject.</summary>
public interface IShellService
{
    void Reveal(string file);
    void OpenFolder(string folder);
    void OpenUrl(string url);
    void CopyText(string text);
    /// <summary>Asks Windows to eject the drive holding <paramref name="root"/>. Throws on failure.</summary>
    void Eject(string root);
}

public sealed class ShellService : IShellService
{
    public void Reveal(string file) => Process.Start("explorer.exe", $"/select,\"{file}\"");
    public void OpenFolder(string folder) => Process.Start("explorer.exe", $"\"{folder}\"");
    public void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    public void CopyText(string text) => Clipboard.SetText(text);

    public void Eject(string root)
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application")!;
        dynamic shell = Activator.CreateInstance(shellType)!;
        shell.Namespace(17).ParseName(root).InvokeVerb("Eject");
    }
}
