// Generates the built-in camera-maker looks (Sony / Canon / Nikon) as 33-point .cube files.
// These are original, hand-tuned approximations written from scratch, not copies of any manufacturer's data.
// Input is the camera's own rendered image (the a6400 Standard JPEG), so each look is a delta from Sony Standard.
//
//   dotnet run tools/lutgen/LutGen.cs            (from the repo root; writes into src/SonyMediaManager.App/luts)
//
// Pipeline per grid point: sRGB -> linear (exposure, white balance) -> sRGB with a soft highlight shoulder
// -> per-hue tweaks (HSV) -> saturation / vibrance -> tone curve -> split toning -> fade. Monochrome looks use a
// channel mix and an optional tone colour instead of the colour steps. S-Log looks decode the published Sony
// curves and gamuts to Rec.709 with a gentle filmic shoulder.
using System.Globalization;
using System.Text;

const int N = 33;
var root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "SonyMediaManager.sln")))
    root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("Run from inside the repository.");
var outDir = Path.Combine(root, "src", "SonyMediaManager.App", "luts");
if (!Directory.Exists(outDir)) throw new DirectoryNotFoundException(outDir);

// Hue centres (HSV degrees): red 0, skin 25, yellow 55, green 110, cyan 180, blue 220, purple 275, magenta 320.
HueRule Skin(double sat = 1, double shift = 0) => new(25, 18, sat, shift);
HueRule Reds(double sat = 1, double shift = 0) => new(0, 16, sat, shift);
HueRule Yellows(double sat = 1, double shift = 0) => new(55, 18, sat, shift);
HueRule Greens(double sat = 1, double shift = 0) => new(110, 30, sat, shift);
HueRule Blues(double sat = 1, double shift = 0) => new(215, 30, sat, shift);

// Maker colour signatures, relative to Sony's rendering.
HueRule[] canon = [Skin(1.05, -4), Reds(1.05, -3), Greens(1.10, -6), Blues(1.0, 5)];      // rosy skin, yellow-green foliage, purple-leaning blue
HueRule[] nikon = [Skin(1.0, 3), Reds(1.05, 0), Greens(1.05, 2), Blues(1.05, -5)];        // neutral-yellow skin, pure red, cyan-leaning blue
Vec bw = new(0.30, 0.59, 0.11), canonBw = new(0.35, 0.50, 0.15), nikonBw = new(0.30, 0.60, 0.10);
Vec sepia = new(1.00, 0.86, 0.68), coolTone = new(0.80, 0.90, 1.05), denimBlue = new(0.55, 0.70, 1.0);

