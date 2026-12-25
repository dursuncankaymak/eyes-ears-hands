using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
namespace Eeh;

record TextLine(string Text, int X, int Y, int W, int H, List<TextLine>? Words = null)
{
    public int Cx => X + W / 2; public int Cy => Y + H / 2;
    public static TextLine Join(List<TextLine> k)
    {
        int x = k.Min(q => q.X), y = k.Min(q => q.Y);
        return new(string.Join(' ', k.Select(q => q.Text)), x, y, k.Max(q => q.X + q.W) - x, k.Max(q => q.Y + q.H) - y, k);
    }
    /// When the wanted text is only part of the line: the box of just those words
    public TextLine Narrow(string wanted)
    {
        if (Words is { Count: > 1 })
            for (int n = 1; n < Words.Count; n++) for (int i = 0; i + n <= Words.Count; i++)
                if (Join(Words.GetRange(i, n)) is var b && Ui.Has(b.Text, wanted)) return b;
        return this;
    }
}

/// BGRA picture; X,Y is its top left corner on the screen.
sealed class Shot(byte[] p, int w, int h, int x, int y)
{
    public byte[] P => p; public int W => w; public int H => h; public int X => x; public int Y => y;

    public BitmapSource Bitmap() => BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4);

    public (int w, int h) Save(string path, int maxSide)
    {
        BitmapSource b = Bitmap();
        double o = Math.Min(1, Math.Max(50, maxSide) / (double)Math.Max(w, h));
        if (o < 1) b = new TransformedBitmap(b, new ScaleTransform(o, o));
        System.Windows.Media.Imaging.BitmapEncoder e = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 82 };
        e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
        using var f = File.Create(path); e.Save(f);
        return (b.PixelWidth, b.PixelHeight);
    }

    /// A region in screen coordinates (whatever falls outside is cut off)
    public Shot Crop(int bx, int by, int bw, int bh)
    {
        int x0 = Math.Max(bx, x), y0 = Math.Max(by, y), x1 = Math.Min(bx + bw, x + w), y1 = Math.Min(by + bh, y + h);
        if (x1 - x0 < 4 || y1 - y0 < 4) throw L.X("The region is outside the window or too small");
        var n = new byte[(x1 - x0) * (y1 - y0) * 4];
        for (int j = y0; j < y1; j++) Buffer.BlockCopy(p, ((j - y) * w + x0 - x) * 4, n, (j - y0) * (x1 - x0) * 4, (x1 - x0) * 4);
        return new(n, x1 - x0, y1 - y0, x0, y0);
    }

    /// Rough fingerprint: a 64x36 brightness grid
    public byte[] Fingerprint()
    {
        const int gw = 64, gh = 36; var f = new byte[gw * gh];
        for (int j = 0; j < gh; j++) for (int i = 0; i < gw; i++)
        {
            int x0 = i * w / gw, x1 = Math.Max(x0 + 1, (i + 1) * w / gw), y0 = j * h / gh, y1 = Math.Max(y0 + 1, (j + 1) * h / gh);
            long t = 0; int n = 0;
            for (int yy = y0; yy < y1 && yy < h; yy += 2) for (int xx = x0; xx < x1 && xx < w; xx += 2)
            { int k = (yy * w + xx) * 4; t += p[k] + 2 * p[k + 1] + p[k + 2]; n++; }
            f[j * gw + i] = (byte)(n == 0 ? 0 : t / (4 * n));
        }
        return f;
    }
    public static double Difference(byte[] a, byte[] b)
    {
        int d = 0; for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 6) d++;
        return 100.0 * d / a.Length;
    }

    static OcrEngine? _engine;
    public static string? OcrLanguage;
    public static string OcrInstalled => string.Join(", ", OcrEngine.AvailableRecognizerLanguages.Select(q => q.LanguageTag));

    /// The language asked for, else the languages of the Windows user, else any installed one
    static OcrEngine Engine()
    {
        if (OcrLanguage != null)
            return (Windows.Globalization.Language.IsWellFormed(OcrLanguage) ? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(OcrLanguage)) : null)
                ?? throw L.X("Windows cannot read '{0}' text. Installed: {1}. Add it in Settings > Time & language > Language & region", OcrLanguage, OcrInstalled);
        return OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(q => q != null)
            ?? throw L.X("No Windows text recognition language is installed. Add one in Settings > Time & language > Language & region");
    }
    /// thorough: enlarges the blue channel and reads once more, for light text on coloured buttons (about 3 times slower)
    public async Task<List<TextLine>> Read(bool thorough = false, List<TextLine>? ready = null)
    {
        var l = ready ?? await Recognize(false);
        if (!thorough) return l;
        foreach (var y in await Recognize(true))
            if (y.Text.Count(char.IsLetterOrDigit) > 1 && !l.Any(e => Math.Abs(e.Cy - y.Cy) < Math.Max(e.H, y.H) * 0.7 && e.X < y.X + y.W && y.X < e.X + e.W)) l.Add(y);
        return l;
    }

    async Task<List<TextLine>> Recognize(bool blue)
    {
        _engine ??= Engine();
        // Enlarge small text without going over the engine's limit
        double o = Math.Min(w * h < 300_000 ? 4 : blue || w * h < 1_500_000 ? 2 : 1, OcrEngine.MaxImageDimension / (double)Math.Max(w, h));
        BitmapSource b = Bitmap();
        if (o != 1) b = new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(o, o)), PixelFormats.Bgra32, null, 0);
        var raw = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(raw, b.PixelWidth * 4, 0);
        if (blue) for (int i = 0; i < raw.Length; i += 4) raw[i + 1] = raw[i + 2] = raw[i];
        using var s = SoftwareBitmap.CreateCopyFromBuffer(raw.AsBuffer(), BitmapPixelFormat.Bgra8, b.PixelWidth, b.PixelHeight, BitmapAlphaMode.Ignore);
        var r = await _engine.RecognizeAsync(s);
        var l = new List<TextLine>();
        foreach (var line in r.Lines)
        {
            var k = line.Words.Select(q => (q.Text, R: q.BoundingRect)).Select(q => new TextLine(q.Text, x + (int)(q.R.X / o), y + (int)(q.R.Y / o), (int)(q.R.Width / o), (int)(q.R.Height / o))).ToList();
            // Tabs side by side arrive as one line: split where the gap is wider than the text is tall (not between digits, so card numbers stay whole and get hidden)
            var part = new List<TextLine>(); int height = k.Max(q => q.H);
            foreach (var q in k)
            {
                if (part.Count > 0 && q.X - (part[^1].X + part[^1].W) > height * 1.2 && !(char.IsDigit(part[^1].Text[^1]) && char.IsDigit(q.Text[0]))) { l.Add(TextLine.Join(part)); part = []; }
                part.Add(q);
            }
            l.Add(TextLine.Join(part));
        }
        return l;
    }
}
