using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace ArwDeck.Infrastructure;

/// <summary>
/// %LOCALAPPDATA%\ArwDeck\analysis.db: analysis features (hashes, sharpness, histograms, CLIP embedding) and saved edit
/// recipes. One short-lived connection per call (pooled by Microsoft.Data.Sqlite), WAL so readers never wait for a writer.
/// </summary>
public sealed class SqliteAnalysisStore : IAnalysisStore
{
    const int SchemaVersion = 1;
    static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    readonly string _connectionString;

    public SqliteAnalysisStore() : this(AppPaths.Combine("analysis.db")) { }

    /// <summary>Custom file (tests).</summary>
    public SqliteAnalysisStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = true }.ToString();
        using var c = Open();
        Exec(c, "PRAGMA journal_mode = WAL;");
        if (Scalar<long>(c, "PRAGMA user_version;") < SchemaVersion)
        {
            Exec(c, """
                CREATE TABLE IF NOT EXISTS features (
                    id TEXT PRIMARY KEY,
                    dhash INTEGER NOT NULL, phash INTEGER NOT NULL,
                    sharp_global REAL NOT NULL, sharp_peak REAL NOT NULL,
                    hist BLOB NOT NULL, max_hist BLOB NOT NULL,
                    mid_r REAL NOT NULL, mid_g REAL NOT NULL, mid_b REAL NOT NULL, mid_count INTEGER NOT NULL,
                    embedding BLOB, model TEXT,
                    updated INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS edits (
                    id TEXT PRIMARY KEY,
                    settings TEXT NOT NULL,
                    updated INTEGER NOT NULL);
                """);
            Exec(c, $"PRAGMA user_version = {SchemaVersion};");
        }
    }

    SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        Exec(c, "PRAGMA busy_timeout = 5000;");
        return c;
    }

    // ---------------------------------------------------------------- features

    public PhotoFeatures? GetFeatures(string id)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT dhash, phash, sharp_global, sharp_peak, hist, max_hist, mid_r, mid_g, mid_b, mid_count, embedding, model FROM features WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        try
        {
            var tone = ToneStats.FromParts(Counts((byte[])r[4]), Counts((byte[])r[5]), r.GetDouble(6), r.GetDouble(7), r.GetDouble(8), r.GetInt64(9));
            return new PhotoFeatures(
                unchecked((ulong)r.GetInt64(0)), unchecked((ulong)r.GetInt64(1)),
                new Sharpness(r.GetDouble(2), r.GetDouble(3)), tone,
                r.IsDBNull(10) ? null : MemoryMarshal.Cast<byte, float>((byte[])r[10]).ToArray(),
                r.IsDBNull(11) ? null : r.GetString(11));
        }
        catch (Exception) { return null; } // a damaged row is just a cache miss: it gets measured again
    }

    public void PutFeatures(string id, PhotoFeatures f)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO features (id, dhash, phash, sharp_global, sharp_peak, hist, max_hist, mid_r, mid_g, mid_b, mid_count, embedding, model, updated)
            VALUES ($id, $dhash, $phash, $sg, $sp, $hist, $max, $r, $g, $b, $mc, $emb, $model, $t)
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$dhash", unchecked((long)f.DHash));
        cmd.Parameters.AddWithValue("$phash", unchecked((long)f.PHash));
        cmd.Parameters.AddWithValue("$sg", f.Sharpness.Global);
        cmd.Parameters.AddWithValue("$sp", f.Sharpness.Peak);
        cmd.Parameters.AddWithValue("$hist", Bytes(f.Tone.Histogram));
        cmd.Parameters.AddWithValue("$max", Bytes(f.Tone.MaxChannelHistogram));
        cmd.Parameters.AddWithValue("$r", f.Tone.MidR);
        cmd.Parameters.AddWithValue("$g", f.Tone.MidG);
        cmd.Parameters.AddWithValue("$b", f.Tone.MidB);
        cmd.Parameters.AddWithValue("$mc", f.Tone.MidCount);
        cmd.Parameters.AddWithValue("$emb", f.Embedding is { } e ? MemoryMarshal.AsBytes(e.AsSpan()).ToArray() : DBNull.Value);
        cmd.Parameters.AddWithValue("$model", (object?)f.EmbeddingModel ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.Ticks);
        cmd.ExecuteNonQuery();
    }

    public (long Bytes, int Photos) MeasureFeatures()
    {
        try
        {
            using var c = Open();
            var photos = (int)Scalar<long>(c, "SELECT COUNT(*) FROM features;");
            var bytes = Scalar<long>(c, "SELECT IFNULL(SUM(LENGTH(hist) + LENGTH(max_hist) + IFNULL(LENGTH(embedding), 0) + 80), 0) FROM features;");
            return (bytes, photos);
        }
        catch { return (0, 0); }
    }

    public void ClearFeatures()
    {
        using var c = Open();
        Exec(c, "DELETE FROM features;");
        Exec(c, "VACUUM;");
    }

    // ---------------------------------------------------------------- edits

    public EditSettings? GetEdit(string id)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT settings FROM edits WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteScalar() is not string json) return null;
        try { return JsonSerializer.Deserialize<EditSettings>(json, Json); }
        catch (JsonException) { return null; }
    }

    public void PutEdit(string id, EditSettings? settings)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.Parameters.AddWithValue("$id", id);
        if (settings == null || settings.IsDefault)
            cmd.CommandText = "DELETE FROM edits WHERE id = $id";
        else
        {
            cmd.CommandText = "INSERT OR REPLACE INTO edits (id, settings, updated) VALUES ($id, $s, $t)";
            cmd.Parameters.AddWithValue("$s", JsonSerializer.Serialize(settings, Json));
            cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.Ticks);
        }
        cmd.ExecuteNonQuery();
    }

    // ---------------------------------------------------------------- helpers

    // Histogram counts fit in 32 bits (at most ~1 M samples per photo): half the size of 64-bit counts.
    static byte[] Bytes(long[] counts) => MemoryMarshal.AsBytes(counts.Select(v => (int)v).ToArray().AsSpan()).ToArray();
    static long[] Counts(byte[] bytes) => MemoryMarshal.Cast<byte, int>(bytes).ToArray().Select(v => (long)v).ToArray();

    static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    static T Scalar<T>(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return (T)Convert.ChangeType(cmd.ExecuteScalar()!, typeof(T));
    }
}
