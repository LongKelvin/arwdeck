using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArwDeck.Core;
using ArwDeck.Infrastructure;
using Xunit;

namespace ArwDeck.Infrastructure.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("arwdeck-test-").FullName;
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); // release the db file
        try { Directory.Delete(Path, recursive: true); } catch { }
    }
}

static class Photos
{
    /// <summary>A gradient with a few hard-edged blocks, written as a real JPEG, wrapped in a MediaItem like a scan would.</summary>
    public static MediaItem Jpeg(TempDir dir, string name, int seed, int w = 1200, int h = 800)
    {
        var rnd = new Random(seed);
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                px[i] = (byte)(60 + 120 * y / h); px[i + 1] = (byte)(40 + 150 * x / w); px[i + 2] = (byte)(90 + seed * 7 % 100); px[i + 3] = 255;
            }
        for (int k = 0; k < 12; k++)
        {
            int x0 = rnd.Next(w - 100), y0 = rnd.Next(h - 100); byte c = (byte)rnd.Next(256);
            for (int y = y0; y < y0 + 90; y++) for (int x = x0; x < x0 + 90; x++) { int i = (y * w + x) * 4; px[i] = c; px[i + 1] = (byte)(255 - c); px[i + 2] = c; }
        }
        var path = dir.File(name + ".JPG");
        var enc = new JpegBitmapEncoder { QualityLevel = 92 };
        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4)));
        using (var fs = System.IO.File.Create(path)) enc.Save(fs);

        var item = new MediaItem { Key = name, DisplayName = name, Kind = MediaKind.Photo, PrimaryFile = path, ThumbnailSource = path, Taken = new DateTime(2026, 5, 1).AddMinutes(seed), TotalBytes = new FileInfo(path).Length };
        item.Files.Add(path);
        return item;
    }
}

/// <summary>Counts calls; returns a fixed unit vector so tests can tell it was used.</summary>
sealed class FakeEmbedder(bool available = true) : IImageEmbedder
{
    public int Calls;
    public bool IsAvailable => available;
    public string ModelId { get; set; } = "fake/1";
    public string Device => "CPU";
    public float[] Embed(PixelImage img, CancellationToken ct = default) { Interlocked.Increment(ref Calls); return [0.6f, 0.8f]; }
}

public class SqliteAnalysisStoreTests
{
    [Fact]
    public void Features_round_trip_exactly()
    {
        using var dir = new TempDir();
        var store = new SqliteAnalysisStore(dir.File("a.db"));
        var tone = ToneStats.Measure(PixelImageWpf.From(BitmapFrame.Create(new Uri(Photos.Jpeg(dir, "P1", 1).PrimaryFile))));
        var f = new PhotoFeatures(0xF0F0_0000_FFFF_1234UL, ulong.MaxValue, new Sharpness(12.5, 99.25), tone, [0.1f, -0.2f, 0.3f], "m/1");

        store.PutFeatures("id1", f);
        var back = store.GetFeatures("id1")!;

        Assert.Equal(f.DHash, back.DHash);
        Assert.Equal(f.PHash, back.PHash);
        Assert.Equal(f.Sharpness, back.Sharpness);
        Assert.Equal(f.Embedding, back.Embedding);
        Assert.Equal("m/1", back.EmbeddingModel);
        Assert.Equal(tone.Histogram, back.Tone.Histogram);
        Assert.Equal(tone.P50, back.Tone.P50);
        Assert.Equal(tone.MidR, back.Tone.MidR);
        Assert.Null(store.GetFeatures("other"));
    }

    [Fact]
    public void Edits_are_saved_and_a_default_recipe_removes_them()
    {
        using var dir = new TempDir();
        var store = new SqliteAnalysisStore(dir.File("a.db"));
        var s = new EditSettings { Exposure = 0.35, LutPath = @"C:\luts\x.cube", Rotation = 90, Crop = new CropRect(0.1, 0.2, 0.5, 0.6), Source = SourceMode.RawMatched };

        store.PutEdit("p", s);
        var back = store.GetEdit("p")!;
        Assert.Equal(0.35, back.Exposure);
        Assert.Equal(@"C:\luts\x.cube", back.LutPath);
        Assert.Equal(90, back.Rotation);
        Assert.Equal(new CropRect(0.1, 0.2, 0.5, 0.6), back.Crop);
        Assert.Equal(SourceMode.RawMatched, back.Source);

        store.PutEdit("p", new EditSettings());
        Assert.Null(store.GetEdit("p"));
    }

