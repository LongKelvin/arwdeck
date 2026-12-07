using Avalonia.Threading;

namespace ArwDeck.Services;

/// <summary>
/// Polls the mounted volumes every few seconds (no device broadcast on Linux / macOS that works everywhere without extra
/// dependencies). Reading the mount table is cheap; only volumes that look like a camera card are opened.
/// Windows: removable drives. Linux: mounts under /media, /run/media, /mnt. macOS: /Volumes.
/// </summary>
public sealed class DriveMonitor : IDriveMonitor, IDisposable
{
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(3) };
    string _signature = "";
    bool _paused, _busy;

    public DriveMonitor() => _poll.Tick += async (_, _) => { if (!Paused) await RefreshAsync(false); };

    public IReadOnlyList<DriveInfo> Drives { get; private set; } = [];
    public event Action? DrivesChanged;

    public bool Paused
    {
        get => _paused;
        set { bool resume = _paused && !value; _paused = value; if (resume) Refresh(); }
    }

    public void Start() => _poll.Start();

    public void Refresh(bool force = false) => _ = RefreshAsync(force);

    async Task RefreshAsync(bool force)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var drives = await Task.Run(FindCards); // a sleeping USB reader can stall the volume probe
            var sig = string.Join("|", drives.Select(d => d.Name + SafeLabel(d)));
            Drives = drives;
            if (!force && sig == _signature) return;
            _signature = sig;
            DrivesChanged?.Invoke();
        }
        finally { _busy = false; }
    }

    static string SafeLabel(DriveInfo d) { try { return d.VolumeLabel; } catch { return ""; } }

    /// <summary>Mounted volumes that look like a camera card.</summary>
    public static List<DriveInfo> FindCards()
    {
        var list = new List<DriveInfo>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!IsCandidate(d) || !d.IsReady) continue;
                if (SonyCard.LooksLikeSonyCard(d.RootDirectory.FullName)) list.Add(d);
            }
            catch { /* vanished, or no permission */ }
        }
        return list;
    }

    static bool IsCandidate(DriveInfo d)
    {
        if (OperatingSystem.IsWindows()) return d.DriveType == DriveType.Removable;
        var root = d.RootDirectory.FullName;
        if (OperatingSystem.IsMacOS()) return root.StartsWith("/Volumes/", StringComparison.Ordinal);
        return root.StartsWith("/media/", StringComparison.Ordinal) || root.StartsWith("/run/media/", StringComparison.Ordinal) ||
               root.StartsWith("/mnt/", StringComparison.Ordinal);
    }

    public void Dispose() => _poll.Stop();
}
