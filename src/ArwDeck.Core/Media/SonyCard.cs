using System.IO;
using System.Text;
using System.Xml.Linq;

namespace ArwDeck.Core;

public enum MediaKind { Photo, Video, AvchdVideo }

/// <summary>
/// One shot as the camera sees it. A RAW+JPEG shot is a single item with two files,
/// an XAVC S clip is one item with its MP4 + sidecar XML + thumbnail + proxy.
/// </summary>
public sealed class MediaItem
{
    public required string Key { get; init; }            // e.g. DCIM/100MSDCF/DSC01234 or CLIP/C0001
    public required string DisplayName { get; init; }    // DSC01234 or C0001
    public required MediaKind Kind { get; init; }
    public List<string> Files { get; } = new();          // every file belonging to this shot (absolute paths)
    public string? ThumbnailSource { get; set; }         // JPG / ARW / THMBNL jpg
    public string PrimaryFile { get; set; } = "";        // file opened in the preview
    public DateTime Taken { get; set; }
    /// <summary>Size of all files, captured once during the scan (no disk access afterwards).</summary>
    public long TotalBytes { get; set; }

    public string? RawFile => Files.FirstOrDefault(f => f.EndsWith(".ARW", StringComparison.OrdinalIgnoreCase));
    public string? JpegFile => Files.FirstOrDefault(IsJpeg);
    public bool HasRaw => RawFile != null;
    public bool HasJpeg => JpegFile != null;
    public bool CanDelete => Kind != MediaKind.AvchdVideo;

    public string Badge => Kind switch
    {
        MediaKind.Video => Path.GetExtension(PrimaryFile).TrimStart('.').ToUpperInvariant() is { Length: > 0 } ext ? ext : "MP4",
        MediaKind.AvchdVideo => "AVCHD",
        _ => HasRaw && HasJpeg ? "RAW+JPG" : HasRaw ? "RAW" : "JPG",
    };

    public static bool IsJpeg(string f) =>
        f.EndsWith(".JPG", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".JPEG", StringComparison.OrdinalIgnoreCase);
}

public sealed class DeleteResult
{
    public int ItemsDeleted;
    public int FilesDeleted;
    public bool StillsDeleted;
    public bool MediaProUpdated;
    public bool PhotoDatabaseReset;
    public string? BackupFolder;
    public List<string> Errors { get; } = new();
}

/// <summary>
/// Reads and edits a Sony a6400 memory card (camera in "Mass Storage" USB mode, or a card reader).
///
/// Card layout written by the a6400:
///   DCIM/1xxMSDCF/DSCxxxxx.JPG|ARW       stills
///   AVF_INFO/AVIN0001.BNP|INP|INT, PRV00001.BIN   still-image database (proprietary binary)
///   PRIVATE/M4ROOT/MEDIAPRO.XML          XAVC S clip index (plain XML)
///   PRIVATE/M4ROOT/CLIP/C0001.MP4 + C0001M01.XML
///   PRIVATE/M4ROOT/THMBNL/C0001T01.JPG
///   PRIVATE/M4ROOT/SUB/C0001S03.MP4      proxy (if enabled)
///   PRIVATE/AVCHD/BDMV/...               AVCHD (binary playlists, view only here)
///
/// Deleting a file in Explorer leaves its entry in MEDIAPRO.XML / AVF_INFO, which is exactly
/// what makes the camera show "?" / unknown / error items in playback.
/// </summary>
public sealed class SonyCard
{
    public string Root { get; }
    /// <summary>
    /// True for a card (or card copy) with DCIM / PRIVATE / AVF_INFO. False for any other folder:
    /// it is shown like Explorer shows it (all subfolders included), and deleting only removes the files themselves.
    /// </summary>
    public bool IsCameraCard { get; }
    public SonyCard(string root) { Root = root; IsCameraCard = LooksLikeSonyCard(root); }

    public string DcimDir => Path.Combine(Root, "DCIM");
    public string AvfInfoDir => Path.Combine(Root, "AVF_INFO");
    public string M4Root => Path.Combine(Root, "PRIVATE", "M4ROOT");
    public string MediaProXml => Path.Combine(M4Root, "MEDIAPRO.XML");
    public string AvchdStreamDir => Path.Combine(Root, "PRIVATE", "AVCHD", "BDMV", "STREAM");