    [Fact]
    public void Clearing_the_cache_keeps_edits()
    {
        using var dir = new TempDir();
        var store = new SqliteAnalysisStore(dir.File("a.db"));
        store.PutFeatures("p", PhotoFeatures.Measure(PixelImageWpf.From(BitmapFrame.Create(new Uri(Photos.Jpeg(dir, "P", 2).PrimaryFile)))));
        store.PutEdit("p", new EditSettings { Contrast = 10 });
        Assert.Equal(1, store.MeasureFeatures().Photos);

        store.ClearFeatures();

        Assert.Equal(0, store.MeasureFeatures().Photos);
        Assert.Equal(10, store.GetEdit("p")!.Contrast);
    }

    [Fact]
    public void Reopening_the_file_keeps_the_data()
    {
        using var dir = new TempDir();
        new SqliteAnalysisStore(dir.File("a.db")).PutEdit("p", new EditSettings { Tint = 5 });
        Assert.Equal(5, new SqliteAnalysisStore(dir.File("a.db")).GetEdit("p")!.Tint);
    }
}

public class PhotoAnalyzerTests
{
    [Fact]
    public void Measures_once_then_answers_from_the_cache()
    {
        using var dir = new TempDir();
        var store = new SqliteAnalysisStore(dir.File("a.db"));
        var emb = new FakeEmbedder();
        var analyzer = new PhotoAnalyzer(store, emb);
        var item = Photos.Jpeg(dir, "DSC00001", 3);

        var f1 = analyzer.Analyze(item, withEmbedding: true)!;
        var f2 = analyzer.Analyze(item, withEmbedding: true)!;

        Assert.Equal(1, emb.Calls);
        Assert.Equal(f1.DHash, f2.DHash);
        Assert.Equal("fake/1", f2.EmbeddingModel);
        Assert.True(f1.Sharpness.Peak > 0);
    }

    [Fact]
    public void A_new_model_recomputes_only_the_embedding()
    {
        using var dir = new TempDir();
        var store = new SqliteAnalysisStore(dir.File("a.db"));
        var emb = new FakeEmbedder();
        var item = Photos.Jpeg(dir, "DSC00002", 4);
        new PhotoAnalyzer(store, emb).Analyze(item, withEmbedding: false);
        Assert.Equal(0, emb.Calls);

        emb.ModelId = "fake/2";
        var f = new PhotoAnalyzer(store, emb).Analyze(item, withEmbedding: true)!;
        Assert.Equal(1, emb.Calls);
        Assert.Equal("fake/2", f.EmbeddingModel);
    }

    [Fact]
    public void Without_a_model_analysis_still_works()
    {
        using var dir = new TempDir();
        var f = new PhotoAnalyzer(new SqliteAnalysisStore(dir.File("a.db")), new FakeEmbedder(available: false))
            .Analyze(Photos.Jpeg(dir, "DSC00003", 5), withEmbedding: true)!;
        Assert.Null(f.Embedding);
        Assert.True(f.Tone.Count > 0);
    }

    [Fact]
    public async Task Batch_reports_progress_and_skips_unreadable_files()
    {
        using var dir = new TempDir();
        var analyzer = new PhotoAnalyzer(new SqliteAnalysisStore(dir.File("a.db")), new FakeEmbedder());
        var items = Enumerable.Range(0, 5).Select(i => Photos.Jpeg(dir, $"DSC1000{i}", 10 + i)).ToList();
        var broken = new MediaItem { Key = "bad", DisplayName = "bad", Kind = MediaKind.Photo, PrimaryFile = dir.File("bad.JPG") };
        File.WriteAllText(broken.PrimaryFile, "not a jpeg");
        broken.Files.Add(broken.PrimaryFile);
        items.Add(broken);

        int last = 0;
        var result = await analyzer.AnalyzeAsync(items, withEmbedding: true, new SyncProgress(n => last = Math.Max(last, n)), CancellationToken.None);

        Assert.Equal(5, result.Count);
        Assert.Equal(6, last);
    }

    [Fact]
    public void Same_shot_on_another_drive_letter_hits_the_cache()
    {
        using var dir = new TempDir();
        var store = new SqliteAnalysisStore(dir.File("a.db"));
        var emb = new FakeEmbedder();
        var item = Photos.Jpeg(dir, "DSC00009", 9);
        new PhotoAnalyzer(store, emb).Analyze(item, true);

        var moved = new MediaItem { Key = "elsewhere/DSC00009", DisplayName = item.DisplayName, Kind = MediaKind.Photo, Taken = item.Taken, TotalBytes = item.TotalBytes, PrimaryFile = "Z:\\gone.JPG" };
        Assert.NotNull(new PhotoAnalyzer(store, emb).Analyze(moved, true));
        Assert.Equal(1, emb.Calls);
    }

    sealed class SyncProgress(Action<int> report) : IProgress<int> { public void Report(int value) => report(value); }
}
