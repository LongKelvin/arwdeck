using System.Globalization;
using System.IO;

namespace A6400MediaManager.Core;

/// <summary>3D LUT from an Adobe/Resolve .cube file (domain 0..1, red index fastest).</summary>
public sealed class CubeLut
{
    public string Name { get; }
    public string Path { get; }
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
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (char.IsLetter(line[0]))
            {
                var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                switch (parts[0].ToUpperInvariant())
                {
                    case "TITLE": title = line[5..].Trim().Trim('"'); break;
                    case "LUT_3D_SIZE": size = int.Parse(parts[1], CultureInfo.InvariantCulture); table = new float[size * size * size * 3]; break;
                    case "LUT_1D_SIZE": throw new InvalidDataException("1D LUTs are not supported, use a 3D .cube.");
                    case "DOMAIN_MIN": for (int i = 0; i < 3; i++) dmin[i] = float.Parse(parts[i + 1], CultureInfo.InvariantCulture); break;
                    case "DOMAIN_MAX": for (int i = 0; i < 3; i++) dmax[i] = float.Parse(parts[i + 1], CultureInfo.InvariantCulture); break;
                }
                continue;
            }
            if (table == null) throw new InvalidDataException("LUT_3D_SIZE must come before the data.");
            var v = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (v.Length < 3 || n + 3 > table.Length) continue;
            for (int i = 0; i < 3; i++) table[n++] = float.Parse(v[i], CultureInfo.InvariantCulture);
        }
        if (table == null || size < 2 || n != table.Length)
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)}: incomplete 3D LUT ({n / 3} of {size * size * size} entries).");
        if (dmin.Any(x => x != 0) || dmax.Any(x => x != 1))
            throw new InvalidDataException("Only DOMAIN 0..1 LUTs are supported (not log/video LUTs).");

        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        var name = title ?? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(stem.Replace('-', ' ').Replace('_', ' '));
        return new CubeLut(name, path, size, table);
    }

    /// <summary>Trilinear lookup; r,g,b in 0..1.</summary>
    public void Sample(float r, float g, float b, out float or, out float og, out float ob)
    {
        int N = Size, m = N - 1;
        float fr = r * m, fg = g * m, fb = b * m;
        int r0 = (int)fr, g0 = (int)fg, b0 = (int)fb;
        if (r0 >= m) r0 = m - 1; if (g0 >= m) g0 = m - 1; if (b0 >= m) b0 = m - 1;
        float dr = fr - r0, dg = fg - g0, db = fb - b0;
        var t = Table;
        int sR = 3, sG = N * 3, sB = N * N * 3;
        int i000 = ((b0 * N + g0) * N + r0) * 3;

        float L(int o, int c) => t[i000 + o + c];
        float Lerp3(int c)
        {
            float c00 = L(0, c) + (L(sR, c) - L(0, c)) * dr;
            float c10 = L(sG, c) + (L(sG + sR, c) - L(sG, c)) * dr;
            float c01 = L(sB, c) + (L(sB + sR, c) - L(sB, c)) * dr;
            float c11 = L(sB + sG, c) + (L(sB + sG + sR, c) - L(sB + sG, c)) * dr;
            float c0 = c00 + (c10 - c00) * dg;
            float c1 = c01 + (c11 - c01) * dg;
            return c0 + (c1 - c0) * db;
        }
        or = Lerp3(0); og = Lerp3(1); ob = Lerp3(2);
    }

    public override string ToString() => Name;
}