var looks = new List<(string folder, string file, Look look)>
{
    // Sony Creative Style (as on the a6400; Portrait already ships) and newer Creative Looks.
    ("Sony", "sony-vivid", new("Sony Vivid") { Contrast = 0.25, Saturation = 1.25, Hues = [Greens(1.1), Blues(1.1)] }),
    ("Sony", "sony-neutral", new("Sony Neutral") { Contrast = -0.2, Saturation = 0.8 }),
    ("Sony", "sony-clear", new("Sony Clear") { Contrast = 0.1, Saturation = 1.05, Temp = -0.1, Gamma = 1.05 }),
    ("Sony", "sony-deep", new("Sony Deep") { Exposure = -0.25, Contrast = 0.25, Saturation = 1.1, Gamma = 0.94 }),
    ("Sony", "sony-light", new("Sony Light") { Exposure = 0.25, Contrast = -0.25, Saturation = 0.95, Fade = 0.03 }),
    ("Sony", "sony-landscape", new("Sony Landscape") { Contrast = 0.2, Saturation = 1.15, Hues = [Greens(1.2, -3), Blues(1.2)] }),
    ("Sony", "sony-sunset", new("Sony Sunset") { Contrast = 0.15, Temp = 0.6, Saturation = 1.1, Hues = [Reds(1.3), Skin(1.3), Yellows(1.15)] }),
    ("Sony", "sony-night-scene", new("Sony Night Scene") { Exposure = -0.2, Contrast = 0.2, Saturation = 0.95, Temp = -0.2 }),
    ("Sony", "sony-autumn-leaves", new("Sony Autumn Leaves") { Temp = 0.3, Contrast = 0.1, Hues = [Reds(1.4), Skin(1.4), Yellows(1.35, -6), Greens(0.8, -15)] }),
    ("Sony", "sony-bw", new("Sony B/W") { Mono = bw, Contrast = 0.15 }),
    ("Sony", "sony-sepia", new("Sony Sepia") { Mono = bw, Contrast = 0.1, Tone = sepia }),
    ("Sony", "sony-vv2", new("Sony VV2 (Vivid 2)") { Exposure = 0.1, Contrast = 0.15, Saturation = 1.1, Vibrance = 0.35 }),
    ("Sony", "sony-fl", new("Sony FL (Film)") { Contrast = 0.25, Saturation = 0.85, Temp = 0.1, Fade = 0.04,
        ShadowTint = new(-0.03, 0.01, 0.03), HighlightTint = new(0.03, 0.015, -0.02), Hues = [Greens(0.8, 12), Blues(1.15, -4)] }),
    ("Sony", "sony-in", new("Sony IN (Instant)") { Contrast = -0.2, Saturation = 0.75, Temp = 0.15, Fade = 0.06 }),
    ("Sony", "sony-sh", new("Sony SH (Soft High-key)") { Exposure = 0.3, Contrast = -0.25, Saturation = 0.9, Temp = -0.1,
        HighlightTint = new(-0.015, 0.005, 0.02) }),
    // Technical: Sony log picture profiles (PP7-PP9) to Rec.709, for stills shot in S-Log.
    ("Sony", "sony-slog2-to-709", new("Sony S-Log2 (S-Gamut) to Rec.709") { Log = LogKind.SLog2SGamut }),
    ("Sony", "sony-slog3-sgamut3cine-to-709", new("Sony S-Log3 (S-Gamut3.Cine) to Rec.709") { Log = LogKind.SLog3SGamut3Cine }),
    ("Sony", "sony-slog3-sgamut3-to-709", new("Sony S-Log3 (S-Gamut3) to Rec.709") { Log = LogKind.SLog3SGamut3 }),

    // Canon Picture Style (Portrait already ships).
    ("Canon", "canon-standard", new("Canon Standard") { Contrast = 0.15, Saturation = 1.1, Temp = 0.15, Tint = 0.1, Hues = canon }),
    ("Canon", "canon-landscape", new("Canon Landscape") { Contrast = 0.2, Saturation = 1.15, Temp = 0.1, Tint = 0.05,
        Hues = [.. canon, Greens(1.2), Blues(1.2)] }),
    ("Canon", "canon-neutral", new("Canon Neutral") { Contrast = -0.15, Saturation = 0.82, Temp = 0.1, Tint = 0.05, Hues = canon }),
    ("Canon", "canon-faithful", new("Canon Faithful") { Contrast = -0.1, Saturation = 0.88, Tint = 0.05, Hues = [Skin(1, -2), Greens(1.05, -3)] }),
    ("Canon", "canon-fine-detail", new("Canon Fine Detail") { Contrast = 0.1, Saturation = 1.0, Temp = 0.1, Tint = 0.05, Hues = canon }),
    ("Canon", "canon-monochrome", new("Canon Monochrome") { Mono = canonBw, Contrast = 0.15 }),

    // Nikon Picture Control.
    ("Nikon", "nikon-standard", new("Nikon Standard") { Contrast = 0.15, Saturation = 1.08, Temp = 0.05, Tint = -0.08, Hues = nikon }),
    ("Nikon", "nikon-neutral", new("Nikon Neutral") { Contrast = -0.15, Saturation = 0.85, Tint = -0.05, Hues = nikon }),
    ("Nikon", "nikon-vivid", new("Nikon Vivid") { Contrast = 0.3, Saturation = 1.35, Tint = -0.08, Hues = nikon }),
    ("Nikon", "nikon-portrait", new("Nikon Portrait") { Contrast = 0.05, Saturation = 0.95, Temp = 0.1, Hues = [.. nikon, Skin(0.9, -1)] }),
    ("Nikon", "nikon-landscape", new("Nikon Landscape") { Contrast = 0.2, Saturation = 1.1, Tint = -0.05, Hues = [.. nikon, Greens(1.25), Blues(1.25)] }),
    ("Nikon", "nikon-flat", new("Nikon Flat") { Contrast = -0.4, Saturation = 0.75, Fade = 0.02, Hues = nikon }),
    ("Nikon", "nikon-monochrome", new("Nikon Monochrome") { Mono = nikonBw, Contrast = 0.1 }),
    // Nikon Creative Picture Control.
    ("Nikon", "nikon-dream", new("Nikon Dream") { Exposure = 0.3, Contrast = -0.25, Saturation = 0.85, Temp = 0.1, Tint = 0.15, Fade = 0.04,
        HighlightTint = new(0.02, -0.005, 0.015) }),
    ("Nikon", "nikon-morning", new("Nikon Morning") { Exposure = 0.2, Contrast = -0.15, Saturation = 0.8, Temp = -0.3, Fade = 0.02 }),
    ("Nikon", "nikon-pop", new("Nikon Pop") { Contrast = 0.25, Saturation = 1.5 }),
    ("Nikon", "nikon-sunday", new("Nikon Sunday") { Exposure = 0.1, Contrast = -0.1, Saturation = 1.1, Temp = 0.35 }),
    ("Nikon", "nikon-somber", new("Nikon Somber") { Exposure = -0.3, Contrast = 0.15, Saturation = 0.55, Temp = -0.1 }),
    ("Nikon", "nikon-dramatic", new("Nikon Dramatic") { Exposure = -0.15, Contrast = 0.55, Saturation = 0.6 }),
    ("Nikon", "nikon-silence", new("Nikon Silence") { Contrast = -0.25, Saturation = 0.5, Tint = -0.1, Fade = 0.05 }),
    ("Nikon", "nikon-bleached", new("Nikon Bleached") { Exposure = 0.1, Contrast = 0.35, Saturation = 0.45 }),
    ("Nikon", "nikon-melancholic", new("Nikon Melancholic") { Contrast = 0.05, Saturation = 0.55, Fade = 0.03, ShadowTint = new(-0.02, 0, 0.04) }),
    ("Nikon", "nikon-pure", new("Nikon Pure") { Exposure = 0.25, Contrast = -0.1, Saturation = 0.9, Temp = -0.1 }),
    ("Nikon", "nikon-denim", new("Nikon Denim") { Saturation = 0.3, Contrast = 0.1, ShadowTint = new(-0.04, -0.01, 0.07), HighlightTint = new(-0.01, 0, 0.02) }),
    ("Nikon", "nikon-toy", new("Nikon Toy") { Contrast = 0.3, Saturation = 1.3, Temp = 0.2, Hues = [Greens(1.1, -8)] }),
    ("Nikon", "nikon-sepia", new("Nikon Sepia") { Mono = nikonBw, Contrast = 0.1, Tone = sepia }),
    ("Nikon", "nikon-blue", new("Nikon Blue") { Mono = nikonBw, Contrast = 0.1, Tone = coolTone }),
    ("Nikon", "nikon-charcoal", new("Nikon Charcoal") { Mono = nikonBw, Exposure = -0.1, Contrast = 0.45 }),
    ("Nikon", "nikon-graphite", new("Nikon Graphite") { Mono = nikonBw, Contrast = -0.2, Fade = 0.06 }),
    ("Nikon", "nikon-binary", new("Nikon Binary") { Mono = nikonBw, Contrast = 4.0 }),
    ("Nikon", "nikon-carbon", new("Nikon Carbon") { Mono = nikonBw, Exposure = -0.25, Contrast = 0.35 }),
};

