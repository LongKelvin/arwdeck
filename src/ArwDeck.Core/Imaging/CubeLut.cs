using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ArwDeck.Core;

/// <summary>3D LUT from an Adobe/Resolve .cube file (domain 0..1, red index fastest).</summary>
public sealed class CubeLut
{
    public string Name { get; }
    public string Path { get; }
    /// <summary>Brand / family the look belongs to ("Fujifilm", "Leica", "My looks"…), set by the library from its folder.</summary>
    public string Category { get; set; } = "Other";
    /// <summary>Where the look comes from: a camera / film brand shipped with the app, the app's own default looks, or the user's own groups.</summary>
    public LutKind Kind { get; set; } = LutKind.Brand;
    public int Size { get; }
    /// <summary>RGB triples, index = ((b * N + g) * N + r) * 3.</summary>
    public float[] Table { get; }

    CubeLut(string name, string path, int size, float[] table) { Name = name; Path = path; Size = size; Table = table; }

    public static CubeLut Load(string path)
    {
        int size = 0;
        float[]? table = null;
        int n = 0;
        string? title = null;
        float[] dmin = { 0, 0, 0 }, dmax = { 1, 1, 1 };
        Span<Range> parts = stackalloc Range[5];
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.AsSpan().Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int count = line.SplitAny(parts, " \t", StringSplitOptions.RemoveEmptyEntries);
            if (char.IsLetter(line[0]))
            {
                var key = line[parts[0]];
                if (key.Equals("TITLE", StringComparison.OrdinalIgnoreCase)) title = line[5..].Trim().Trim('"').ToString();
                else if (key.Equals("LUT_3D_SIZE", StringComparison.OrdinalIgnoreCase))
                {
                    size = int.Parse(line[parts[1]], CultureInfo.InvariantCulture);
                    table = new float[size * size * size * 3];
                }
                else if (key.Equals("LUT_1D_SIZE", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("1D LUTs are not supported, use a 3D .cube.");
                else if (key.Equals("DOMAIN_MIN", StringComparison.OrdinalIgnoreCase))
                    for (int i = 0; i < 3; i++) dmin[i] = float.Parse(line[parts[i + 1]], CultureInfo.InvariantCulture);
                else if (key.Equals("DOMAIN_MAX", StringComparison.OrdinalIgnoreCase))
                    for (int i = 0; i < 3; i++) dmax[i] = float.Parse(line[parts[i + 1]], CultureInfo.InvariantCulture);
                continue;
            }
            if (table == null) throw new InvalidDataException("LUT_3D_SIZE must come before the data.");
            if (count < 3 || n + 3 > table.Length) continue;
            for (int i = 0; i < 3; i++) table[n++] = float.Parse(line[parts[i]], NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        if (table == null || size < 2 || n != table.Length)
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)}: incomplete 3D LUT ({n / 3} of {size * size * size} entries).");
        if (dmin.Any(x => x != 0) || dmax.Any(x => x != 1))
            throw new InvalidDataException("Only DOMAIN 0..1 LUTs are supported (not log/video LUTs).");

        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        var name = title ?? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(stem.Replace('-', ' ').Replace('_', ' '));
        return new CubeLut(name, path, size, table);
    }

    /// <summary>
    /// Trilinear lookup; r,g,b in 0..1. Called once per pixel (24 M times per full-res export), so it is
    /// written out flat: no closures, no bounds checks. Same arithmetic, in the same order, as before
    /// (it must stay matched to lutapp.py's trilinear sampling).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Sample(float r, float g, float b, out float or, out float og, out float ob)
    {
        int N = Size, m = N - 1;
        float fr = r * m, fg = g * m, fb = b * m;
        int r0 = (int)fr, g0 = (int)fg, b0 = (int)fb;
        if (r0 >= m) r0 = m - 1; if (g0 >= m) g0 = m - 1; if (b0 >= m) b0 = m - 1;
        float dr = fr - r0, dg = fg - g0, db = fb - b0;
        int sG = N * 3, sB = N * N * 3;
        ref float p000 = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Table), ((b0 * N + g0) * N + r0) * 3);
        ref float p010 = ref Unsafe.Add(ref p000, sG);
        ref float p001 = ref Unsafe.Add(ref p000, sB);
        ref float p011 = ref Unsafe.Add(ref p001, sG);
        or = Lerp3(ref p000, ref p010, ref p001, ref p011, 0, dr, dg, db);
        og = Lerp3(ref p000, ref p010, ref p001, ref p011, 1, dr, dg, db);
        ob = Lerp3(ref p000, ref p010, ref p001, ref p011, 2, dr, dg, db);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static float Lerp3(ref float p000, ref float p010, ref float p001, ref float p011, int c, float dr, float dg, float db)
    {
        float a000 = Unsafe.Add(ref p000, c), a100 = Unsafe.Add(ref p000, c + 3);
        float a010 = Unsafe.Add(ref p010, c), a110 = Unsafe.Add(ref p010, c + 3);
        float a001 = Unsafe.Add(ref p001, c), a101 = Unsafe.Add(ref p001, c + 3);
        float a011 = Unsafe.Add(ref p011, c), a111 = Unsafe.Add(ref p011, c + 3);
        float c00 = a000 + (a100 - a000) * dr;
        float c10 = a010 + (a110 - a010) * dr;
        float c01 = a001 + (a101 - a001) * dr;
        float c11 = a011 + (a111 - a011) * dr;
        float c0 = c00 + (c10 - c00) * dg;
        float c1 = c01 + (c11 - c01) * dg;
        return c0 + (c1 - c0) * db;
    }

    public override string ToString() => Name;
}
