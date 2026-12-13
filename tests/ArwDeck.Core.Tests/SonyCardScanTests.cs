using ArwDeck.Core;
using Xunit;

namespace ArwDeck.Core.Tests;

/// <summary>A temporary folder tree to scan, deleted after the test.</summary>
public sealed class ScanFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("arwdeck-scan-").FullName;

    /// <summary>Creates a subfolder (relative path) and returns its full path.</summary>
    public string Dir(string relative)
    {
        var path = System.IO.Path.Combine([Path, .. relative.Split('/')]);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Writes a small file inside <paramref name="dir"/> (created if needed) and returns its full path.</summary>
    public string File(string dir, string name)
    {
        Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, name);
        System.IO.File.WriteAllBytes(path, new byte[16]);
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch { }
    }
}

public class SonyCardPlainFolderScanTests
{
    static SonyCard Scan(ScanFolder folder) => new SonyCard(folder.Path);

    [Fact]
    public void Same_name_in_different_subfolders_stays_two_items_with_relative_keys()
    {
        using var dir = new ScanFolder();
        dir.File(dir.Dir("trip-a"), "DSC01234.JPG");
        dir.File(dir.Dir("trip-b"), "DSC01234.JPG");
        dir.File(dir.Path, "DSC01234.JPG"); // top level keeps its plain name as the key

        var items = Scan(dir).Scan(null, TestContext.Current.CancellationToken);

        Assert.Equal(3, items.Count);
        Assert.Equal(new[] { "DSC01234", "trip-a/DSC01234", "trip-b/DSC01234" },
            items.Select(i => i.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(items, i =>
        {
            Assert.Equal("DSC01234", i.DisplayName);
            Assert.Single(i.Files);
        });
    }

    [Fact]
    public void Raw_and_jpeg_with_the_same_name_pair_only_within_the_same_folder()
    {
        using var dir = new ScanFolder();
        dir.File(dir.Path, "DSC00001.JPG");
        dir.File(dir.Path, "DSC00001.ARW");
        dir.File(dir.Dir("sub"), "DSC00002.JPG");
        dir.File(dir.Dir("other"), "DSC00002.ARW"); // different folder: no pairing

        var items = Scan(dir).Scan(null, TestContext.Current.CancellationToken);

        var paired = Assert.Single(items, i => i.DisplayName == "DSC00001");
        Assert.Equal(2, paired.Files.Count);
        Assert.True(paired.HasRaw && paired.HasJpeg);
        Assert.Equal("RAW+JPG", paired.Badge);
        Assert.Equal(paired.PrimaryFile, paired.JpegFile); // JPG is the preview

        var jpgAlone = Assert.Single(items, i => i.DisplayName == "DSC00002" && i.HasJpeg && !i.HasRaw);
        var rawAlone = Assert.Single(items, i => i.DisplayName == "DSC00002" && i.HasRaw && !i.HasJpeg);
        Assert.Equal(2, items.Count(i => i.DisplayName == "DSC00002"));
        Assert.NotEqual(jpgAlone.Key, rawAlone.Key);
    }

    [Fact]
    public void Videos_are_found_recursively_with_relative_keys()
    {
        using var dir = new ScanFolder();
        dir.File(dir.Path, "C0001.MP4");
        dir.File(dir.Dir("clips"), "C0002.MOV");
        dir.File(dir.Dir("clips/deep"), "C0003.MTS");
        dir.File(dir.Path, "notes.txt"); // not media

        var items = Scan(dir).Scan(null, TestContext.Current.CancellationToken);

        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.Equal(MediaKind.Video, i.Kind));
        Assert.Equal(new[] { "C0001.MP4", "clips/C0002.MOV", "clips/deep/C0003.MTS" },
            items.Select(i => i.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(new[] { "C0001", "C0002", "C0003" },
            items.Select(i => i.DisplayName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void Excluded_directories_are_not_descended_into()
    {
        using var dir = new ScanFolder();
        dir.File(dir.Dir(".git"), "IMG.JPG");
        dir.File(dir.Dir("$RECYCLE.BIN"), "IMG.JPG");
        dir.File(dir.Dir("System Volume Information"), "IMG.JPG");
        dir.File(dir.Dir(".git/deeper/nested"), "IMG.JPG");
        dir.File(dir.Dir("photos"), "IMG.JPG"); // ordinary folder: still scanned

        var items = Scan(dir).Scan(null, TestContext.Current.CancellationToken);

        var item = Assert.Single(items);
        Assert.Equal("photos/IMG", item.Key);
    }

    [Fact]
    public void Hidden_and_system_files_are_skipped()
    {
        if (!OperatingSystem.IsWindows()) return; // file attributes are a Windows concept here
        using var dir = new ScanFolder();
        var hidden = dir.File(dir.Path, "HIDDEN.JPG");
        var system = dir.File(dir.Path, "SYSTEM.JPG");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        File.SetAttributes(system, FileAttributes.Hidden | FileAttributes.System);
        dir.File(dir.Path, "VISIBLE.JPG");

        try
        {
            var items = Scan(dir).Scan(null, TestContext.Current.CancellationToken);
            var item = Assert.Single(items);
            Assert.Equal("VISIBLE", item.DisplayName);
        }
        finally
        {
            File.SetAttributes(hidden, FileAttributes.Normal);
            File.SetAttributes(system, FileAttributes.Normal);
        }
    }

    [Fact]
    public void Already_cancelled_token_throws()
    {
        using var dir = new ScanFolder();
        dir.File(dir.Path, "DSC00001.JPG");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => Scan(dir).Scan(null, cts.Token));
    }

    [Fact]
    public void Cancelling_from_the_progress_callback_stops_the_scan()
    {
        using var dir = new ScanFolder();
        for (int i = 0; i < 600; i++) dir.File(dir.Path, $"DSC{i:D5}.JPG"); // more than one 256-file progress step
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(_ => cts.Cancel()); // Progress<T> would post the callback too late

        Assert.Throws<OperationCanceledException>(() => Scan(dir).Scan(progress, cts.Token));
    }

    /// <summary>Reports synchronously, so cancelling from the callback happens during the scan.</summary>
    sealed class SyncProgress(Action<int> onReport) : IProgress<int>
    {
        public void Report(int value) => onReport(value);
    }
}
