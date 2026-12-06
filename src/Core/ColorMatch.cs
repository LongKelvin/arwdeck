namespace A6400MediaManager.Core;

/// <summary>
/// Global colour transform that makes a RAW develop look like the camera's own JPEG
/// (white balance, tone curve, saturation/hue), fitted per photo from its JPG twin:
///   1. three monotone per-channel curves (binned means, RAW value -> JPG value)
///   2. a 3x3 matrix on the curved values (least squares), for saturation / hue cross-talk.
/// The looks (.cube) were designed on camera JPEGs, so this puts RAW input into the LUTs' domain.
/// </summary>
public sealed class ColorMatch
{
    public float[][] Curves { get; }   // B,G,R order, 256 entries, values 0..1
    public float[] Matrix { get; }     // row-major 3x3 in R,G,B order

    ColorMatch(float[][] curves, float[] matrix) { Curves = curves; Matrix = matrix; }

    /// <summary>Fits RAW -> JPG. Both BGRA32 buffers must show the same framing (any sizes).</summary>
    public static ColorMatch Fit(byte[] raw, int rw, int rh, byte[] jpg, int jw, int jh)
    {
        // Box-average both to a small common grid: hides demosaic/sharpening and small misalignment
        // (e.g. in-camera lens distortion correction) so only colour is compared.
        const int GW = 240;
        int GH = Math.Max(1, (int)Math.Round(GW * (double)rh / rw));
        var a = BoxGrid(raw, rw, rh, GW, GH);
        var b = BoxGrid(jpg, jw, jh, GW, GH);
        int n = GW * GH;

        // 1) per-channel monotone curves
        var curves = new float[3][];
        for (int c = 0; c < 3; c++)
        {
            var sum = new double[256]; var cnt = new double[256];
            for (int i = 0; i < n; i++)
            {
                int v = (int)Math.Round(a[i * 3 + c] * 255);
                sum[v] += b[i * 3 + c]; cnt[v]++;
            }
            // anchors keep the ends sane where there is no data
            sum[0] += 0; cnt[0] += 0.5; sum[255] += 0.5; cnt[255] += 0.5;
            var xs = new List<int>(); var ys = new List<double>();
            for (int v = 0; v < 256; v++) if (cnt[v] >= 0.5) { xs.Add(v); ys.Add(sum[v] / cnt[v]); }
            // light smoothing over neighbouring bins weighted by count
            var curve = new double[256];
            for (int v = 0; v < 256; v++)
            {
                double s = 0, w = 0;
                for (int k = -6; k <= 6; k++)
                {
                    int u = v + k; if (u < 0 || u > 255 || cnt[u] == 0) continue;
                    double wk = cnt[u] * Math.Exp(-k * k / 18.0);
                    s += sum[u] / cnt[u] * wk; w += wk;
                }
                curve[v] = w > 0 ? s / w : double.NaN;
            }
            // fill gaps by linear interpolation between known points
            int last = -1;
            for (int v = 0; v < 256; v++)
            {
                if (double.IsNaN(curve[v])) continue;
                if (last >= 0 && v - last > 1)
                    for (int u = last + 1; u < v; u++) curve[u] = curve[last] + (curve[v] - curve[last]) * (u - last) / (v - last);
                last = v;
            }
            if (double.IsNaN(curve[0])) curve[0] = 0;
            for (int v = 1; v < 256; v++) if (double.IsNaN(curve[v])) curve[v] = curve[v - 1];
            // monotone (running max) and clamp
            var outc = new float[256];
            double m = 0;
            for (int v = 0; v < 256; v++) { m = Math.Max(m, curve[v]); outc[v] = (float)Math.Clamp(m, 0, 1); }
            curves[c] = outc;
        }

        // 2) 3x3 matrix on curved values, RGB order, skipping clipped samples
        double[,] ata = new double[3, 3], atb = new double[3, 3];
        for (int i = 0; i < n; i++)
        {
            double r = curves[2][(int)Math.Round(a[i * 3 + 2] * 255)], g = curves[1][(int)Math.Round(a[i * 3 + 1] * 255)], bb = curves[0][(int)Math.Round(a[i * 3] * 255)];
            double jr = b[i * 3 + 2], jg = b[i * 3 + 1], jb = b[i * 3];
            if (Math.Max(jr, Math.Max(jg, jb)) > 0.97 || Math.Max(r, Math.Max(g, bb)) > 0.97) continue;
            var x = new[] { r, g, bb }; var y = new[] { jr, jg, jb };
            for (int p = 0; p < 3; p++)
                for (int q = 0; q < 3; q++) { ata[p, q] += x[p] * x[q]; atb[p, q] += x[p] * y[q]; }
        }
        // ridge towards identity keeps it stable on low-colour scenes
        double lambda = n * 0.002;
        for (int p = 0; p < 3; p++) { ata[p, p] += lambda; atb[p, p] += lambda; }
        var inv = Invert3(ata);
        var mtx = new float[9];
        if (inv != null)
            for (int row = 0; row < 3; row++)      // output channel
                for (int col = 0; col < 3; col++)  // input channel
                {
                    double s = 0;
                    for (int k = 0; k < 3; k++) s += inv[col, k] * atb[k, row];
                    mtx[row * 3 + col] = (float)s;
                }
        else { mtx[0] = mtx[4] = mtx[8] = 1; }
        return new ColorMatch(curves, mtx);
    }