// ---------------------------------------------------------------------------------------------------------------
// Community recipes (folder "Sony Recipes"): in-camera settings shared for free, translated to this look model.
// Creative Look recipes: sonyfilmsimulations.com. Picture Profile recipes: Veres Deni Alex (veresdenialex.com).
// Input is still the a6400 Standard/AWB JPEG, so white balance is expressed relative to a ~5500K daylight scene.
// Sharpness, clarity and detail settings are spatial and can't be expressed in a LUT, so they're ignored.
// ---------------------------------------------------------------------------------------------------------------
const double RefKelvin = 5500, MiredPerStep = 7; // Sony WB fine-tune: one A-B step is roughly 7 mired
double Mired(double kelvin) => 1e6 / RefKelvin - 1e6 / kelvin;   // > 0: picture renders warmer than the scene
double TempFromMired(double mired) => mired / 40;                // 40 mired ~ one Temp unit of this model
Look Base(string title) => looks.First(l => l.look.Title == title).look;

// Creative Look recipe: base look + Saturation/Contrast/Highlights/Shadows/Fade sliders + WB preset and shift.
// ab: + amber / - blue steps, gm: + magenta / - green steps.
Look CreativeLook(string title, Look baseLook, int sat, int contrast, int highlights, int shadows, int fade,
                  double wbKelvin, double ab, double gm)
{
    var l = baseLook.As(title);
    l.Saturation *= 1 + 0.03 * sat;
    l.Contrast += 0.02 * contrast;
    l.Highlights += highlights;
    l.Shadows += shadows;
    l.Fade += 0.012 * fade;
    l.Temp += TempFromMired(Mired(wbKelvin) + ab * MiredPerStep);
    l.Tint += 0.25 * gm;
    return l;
}

