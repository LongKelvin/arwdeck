namespace ArwDeck.Core;

public readonly record struct CopyProgress(int Done, int Total, string? CurrentName);

public sealed record CopyResult(int Copied, int Skipped, IReadOnlyList<string> Errors, bool Cancelled);

/// <summary>Copies original files off the card (skips files already there with the same size).</summary>
public sealed class FileCopier
{
    /// <summary>Files of the given shots worth copying (no sidecar XML, thumbnails or proxies).</summary>
    public static List<string> CopyableFiles(IEnumerable<MediaItem> items) =>
        items.SelectMany(i => i.Files)
             .Where(f => !f.EndsWith("M01.XML", StringComparison.OrdinalIgnoreCase) && !InFolder(f, "THMBNL") && !InFolder(f, "SUB"))
             .ToList();

    /// <summary>True when the file sits in a folder named <paramref name="folder"/> (either path separator).</summary>
    public static bool InFolder(string file, string folder) =>
        file.Contains($"\\{folder}\\", StringComparison.Ordinal) || file.Contains($"/{folder}/", StringComparison.Ordinal);

    public Task<CopyResult> CopyAsync(IReadOnlyList<string> files, string dest, IProgress<CopyProgress>? progress, CancellationToken ct) =>
        Task.Run(() =>
        {
            int copied = 0, skipped = 0, n = 0;
            var errors = new List<string>();
            foreach (var f in files)
            {
                if (ct.IsCancellationRequested) break;
                progress?.Report(new(n, files.Count, Path.GetFileName(f)));
                try
                {
                    var target = Path.Combine(dest, Path.GetFileName(f));
                    if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(f).Length) skipped++;
                    else
                    {
                        target = ExportNaming.UniquePath(target);
                        File.Copy(f, target);
                        File.SetLastWriteTime(target, File.GetLastWriteTime(f));
                        copied++;
                    }
                }
                catch (Exception ex) { errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
                n++;
                progress?.Report(new(n, files.Count, null));
            }
            return new CopyResult(copied, skipped, errors, ct.IsCancellationRequested);
        });

    /// <summary>Copies one original into a folder; returns the path (existing same-size copy is reused).</summary>
    public static string CopyOriginal(string src, string folder)
    {
        var dest = Path.Combine(folder, Path.GetFileName(src));
        if (File.Exists(dest) && new FileInfo(dest).Length == new FileInfo(src).Length) return dest; // already there
        dest = ExportNaming.UniquePath(dest);
        File.Copy(src, dest);
        File.SetLastWriteTime(dest, File.GetLastWriteTime(src));
        return dest;
    }
}
