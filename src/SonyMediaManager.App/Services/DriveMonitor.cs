using System.IO;
using System.Windows.Threading;

namespace SonyMediaManager.Services;

/// <summary>Watches for camera cards / card readers appearing and disappearing.</summary>
public interface IDriveMonitor
{
    IReadOnlyList<DriveInfo> Drives { get; }
    /// <summary>Raised on the UI thread when the set of cards changes (or on a forced refresh).</summary>
    event Action? DrivesChanged;
    /// <summary>While paused (busy, or a fixed folder is shown) no polling happens.</summary>
    bool Paused { get; set; }
    void Start();
    void Refresh(bool force = false);
}

/// <summary>Polls every 2 s; cheap (only drive letters + labels are compared).</summary>
public sealed class PollingDriveMonitor : IDriveMonitor
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    string _signature = "";

    public PollingDriveMonitor() => _timer.Tick += (_, _) => { if (!Paused) Refresh(); };

    public IReadOnlyList<DriveInfo> Drives { get; private set; } = [];
    public event Action? DrivesChanged;
    public bool Paused { get; set; }

    public void Start() => _timer.Start();

    public void Refresh(bool force = false)
    {
        var drives = SonyCard.FindCards();
        var sig = string.Join("|", drives.Select(d => d.Name + d.VolumeLabel));
        Drives = drives;
        if (!force && sig == _signature) return;
        _signature = sig;
        DrivesChanged?.Invoke();
    }
}