var st = new Look("ST");
const double Awb = RefKelvin, DaylightWb = RefKelvin, ShadeWb = 7000;
var creativeRecipes = new (string file, Look look, string credit)[]
{
    ("courtyard-portrait", CreativeLook("Courtyard Portrait", Base("Sony Neutral"), -1, -3, -4, -3, 0, Awb, 0, 0), "Sanyuan Cat"),
    ("flfilm-street-walk", CreativeLook("Flfilm Look Street Walk", Base("Sony FL (Film)"), 1, 1, -9, 6, 0, DaylightWb, 1, -1), "José_57"),
    ("japanese-film", CreativeLook("Japanese Film", Base("Sony FL (Film)"), 0, 2, -4, 2, 1, Awb, -1, 0), "WangFanfan"),
    ("fl-open-shadows", CreativeLook("FL Open Shadows", Base("Sony FL (Film)"), 0, 0, -9, 9, 0, Awb, -1, -1), "ryzx (\"Creative Look Recipe\")"),
    ("sunny-fl-film", CreativeLook("Sunny FL Film", Base("Sony FL (Film)"), 1, 0, -9, 6, 0, ShadeWb, -1, -1), "José_57"),
    ("winter-sunshine", CreativeLook("Winter Sunshine", st, 4, -2, 0, 1, 0, Awb, 0, 0), "aaa"),
    ("maple-fuji", CreativeLook("Maple Fuji", Base("Sony FL (Film)"), 2, -2, -8, -2, 1, Awb, 3, -1), "Kaffeday (same settings as \"Leica Pop\" by byronxin)"),
    ("atmospheric-portrait", CreativeLook("Atmospheric Portrait", Base("Sony VV2 (Vivid 2)"), 5, 9, -2, 1, 0, Awb, -2, 2), "Sam (also published as \"Silky Atmospheric\")"),
    ("night-nt", CreativeLook("Night NT", Base("Sony Neutral"), 1, 2, -1, -3, 0, Awb, 2, 0), "byronxin (\"Night\")"),
    ("cafe-premium-texture", CreativeLook("Cafe Premium Texture", Base("Sony IN (Instant)"), 0, 2, -2, -3, 0, Awb, 0, 0), "MoliMolly"),
};

