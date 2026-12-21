namespace RuneshapePriceChecker.Runes;

/// <summary>Normalized glyph correlation, independent of OCR and native imaging libraries.</summary>
public sealed class RuneGlyphMatcher(RuneCatalog? catalog = null)
{
    private readonly RuneCatalog _catalog = catalog ?? RuneCatalog.Default;
    public RuneGlyphMatch Match(Bitmap image, Rectangle bounds) => Match(new RunePixels(image), bounds);
    internal RuneGlyphMatch Match(RunePixels image, Rectangle bounds)
    {
        const int n = RuneRecognitionConstants.MaskSize;
        var pixels = new float[n * n];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
                pixels[y * n + x] = image.Gray(bounds.X + bounds.Width * (.12 + .76 * x / n), bounds.Y + bounds.Height * (.12 + .76 * y / n));
        if (pixels.Max() - pixels.Min() < 1) return new(null, 0, 0, RuneMatchKind.Blank);
        var background = Blur(pixels, 6);
        var dark = new float[pixels.Length];
        for (var i = 0; i < pixels.Length; i++) dark[i] = Math.Max(0, background[i] - pixels[i]);
        var match = Score(dark);
        if (match.Kind != RuneMatchKind.Recognized)
        {
            // Bright metallic glyphs (e.g. silver Wisdom, gold Opulent) are brighter than parchment
            // inside their dark outline, so abs(background - pixel) recovers their full stroke.
            var metallic = new float[pixels.Length];
            for (var i = 0; i < pixels.Length; i++) metallic[i] = Math.Abs(background[i] - pixels[i]);
            var alt = Score(metallic);
            if (alt.Kind == RuneMatchKind.Recognized && alt.Score > match.Score) match = alt;
        }
        return match;
    }
    private RuneGlyphMatch Score(float[] signal)
    {
        var pixels = Blur(signal, .5);
        Normalize(pixels);
        float best = -1, second = -1;
        string? name = null;
        foreach (var rune in _catalog.Runes)
        {
            float score = 0;
            for (var i = 0; i < pixels.Length; i++) score += pixels[i] * rune.Mask[i];
            if (score > best) { second = best; best = score; name = rune.DisplayName; }
            else if (score > second) second = score;
        }
        var kind = best < RuneRecognitionConstants.BlankScore ? RuneMatchKind.Blank :
            best >= RuneRecognitionConstants.AcceptScore && best - second >= RuneRecognitionConstants.MinimumLead ? RuneMatchKind.Recognized : RuneMatchKind.Unknown;
        return new(kind == RuneMatchKind.Recognized ? name : null, best, second, kind);
    }
    private static void Normalize(float[] a)
    {
        var mean = a.Average(); double norm = 0;
        for (var i = 0; i < a.Length; i++) { a[i] -= mean; norm += a[i] * a[i]; }
        var scale = (float)(1 / Math.Sqrt(norm + 1e-12));
        for (var i = 0; i < a.Length; i++) a[i] *= scale;
    }
    private static readonly Dictionary<double, float[]> Kernels = new() { [6] = Kernel(6), [.5] = Kernel(.5) };
    private static float[] Kernel(double sigma)
    {
        var radius = (int)Math.Ceiling(sigma * 3); var k = new float[radius * 2 + 1];
        for (var i = -radius; i <= radius; i++) k[i + radius] = (float)Math.Exp(-i * i / (2 * sigma * sigma));
        var sum = k.Sum(); for (var i = 0; i < k.Length; i++) k[i] /= sum; return k;
    }
    private static float[] Blur(float[] a, double sigma)
    {
        const int n = 32; var k = Kernels[sigma]; var radius = k.Length / 2;
        var temp = new float[a.Length]; var transposed = new float[a.Length]; var result = new float[a.Length];
        static int Reflect(int x) { while (x < 0 || x >= n) x = x < 0 ? -x : 2 * n - 2 - x; return x; }
        void Horizontal(float[] source, float[] destination)
        {
            var padded = new float[n + 2 * radius];
            var count = System.Numerics.Vector<float>.Count;
            for (var y = 0; y < n; y++)
            {
                for (var x = -radius; x < n + radius; x++) padded[x + radius] = source[y * n + Reflect(x)];
                for (var x = 0; x < n; x += count)
                {
                    var sum = System.Numerics.Vector<float>.Zero;
                    for (var j = 0; j < k.Length; j++) sum += new System.Numerics.Vector<float>(padded, x + j) * k[j];
                    sum.CopyTo(destination, y * n + x);
                }
            }
        }
        Horizontal(a, temp);
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) transposed[x * n + y] = temp[y * n + x];
        Horizontal(transposed, temp);
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) result[y * n + x] = temp[x * n + y];
        return result;
    }
}