    public static bool LooksLikeSonyCard(string root) =>
        Directory.Exists(Path.Combine(root, "DCIM")) ||
        Directory.Exists(Path.Combine(root, "PRIVATE", "M4ROOT")) ||
        Directory.Exists(Path.Combine(root, "AVF_INFO"));

    /// <summary>All ready removable drives that look like a camera card.</summary>
    public static List<DriveInfo> FindCards()
    {
        var list = new List<DriveInfo>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Removable || !d.IsReady) continue;
                if (LooksLikeSonyCard(d.RootDirectory.FullName)) list.Add(d);
            }
            catch { /* drive vanished */ }
        }
        return list;
    }

    // ---------------------------------------------------------------- scanning

    /// <param name="progress">Updates while scanning: file counts for plain folders, item counts per phase for cards, then the final total (callers marshal it to their own thread).</param>
    /// <param name="ct">Checked between directory listings, so switching card or folder stops a scan of a big card quickly.</param>
    public List<MediaItem> Scan(IProgress<int>? progress = null, CancellationToken ct = default)
    {
        if (!IsCameraCard) return ScanPlainFolder(progress, ct);

        // One directory listing per folder; FileInfo from enumeration already carries size + time,
        // so the scan never touches individual files (that is what made big cards slow over USB).
        var items = new List<MediaItem>();

        if (Directory.Exists(DcimDir))
        {
            foreach (var folder in new DirectoryInfo(DcimDir).EnumerateDirectories())
            {
                ct.ThrowIfCancellationRequested();
                var groups = folder.EnumerateFiles()
                    .Where(f => IsStillExt(f.Extension))
                    .GroupBy(f => Path.GetFileNameWithoutExtension(f.Name), StringComparer.OrdinalIgnoreCase);
                foreach (var g in groups)
                {
                    var files = g.OrderBy(f => f.Name).ToList();
                    var item = new MediaItem
                    {
                        Key = Path.GetRelativePath(Root, Path.Combine(folder.FullName, g.Key)).Replace('\\', '/'),
                        DisplayName = g.Key,
                        Kind = MediaKind.Photo,
                        TotalBytes = files.Sum(f => f.Length),
                    };
                    item.Files.AddRange(files.Select(f => f.FullName));
                    var jpg = files.FirstOrDefault(f => MediaItem.IsJpeg(f.Name));
                    var raw = files.FirstOrDefault(f => f.Extension.Equals(".ARW", StringComparison.OrdinalIgnoreCase));
                    var primary = jpg ?? raw ?? files[0];
                    item.PrimaryFile = primary.FullName;
                    item.ThumbnailSource = primary.FullName;
                    item.Taken = primary.LastWriteTime;
                    items.Add(item);
                }
                progress?.Report(items.Count);
            }
        }

        ct.ThrowIfCancellationRequested();
        var clipDir = Path.Combine(M4Root, "CLIP");
        if (Directory.Exists(clipDir))
        {
            var thumbs = Dir(Path.Combine(M4Root, "THMBNL"));
            var subs = Dir(Path.Combine(M4Root, "SUB"));
            var clipFiles = Dir(clipDir);
            foreach (var mp4 in clipFiles.Values.Where(f => f.Extension.Equals(".MP4", StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetFileNameWithoutExtension(mp4.Name);
                var parts = new List<FileInfo> { mp4 };
                if (clipFiles.TryGetValue(name + "M01.XML", out var xml)) parts.Add(xml);
                if (thumbs.TryGetValue(name + "T01.JPG", out var th)) parts.Add(th);
                parts.AddRange(subs.Values.Where(s => s.Name.StartsWith(name + "S", StringComparison.OrdinalIgnoreCase)));
                var item = new MediaItem { Key = "CLIP/" + name, DisplayName = name, Kind = MediaKind.Video, TotalBytes = parts.Sum(p => p.Length) };
                item.Files.AddRange(parts.Select(p => p.FullName));
                item.PrimaryFile = mp4.FullName;
                item.ThumbnailSource = th?.FullName;
                item.Taken = mp4.LastWriteTime;
                items.Add(item);
            }
            progress?.Report(items.Count);
        }

        ct.ThrowIfCancellationRequested();
        if (Directory.Exists(AvchdStreamDir))
        {
            foreach (var mts in new DirectoryInfo(AvchdStreamDir).EnumerateFiles("*.MTS"))
            {
                var name = Path.GetFileNameWithoutExtension(mts.Name);
                var item = new MediaItem { Key = "AVCHD/" + name, DisplayName = name, Kind = MediaKind.AvchdVideo, TotalBytes = mts.Length };
                item.Files.Add(mts.FullName);
                item.PrimaryFile = mts.FullName;
                item.Taken = mts.LastWriteTime;
                items.Add(item);
            }
        }

        return items.OrderByDescending(i => i.Taken).ThenByDescending(i => i.DisplayName).ToList();
    }

    static Dictionary<string, FileInfo> Dir(string path) =>
        Directory.Exists(path)
            ? new DirectoryInfo(path).EnumerateFiles().ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Every file the camera writes for one XAVC S clip.</summary>
    public IEnumerable<string> ClipCompanionFiles(string clipName)
    {
        yield return Path.Combine(M4Root, "CLIP", clipName + ".MP4");
        yield return Path.Combine(M4Root, "CLIP", clipName + "M01.XML");
        yield return Path.Combine(M4Root, "THMBNL", clipName + "T01.JPG");
        var sub = Path.Combine(M4Root, "SUB");
        if (Directory.Exists(sub))
            foreach (var f in Directory.EnumerateFiles(sub, clipName + "S*.*")) yield return f;
    }

    static bool IsStillExt(string ext) => ext.ToUpperInvariant() is ".JPG" or ".JPEG" or ".ARW" or ".HIF" or ".HEIF";
    static bool IsVideoExt(string ext) => ext.ToUpperInvariant() is ".MP4" or ".MOV" or ".MTS" or ".M2TS" or ".AVI";

    /// <summary>Directory names never descended into, like Explorer and search indexers skip them.</summary>
    static readonly HashSet<string> ExcludedFolderNames = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "$RECYCLE.BIN", "System Volume Information" };

    /// <summary>
    /// Any ordinary folder, like Explorer but recursive: the photos and videos in it and in every
    /// subfolder. Stills with the same name inside the same folder (DSC01234.JPG + .ARW) are paired
    /// into one item; Keys are paths relative to the opened folder with '/' separators, so the same
    /// file name in two subfolders stays two items. Hidden and system files, hidden/system
    /// directories, .git, $RECYCLE.BIN and System Volume Information are skipped; folders that
    /// cannot be read are ignored; directory symlinks and reparse points are not followed.
    /// </summary>
    List<MediaItem> ScanPlainFolder(IProgress<int>? progress, CancellationToken ct)
    {
        var items = new List<MediaItem>();
        int filesSeen = 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(Root));

        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var folder = pending.Pop();

            List<FileInfo> files;
            try
            {
                files = new List<FileInfo>();
                foreach (var f in folder.EnumerateFiles())
                {
                    if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    files.Add(f);
                    if (++filesSeen % 256 == 0) { ct.ThrowIfCancellationRequested(); progress?.Report(filesSeen); }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { continue; } // unreadable or vanished

            foreach (var g in files.Where(f => IsStillExt(f.Extension))
                         .GroupBy(f => Path.GetFileNameWithoutExtension(f.Name), StringComparer.OrdinalIgnoreCase))
            {
                var parts = g.OrderBy(f => f.Name).ToList();
                var jpg = parts.FirstOrDefault(f => MediaItem.IsJpeg(f.Name));
                var raw = parts.FirstOrDefault(f => f.Extension.Equals(".ARW", StringComparison.OrdinalIgnoreCase));
                var primary = jpg ?? raw ?? parts[0];
                var item = new MediaItem
                {
                    Key = PlainKey(folder, g.Key),
                    DisplayName = g.Key,
                    Kind = MediaKind.Photo,
                    TotalBytes = parts.Sum(f => f.Length),
                };
                item.Files.AddRange(parts.Select(f => f.FullName));
                item.PrimaryFile = item.ThumbnailSource = primary.FullName;
                item.Taken = primary.LastWriteTime;
                items.Add(item);
            }

            foreach (var v in files.Where(f => IsVideoExt(f.Extension)))
            {
                var item = new MediaItem
                {
                    Key = PlainKey(folder, v.Name),
                    DisplayName = Path.GetFileNameWithoutExtension(v.Name),
                    Kind = MediaKind.Video,
                    TotalBytes = v.Length,
                };
                item.Files.Add(v.FullName);
                item.PrimaryFile = v.FullName;
                item.Taken = v.LastWriteTime;
                items.Add(item);
            }

            try
            {
                foreach (var sub in folder.EnumerateDirectories())
                {
                    if (ExcludedFolderNames.Contains(sub.Name)) continue;
                    if ((sub.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
                    if (!OperatingSystem.IsWindows() && Directory.ResolveLinkTarget(sub.FullName, returnFinalTarget: false) != null) continue;
                    pending.Push(sub);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException) { }
        }

        progress?.Report(items.Count);
        return items.OrderByDescending(i => i.Taken).ThenByDescending(i => i.DisplayName).ToList();
    }

    /// <summary>Key of a plain-folder item: the item's path relative to the opened folder, with '/' separators.</summary>
    string PlainKey(DirectoryInfo folder, string name) =>
        Path.GetRelativePath(Root, Path.Combine(folder.FullName, name)).Replace('\\', '/');



    // ---------------------------------------------------------------- deleting

    /// <summary>
    /// Permanently deletes the given shots and keeps the camera's movie index consistent.
    /// Before any card metadata is changed it is copied to <paramref name="backupRoot"/>.
    /// </summary>
    public DeleteResult Delete(IReadOnlyCollection<MediaItem> items, string backupRoot, IProgress<(int done, int total)>? progress = null)
    {
        var result = new DeleteResult();
        var deletable = items.Where(i => i.CanDelete).ToList();
        if (deletable.Count == 0) return result;
        if (!IsCameraCard) return DeletePlain(deletable, progress);

        result.BackupFolder = BackupMetadata(backupRoot);

        var deletedClips = new List<string>();
        int n = 0;
        foreach (var item in deletable)
        {
            bool allGone = true;
            foreach (var f in item.Files)
            {
                try
                {
                    if (File.Exists(f))
                    {
                        File.SetAttributes(f, FileAttributes.Normal); // protected images are read-only
                        File.Delete(f);
                        result.FilesDeleted++;
                    }
                }
                catch (Exception ex) { allGone = false; result.Errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
            }
            if (allGone)
            {
                result.ItemsDeleted++;
                if (item.Kind == MediaKind.Video) deletedClips.Add(item.DisplayName);
                else result.StillsDeleted = true;
            }
            progress?.Report((++n, deletable.Count));
        }

        if (deletedClips.Count > 0)
        {
            try { result.MediaProUpdated = RemoveClipsFromMediaPro(deletedClips); }
            catch (Exception ex) { result.Errors.Add("MEDIAPRO.XML: " + ex.Message); }
        }

        // If no stills remain at all, the photo database only describes files that no longer
        // exist -> remove it so the camera starts a fresh one (it was backed up above).
        if (result.StillsDeleted && !AnyStillsLeft())
        {
            try { result.PhotoDatabaseReset = ResetPhotoDatabase(); }
            catch (Exception ex) { result.Errors.Add("AVF_INFO: " + ex.Message); }
        }

        return result;
    }

    /// <summary>
    /// Ordinary folder: delete just the item's own files, like Explorer does (to the Recycle Bin
    /// where the drive has one). No backup, no camera databases to touch.
    /// </summary>
    static DeleteResult DeletePlain(List<MediaItem> items, IProgress<(int done, int total)>? progress)
    {
        var result = new DeleteResult();
        int n = 0;
        foreach (var item in items)
        {
            bool allGone = true;
            foreach (var f in item.Files)
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    File.SetAttributes(f, FileAttributes.Normal);
                    if (OperatingSystem.IsWindows())
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f,
                            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    else File.Delete(f); // the Recycle Bin call is Windows only
                    result.FilesDeleted++;
                }
                catch (Exception ex) { allGone = false; result.Errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
            }
            if (allGone) result.ItemsDeleted++;
            progress?.Report((++n, items.Count));
        }
        return result;
    }

    public bool AnyStillsLeft() =>
        Directory.Exists(DcimDir) &&
        Directory.EnumerateFiles(DcimDir, "*", SearchOption.AllDirectories).Any(f => IsStillExt(Path.GetExtension(f)));

    /// <summary>Removes the Material entries for the given clip names. Returns true if the file changed.</summary>
    public bool RemoveClipsFromMediaPro(IEnumerable<string> clipNames)
    {
        if (!File.Exists(MediaProXml)) return false;
        var names = new HashSet<string>(clipNames, StringComparer.OrdinalIgnoreCase);

        var bytes = File.ReadAllBytes(MediaProXml);
        bool hadBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(bytes, hadBom ? 3 : 0, bytes.Length - (hadBom ? 3 : 0));

        // Surgical text edit: cut out only the matching <Material ...>...</Material> blocks (plus the
        // indentation before them) so every other byte stays exactly as the camera wrote it.
        var material = new System.Text.RegularExpressions.Regex(
            @"[ \t]*<Material\b(?<attrs>[^>]*?)(?:/>|>.*?</Material>)[ \t]*(?:\r?\n)?",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        var uriAttr = new System.Text.RegularExpressions.Regex(@"\buri\s*=\s*""(?<u>[^""]*)""");
        int removed = 0;
        var newText = material.Replace(text, m =>
        {
            var u = uriAttr.Match(m.Groups["attrs"].Value);
            if (!u.Success) return m.Value;
            var file = Path.GetFileNameWithoutExtension(u.Groups["u"].Value.Replace('\\', '/').Split('/').Last());
            if (!names.Contains(file)) return m.Value;
            removed++;
            return "";
        });
        if (removed == 0) return false;

        XDocument.Parse(newText); // throws (and leaves the card untouched) if the result isn't well-formed

        var outBytes = (hadBom ? new byte[] { 0xEF, 0xBB, 0xBF } : Array.Empty<byte>())
            .Concat(new UTF8Encoding(false).GetBytes(newText)).ToArray();
        var tmp = MediaProXml + ".tmp";
        File.WriteAllBytes(tmp, outBytes);
        File.Copy(tmp, MediaProXml, overwrite: true);
        File.Delete(tmp);
        return true;
    }

    /// <summary>Deletes AVF_INFO database files (backed up by the caller first).</summary>
    public bool ResetPhotoDatabase()
    {
        if (!Directory.Exists(AvfInfoDir)) return false;
        foreach (var f in Directory.EnumerateFiles(AvfInfoDir))
        {
            File.SetAttributes(f, FileAttributes.Normal);
            File.Delete(f);
        }
        return true;
    }

    /// <summary>Copies MEDIAPRO.XML and AVF_INFO to a timestamped folder. Returns that folder.</summary>
    public string BackupMetadata(string backupRoot)
    {
        var dest = Path.Combine(backupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(dest);
        if (File.Exists(MediaProXml))
            File.Copy(MediaProXml, Path.Combine(dest, "MEDIAPRO.XML"));
        if (Directory.Exists(AvfInfoDir))
        {
            var avf = Directory.CreateDirectory(Path.Combine(dest, "AVF_INFO")).FullName;
            foreach (var f in Directory.EnumerateFiles(AvfInfoDir))
                File.Copy(f, Path.Combine(avf, Path.GetFileName(f)));
        }
        File.WriteAllText(Path.Combine(dest, "README.txt"),
            $"Card metadata backup taken before deleting files from {Root}\r\n" +
            "To undo the metadata change, copy these files back to the same place on the card.\r\n");
        return dest;
    }
}