// Picture Profile recipe. Reference = Still gamma + Still colour mode (what the a6400 JPEG already looks like).
// depth: Color Depth R, G, B, C, M, Y (-7..+7): + makes that colour denser, i.e. more saturated and a bit darker.
Look PictureProfile(string title, string gamma, int blackLevel, string blackGammaRange, int blackGamma, double? kneePoint,
                    string colorMode, int sat, int colorPhase, int[] depth, double kelvin, double ab, double gm)
{
    var l = new Look(title);
    switch (gamma)
    {
        case "Movie": l.Contrast = -0.1; break;
        case "Cine1": l.Contrast = -0.25; l.Gamma = 0.97; l.Highlights = -2; break; // soft, highlight-protecting
        case "Cine3": l.Contrast = -0.1; l.Highlights = -1; break;
        case "S-Log": l.Contrast = -0.45; l.Gamma = 1.15; break;                     // flat, open midtones
    }
    l.Fade = 0.0015 * blackLevel;                                   // pedestal: + lifts, - crushes the blacks
    l.Shadows += blackGamma * blackGammaRange switch { "Wide" => 0.8, "Middle" => 0.55, _ => 0.3 };
    l.Highlights += kneePoint is { } p ? -(95 - p) / 10 : -1;       // lower knee = more highlight compression
    var hues = new List<HueRule>();
    switch (colorMode)
    {   // S-Gamut colour modes in a non-log gamma render wide-gamut primaries as Rec.709: muted, slightly shifted
        case "S-Gamut3.Cine": l.Saturation = 0.82; hues.AddRange([Greens(0.94, 5), Reds(1, 2)]); break;
        case "S-Gamut3": l.Saturation = 0.77; hues.AddRange([Greens(0.9, 6), Reds(1, 3)]); break;
    }
    l.Saturation *= 1 + 0.012 * sat;                                // PP saturation runs -32..+32
    l.HueRotate = 0.6 * colorPhase;                                 // subtle: ~0.6 degree per step
    double[] centres = [0, 120, 240, 180, 300, 60];                 // R, G, B, C, M, Y
    for (int i = 0; i < 6; i++)
        if (depth[i] != 0) hues.Add(new(centres[i], 25, 1 + 0.03 * depth[i], 0, 1 - 0.015 * depth[i]));
    l.Hues = [.. hues];
    l.Temp = TempFromMired(Mired(kelvin) + ab * MiredPerStep);
    l.Tint = 0.25 * gm;
    return l;
}

var profileRecipes = new (string file, Look look)[]
{
    ("ektar-100-recipe", PictureProfile("Ektar 100 Recipe", "Still", 6, "Wide", -7, 75, "S-Gamut3.Cine", 25, 2, [-3, 7, 5, 5, 5, 1], 5000, 2, 1)),
    ("ev-pro-plus-recipe", PictureProfile("Ev Pro+ Recipe", "Cine1", -10, "Middle", 7, null, "S-Gamut3", 25, 5, [-3, 4, 3, 3, -2, 2], 4300, 3.5, 0)),
    ("fuji-400h-recipe", PictureProfile("Fuji 400H Recipe", "Movie", 0, "Wide", 7, 80, "Still", 11, -3, [-4, 7, -3, -3, -5, 0], 3500, 7, 0.25)),
    ("portra-800-recipe", PictureProfile("Portra 800 Recipe", "S-Log", -15, "Middle", -7, 75, "Still", 20, 3, [3, 5, 5, 7, 7, -3], 4500, 7, 1)),
    ("kodak-gold-recipe", PictureProfile("Kodak Gold Recipe", "Movie", -5, "Wide", 7, 75, "S-Gamut3", 32, 6, [-4, 0, 5, 5, 5, 4], 8000, -3, 1.75)),
    ("cinestill-50d-recipe", PictureProfile("Cinestill 50D Recipe", "Still", 0, "Middle", 7, 75, "Still", 10, -3, [4, 5, -2, 3, 5, 2], 7400, -4, 1.5)),
    ("senova-light-recipe", PictureProfile("Senova Light Recipe", "Cine3", -15, "Wide", 7, 85, "S-Gamut3", 20, 7, [-5, -1, 3, 4, 5, 2], 8000, -2, 2)),
    ("vektro-100-recipe", PictureProfile("Vektro 100 Recipe", "Still", -15, "Wide", -7, 92.5, "S-Gamut3", 27, 6, [5, 7, 5, 5, 2, 0], 4000, 5, 0.5)),
};

