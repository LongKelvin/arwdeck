using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SonyMediaManager.Services;

/// <summary>Watches for camera cards / card readers appearing and disappearing.</summary>
public interface IDriveMonitor
{
    IReadOnlyList<DriveInfo> Drives { get; }
    /// <summary>Raised on the UI thread when the set of cards changes (or on a forced refresh).</summary>
    event Action? DrivesChanged;
    /// <summary>While paused (busy, or a fixed folder is shown) changes are not reported; resuming re-checks.</summary>
    bool Paused { get; set; }
    void Start();
    void Refresh(bool force = false);
}

/// <summary>
/// Event driven: Windows broadcasts WM_DEVICECHANGE to top-level windows when a volume arrives or leaves, so the card
/// is only scanned for when something actually changed (the old 2 s poll touched the camera's file system constantly).
/// A slow fallback check covers readers that don't announce media changes.
/// </summary>
public sealed class DriveMonitor : IDriveMonitor, IDisposable
{
    const int WM_DEVICECHANGE = 0x0219, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;

    readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(700) }; // let the volume mount before reading it
    readonly DispatcherTimer _fallback = new() { Interval = TimeSpan.FromSeconds(15) };
    HwndSource? _window;
    string _signature = "";
    bool _paused;

    public DriveMonitor()
    {
        _settle.Tick += (_, _) => { _settle.Stop(); if (!Paused) Refresh(); };
        _fallback.Tick += (_, _) => { if (!Paused) Refresh(); };
    }

    public IReadOnlyList<DriveInfo> Drives { get; private set; } = [];
    public event Action? DrivesChanged;

    public bool Paused
    {
        get => _paused;
        set { if (_paused && !value) _settle.Start(); _paused = value; }
    }

    public void Start()
    {
        if (_window != null) return;
        // Hidden top-level window: broadcasts don't reach message-only windows.
        _window = new HwndSource(new HwndSourceParameters("SonyMediaManager.DeviceWatcher") { Width = 0, Height = 0, WindowStyle = 0 });
        _window.AddHook(WndProc);
        _fallback.Start();
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_DEVICECHANGE && (int)wParam is DBT_DEVICEARRIVAL or DBT_DEVICEREMOVECOMPLETE)
        {
            _settle.Stop();
            _settle.Start();
        }
        return IntPtr.Zero;
    }

    public void Refresh(bool force = false)
    {
        var drives = SonyCard.FindCards();
        var sig = string.Join("|", drives.Select(d => d.Name + d.VolumeLabel));
        Drives = drives;
        if (!force && sig == _signature) return;
        _signature = sig;
        DrivesChanged?.Invoke();
    }

    public void Dispose()
    {
        _settle.Stop();
        _fallback.Stop();
        _window?.Dispose();
    }
}