internal sealed class RunePixels
{
    private readonly byte[] _pixels;
    private readonly int _stride;
    public int Width { get; }
    public int Height { get; }
    public RunePixels(Bitmap bitmap)
    {
        Width = bitmap.Width; Height = bitmap.Height;
        var rect = new Rectangle(0, 0, Width, Height);
        var data = bitmap.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try
        {
            _stride = Math.Abs(data.Stride);
            _pixels = new byte[_stride * Height];
            if (data.Stride > 0) System.Runtime.InteropServices.Marshal.Copy(data.Scan0, _pixels, 0, _pixels.Length);
            else for (var y = 0; y < Height; y++) System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, _pixels, y * _stride, _stride);
        }
        finally { bitmap.UnlockBits(data); }
    }
    public Color ColorAt(int x, int y) { var i = Math.Clamp(y, 0, Height - 1) * _stride + Math.Clamp(x, 0, Width - 1) * 3; return Color.FromArgb(_pixels[i + 2], _pixels[i + 1], _pixels[i]); }
    public float Gray(double x, double y)
    {
        var ix = (int)Math.Floor(x); var iy = (int)Math.Floor(y); var dx = (float)(x - ix); var dy = (float)(y - iy);
        static float L(Color c) => .299f * c.R + .587f * c.G + .114f * c.B;
        return (L(ColorAt(ix, iy)) * (1 - dx) + L(ColorAt(ix + 1, iy)) * dx) * (1 - dy) + (L(ColorAt(ix, iy + 1)) * (1 - dx) + L(ColorAt(ix + 1, iy + 1)) * dx) * dy;
    }
    // Upper-quartile interior samples estimate parchment without dark glyph/frame pixels.
    // Sampling inside the slot also excludes bright debug outlines outside its border.
    public Color BackgroundColor(Rectangle b)
    {
        Span<byte> rs = stackalloc byte[64];
        Span<byte> gs = stackalloc byte[64];
        Span<byte> bs = stackalloc byte[64];
        var idx = 0;
        for (var y = 0; y < 8; y++)
        {
            var py = Math.Clamp(b.Top + (int)(b.Height * (.2 + .6 * y / 7)), 0, Height - 1) * _stride;
            for (var x = 0; x < 8; x++)
            {
                var off = py + Math.Clamp(b.Left + (int)(b.Width * (.2 + .6 * x / 7)), 0, Width - 1) * 3;
                bs[idx] = _pixels[off];
                gs[idx] = _pixels[off + 1];
                rs[idx] = _pixels[off + 2];
                idx++;
            }
        }
        rs.Sort(); gs.Sort(); bs.Sort();
        return Color.FromArgb(rs[48], gs[48], bs[48]);
    }
    public long DenseHash()
    {
        unchecked
        {
            ulong hash = 17;
            var chunks = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(_pixels);
            for (var i = 0; i < chunks.Length; i++) hash = hash * 0x9E3779B97F4A7C15UL ^ chunks[i];
            for (var i = chunks.Length * 8; i < _pixels.Length; i++) hash = hash * 31 + _pixels[i];
            return (long)hash;
        }
    }
}