foreach (var (file, look, _) in creativeRecipes) looks.Add(("Sony Recipes", file, look));
foreach (var (file, look) in profileRecipes) looks.Add(("Sony Recipes", file, look));

foreach (var (folder, file, look) in looks)
{
    var dir = Path.Combine(outDir, folder);
    Directory.CreateDirectory(dir);
    var sb = new StringBuilder(N * N * N * 28);
    sb.Append($"TITLE \"{look.Title}\"\nLUT_3D_SIZE {N}\nDOMAIN_MIN 0 0 0\nDOMAIN_MAX 1 1 1\n");
    for (int b = 0; b < N; b++)
        for (int g = 0; g < N; g++)
            for (int r = 0; r < N; r++) // red changes fastest (.cube order)
            {
                var o = look.Apply(new Vec(r / (N - 1.0), g / (N - 1.0), b / (N - 1.0)));
                sb.Append(F(o.R)).Append(' ').Append(F(o.G)).Append(' ').Append(F(o.B)).Append('\n');
            }
    File.WriteAllText(Path.Combine(dir, file + ".cube"), sb.ToString());
    Console.WriteLine($"{folder}/{file}.cube  {look.Title}");
}
Console.WriteLine($"{looks.Count} looks written to {outDir}");

static string F(double v) => Math.Clamp(v, 0, 1).ToString("0.000000", CultureInfo.InvariantCulture);

record struct Vec(double R, double G, double B)
{
    public static Vec operator +(Vec a, Vec b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
    public static Vec operator *(Vec a, double k) => new(a.R * k, a.G * k, a.B * k);
    public Vec Map(Func<double, double> f) => new(f(R), f(G), f(B));
    public double Dot(Vec w) => R * w.R + G * w.G + B * w.B;
    public double Luma => Dot(new(0.2126, 0.7152, 0.0722));
}

/// <summary>Hue-selective tweak: Gaussian weight around <see cref="Center"/> (HSV degrees).</summary>
record HueRule(double Center, double Width, double Sat, double Shift, double Lum = 1);

enum LogKind { None, SLog2SGamut, SLog3SGamut3Cine, SLog3SGamut3 }

sealed class Look(string title)
{
    public string Title { get; private set; } = title;
    public double Exposure, Contrast, Temp, Tint, Fade, Vibrance;
    /// <summary>Sony-style tone sliders in steps (-9..+9): lift/lower the bright or dark tones, ends stay put.</summary>
    public double Highlights, Shadows;
    /// <summary>Rotates every hue by this many degrees (Sony "Color Phase").</summary>
    public double HueRotate;

    /// <summary>Copy of this look under a new title, to build a recipe on top of a base look.</summary>
    public Look As(string newTitle)
    {
        var copy = (Look)MemberwiseClone();
        copy.Title = newTitle;
        return copy;
    }
    public double Saturation = 1, Gamma = 1;
    public HueRule[] Hues = [];
    public Vec ShadowTint, HighlightTint;
    public Vec? Mono, Tone;
    public LogKind Log;