    /// <summary>Applies the transform in place to a BGRA32 buffer.</summary>
    public void Apply(byte[] bgra, int width, int height, int stride)
    {
        var cb = Curves[0]; var cg = Curves[1]; var cr = Curves[2]; var M = Matrix;
        Parallel.For(0, height, y =>
        {
            int row = y * stride;
            for (int x = 0; x < width; x++)
            {
                int i = row + x * 4;
                float b = cb[bgra[i]], g = cg[bgra[i + 1]], r = cr[bgra[i + 2]];
                float or = M[0] * r + M[1] * g + M[2] * b;
                float og = M[3] * r + M[4] * g + M[5] * b;
                float ob = M[6] * r + M[7] * g + M[8] * b;
                bgra[i] = ToByte(ob); bgra[i + 1] = ToByte(og); bgra[i + 2] = ToByte(or);
            }
        });
    }

    /// <summary>Mean absolute difference (0..255) between two equally framed images, on the small grid.</summary>
    public static double MeanAbsDiff(byte[] x, int xw, int xh, byte[] y, int yw, int yh)
    {
        const int GW = 240; int GH = Math.Max(1, (int)Math.Round(GW * (double)xh / xw));
        var a = BoxGrid(x, xw, xh, GW, GH); var b = BoxGrid(y, yw, yh, GW, GH);
        double s = 0; for (int i = 0; i < a.Length; i++) s += Math.Abs(a[i] - b[i]);
        return s / a.Length * 255;
    }

    static float[] BoxGrid(byte[] px, int w, int h, int gw, int gh)
    {
        var o = new float[gw * gh * 3];
        Parallel.For(0, gh, gy =>
        {
            int y0 = gy * h / gh, y1 = Math.Max(y0 + 1, (gy + 1) * h / gh);
            for (int gx = 0; gx < gw; gx++)
            {
                int x0 = gx * w / gw, x1 = Math.Max(x0 + 1, (gx + 1) * w / gw);
                double sb = 0, sg = 0, sr = 0; int c = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        int i = (y * w + x) * 4;
                        sb += px[i]; sg += px[i + 1]; sr += px[i + 2]; c++;
                    }
                int k = (gy * gw + gx) * 3;
                o[k] = (float)(sb / c / 255); o[k + 1] = (float)(sg / c / 255); o[k + 2] = (float)(sr / c / 255);
            }
        });
        return o;
    }

    static double[,]? Invert3(double[,] m)
    {
        double a = m[0, 0], b = m[0, 1], c = m[0, 2], d = m[1, 0], e = m[1, 1], f = m[1, 2], g = m[2, 0], h = m[2, 1], i = m[2, 2];
        double A = e * i - f * h, B = -(d * i - f * g), C = d * h - e * g;
        double det = a * A + b * B + c * C;
        if (Math.Abs(det) < 1e-12) return null;
        return new double[,]
        {
            { A / det, -(b * i - c * h) / det, (b * f - c * e) / det },
            { B / det, (a * i - c * g) / det, -(a * f - c * d) / det },
            { C / det, -(a * h - b * g) / det, (a * e - b * d) / det },
        };
    }

    static byte ToByte(float v) => (byte)(v <= 0 ? 0 : v >= 1 ? 255 : v * 255 + 0.5f);
}