    public Vec Apply(Vec c)
    {
        if (Log != LogKind.None) return Logs.ToRec709(c, Log);

        // Linear light: exposure and white balance (temp: + warmer, tint: + magenta).
        var lin = c.Map(ToLinear) * Math.Pow(2, Exposure);
        lin = new(lin.R * (1 + 0.08 * Temp), lin.G * (1 - 0.05 * Tint), lin.B * (1 - 0.08 * Temp));
        var e = lin.Map(x => Shoulder(ToSrgb(x)));

        if (Mono is { } mix)
        {
            double y = Curve(e.Dot(mix));
            var m = new Vec(y, y, y);
            if (Tone is { } tone)
            {
                var t = tone * (1 / tone.Luma); // same brightness as the grey, only the hue changes
                double w = 4 * y * (1 - y);     // strongest in the midtones: keeps paper white and ink black
                m = m + (new Vec(y * t.R, y * t.G, y * t.B) + m * -1) * w;
            }
            return Finish(m);
        }

        if (Hues.Length > 0 || HueRotate != 0) e = ApplyHues(e);
        double l = e.Luma;
        double s = Saturation;
        if (Vibrance != 0)
        {
            double chroma = Math.Max(e.R, Math.Max(e.G, e.B)) - Math.Min(e.R, Math.Min(e.G, e.B));
            s *= 1 + Vibrance * (1 - Math.Min(1, chroma * 1.5)); // boost muted colours more than saturated ones
        }
        e = new Vec(l, l, l) + (e + new Vec(-l, -l, -l)) * s;
        e = e.Map(Curve);

        double yl = Math.Clamp(e.Luma, 0, 1);
        e = e + ShadowTint * Math.Pow(1 - yl, 2) + HighlightTint * Math.Pow(yl, 2);
        return Finish(e);
    }

    Vec Finish(Vec c) => c.Map(x => Fade + Math.Clamp(x, 0, 1) * (1 - Fade));

    /// <summary>S-curve around mid-grey (contrast &gt; 0 steepens, &lt; 0 flattens), then a midtone gamma.</summary>
    double Curve(double x)
    {
        x = Math.Clamp(x, 0, 1);
        double k = 1 + Contrast;
        x = x < 0.5 ? 0.5 * Math.Pow(2 * x, k) : 1 - 0.5 * Math.Pow(2 - 2 * x, k);
        // Bumps peaking at 0.3 (shadows) and 0.7 (highlights), zero at black and white: 1 step = 1% there.
        if (Shadows != 0 && x < 0.6) x += 0.01 * Shadows * x * (0.6 - x) / 0.09;
        if (Highlights != 0 && x > 0.4) x += 0.01 * Highlights * (x - 0.4) * (1 - x) / 0.09;
        return Math.Pow(Math.Clamp(x, 0, 1), 1 / Gamma);
    }

    Vec ApplyHues(Vec c)
    {
        var (h, s, v) = Hsv.From(c);
        if (s < 1e-6) return c;
        double satMul = 1, shift = HueRotate * Math.Min(1, s * 4), lumMul = 1;
        foreach (var rule in Hues)
        {
            double d = Math.Abs(h - rule.Center) % 360;
            if (d > 180) d = 360 - d;
            double w = Math.Exp(-0.5 * (d / rule.Width) * (d / rule.Width)) * Math.Min(1, s * 4); // spare near-greys
            satMul *= 1 + (rule.Sat - 1) * w;
            shift += rule.Shift * w;
            lumMul *= 1 + (rule.Lum - 1) * w;
        }
        return Hsv.To(((h + shift) % 360 + 360) % 360, Math.Clamp(s * satMul, 0, 1), v * lumMul);
    }

    /// <summary>Rolls off pushed highlights instead of clipping them hard.</summary>
    static double Shoulder(double x) => x <= 0.8 ? x : 0.8 + 0.2 * Math.Tanh((x - 0.8) / 0.2);

    public static double ToLinear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    public static double ToSrgb(double v) => v <= 0.0031308 ? 12.92 * Math.Max(v, 0) : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
}

static class Hsv
{
    public static (double h, double s, double v) From(Vec c)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B)), d = max - min;
        double h = d == 0 ? 0 : max == c.R ? 60 * (((c.G - c.B) / d + 6) % 6) : max == c.G ? 60 * ((c.B - c.R) / d + 2) : 60 * ((c.R - c.G) / d + 4);
        return (h, max == 0 ? 0 : d / max, max);
    }

    public static Vec To(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d), 1 => (x, c, 0d), 2 => (0d, c, x), 3 => (0d, x, c), 4 => (x, 0d, c), _ => (c, 0d, x),
        };
        return new(r + m, g + m, b + m);
    }
}

/// <summary>Sony log decoding (published S-Log2 / S-Log3 curves and S-Gamut primaries) to a Rec.709 picture.</summary>
static class Logs
{
    // Gamut -> CIE XYZ (D65), from Sony's S-Gamut3 / S-Gamut3.Cine technical summary. S-Gamut shares S-Gamut3's primaries.
    static readonly double[,] SGamut3 = { { 0.7064827132, 0.1288010498, 0.1151721641 }, { 0.2709796708, 0.7866064112, -0.0575860820 }, { -0.0096778454, 0.0046000375, 1.0941355587 } };
    static readonly double[,] SGamut3Cine = { { 0.599083920758327, 0.248925516115576, 0.102446490177921 }, { 0.215075820115587, 0.885068501744722, -0.100144321860309 }, { -0.032065849545320, -0.027658390679502, 1.148781595006037 } };
    static readonly double[,] XyzTo709 = { { 3.2404542, -1.5371385, -0.4985314 }, { -0.9692660, 1.8760108, 0.0415560 }, { 0.0556434, -0.2040259, 1.0572252 } };

    public static Vec ToRec709(Vec c, LogKind kind)
    {
        Func<double, double> decode = kind == LogKind.SLog2SGamut ? SLog2 : SLog3;
        var lin = c.Map(decode);
        var xyz = Mul(kind == LogKind.SLog3SGamut3Cine ? SGamut3Cine : SGamut3, lin);
        var rgb = Mul(XyzTo709, xyz);
        return rgb.Map(x => Look.ToSrgb(Filmic(Math.Max(x, 0))));
    }

    /// <summary>S-Log3 code value (0..1) to scene reflectance (0.18 = mid grey).</summary>
    static double SLog3(double v) => v >= 171.2102946929 / 1023
        ? Math.Pow(10, (v * 1023 - 420) / 261.5) * (0.18 + 0.01) - 0.01
        : (v * 1023 - 95) * 0.01125 / (171.2102946929 - 95);

    /// <summary>S-Log2 code value (0..1, legal-range coded) to scene reflectance.</summary>
    static double SLog2(double v)
    {
        double y = (v * 1023 - 64) / 876;
        double t = y >= 0.030001222851889303 ? Math.Pow(10, (y - 0.646596) / 0.432699) - 0.037584 : (y - 0.030001222851889303) / 5;
        return t * 0.9 * 219 / 155;
    }

    /// <summary>Filmic display curve (Narkowicz ACES fit): mid grey lands near 41% after sRGB encoding, highlights roll off.</summary>
    static double Filmic(double x)
    {
        x *= 0.6;
        return Math.Clamp(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14), 0, 1);
    }

    static Vec Mul(double[,] m, Vec v) => new(
        m[0, 0] * v.R + m[0, 1] * v.G + m[0, 2] * v.B,
        m[1, 0] * v.R + m[1, 1] * v.G + m[1, 2] * v.B,
        m[2, 0] * v.R + m[2, 1] * v.G + m[2, 2] * v.B);
}
