using System.Numerics;

namespace RuneshapePriceChecker.Runes;

/// <summary>Normalized glyph correlation, independent of OCR and native imaging libraries.</summary>
public sealed class RuneGlyphMatcher(RuneCatalog? catalog = null)
{
    private sealed class Scratch
    {
        public readonly float[] Pixels = new float[RuneRecognitionConstants.MaskSize * RuneRecognitionConstants.MaskSize];
        public readonly float[] Background = new float[RuneRecognitionConstants.MaskSize * RuneRecognitionConstants.MaskSize];
        public readonly float[] Dark = new float[RuneRecognitionConstants.MaskSize * RuneRecognitionConstants.MaskSize];
        public readonly float[] Metallic = new float[RuneRecognitionConstants.MaskSize * RuneRecognitionConstants.MaskSize];
        public readonly float[] BlurTemp = new float[RuneRecognitionConstants.MaskSize * RuneRecognitionConstants.MaskSize];
        public readonly float[] BlurTransposed = new float[RuneRecognitionConstants.MaskSize * RuneRecognitionConstants.MaskSize];
        public readonly float[] BlurResult = new float[RuneRecognitionConstants.MaskSize * RuneRecognitionConstants.MaskSize];
        public readonly float[] Padded = new float[RuneRecognitionConstants.MaskSize + 40];
    }

    [ThreadStatic]
    private static Scratch? t_scratch;
    private static Scratch GetScratch() => t_scratch ??= new Scratch();

    private readonly (string Name, float[] Mask)[] _templates = (catalog ?? RuneCatalog.Default).Runes
        .Select(r => (r.DisplayName, r.Mask is float[] arr ? arr : r.Mask.ToArray())).ToArray();
    public RuneGlyphMatch Match(Bitmap image, Rectangle bounds) => Match(new RunePixels(image), bounds);
    internal RuneGlyphMatch Match(RunePixels image, Rectangle bounds)
    {
        var s = GetScratch();
        var pixels = s.Pixels;
        if (!image.SampleGrayGrid(bounds, pixels)) return new(null, 0, 0, RuneMatchKind.Blank);
        BlurInto(pixels, s.Background, 6, s);
        var dark = s.Dark;
        float maxBright = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            var diff = s.Background[i] - pixels[i];
            if (diff > 0) dark[i] = diff;
            else
            {
                dark[i] = 0;
                if (-diff > maxBright) maxBright = -diff;
            }
        }
        var match = Score(dark, s);
        if (match.Kind != RuneMatchKind.Recognized && maxBright >= 6f)
        {
            // Bright metallic glyphs (e.g. silver Wisdom, gold Opulent) are brighter than parchment
            // inside their dark outline, so abs(background - pixel) recovers their full stroke.
            var metallic = s.Metallic;
            for (var i = 0; i < pixels.Length; i++) metallic[i] = Math.Abs(s.Background[i] - pixels[i]);
            var alt = Score(metallic, s);
            if (alt.Kind == RuneMatchKind.Recognized && alt.Score > match.Score) match = alt;
        }
        return match;
    }
    private RuneGlyphMatch Score(float[] signal, Scratch s)
    {
        var pixels = s.BlurResult;
        BlurInto(signal, pixels, .5, s);
        Normalize(pixels);
        float best = -1, second = -1;
        string? name = null;
        var vecCount = Vector<float>.Count;
        var len = pixels.Length;
        foreach (var (displayName, mask) in _templates)
        {
            var vSum = Vector<float>.Zero;
            var i = 0;
            for (; i <= len - vecCount; i += vecCount)
                vSum += new Vector<float>(pixels, i) * new Vector<float>(mask, i);
            var score = Vector.Sum(vSum);
            for (; i < len; i++) score += pixels[i] * mask[i];
            if (score > best) { second = best; best = score; name = displayName; }
            else if (score > second) second = score;
        }
        var kind = best < RuneRecognitionConstants.BlankScore ? RuneMatchKind.Blank :
            best >= RuneRecognitionConstants.AcceptScore && best - second >= RuneRecognitionConstants.MinimumLead ? RuneMatchKind.Recognized : RuneMatchKind.Unknown;
        return new(kind == RuneMatchKind.Recognized ? name : null, best, second, kind);
    }
    private static void Normalize(float[] a)
    {
        float sum = 0;
        for (var i = 0; i < a.Length; i++) sum += a[i];
        var mean = sum / a.Length;
        double norm = 0;
        for (var i = 0; i < a.Length; i++) { var v = a[i] - mean; a[i] = v; norm += v * v; }
        var scale = (float)(1 / Math.Sqrt(norm + 1e-12));
        var vScale = new Vector<float>(scale);
        var vecCount = Vector<float>.Count;
        var idx = 0;
        for (; idx <= a.Length - vecCount; idx += vecCount)
            (new Vector<float>(a, idx) * vScale).CopyTo(a, idx);
        for (; idx < a.Length; idx++) a[idx] *= scale;
    }
    private static readonly float[] Kernel6 = Kernel(6);
    private static readonly float[] KernelHalf = Kernel(.5);
    private static float[] Kernel(double sigma)
    {
        var radius = (int)Math.Ceiling(sigma * 3); var k = new float[radius * 2 + 1];
        for (var i = -radius; i <= radius; i++) k[i + radius] = (float)Math.Exp(-i * i / (2 * sigma * sigma));
        var sum = k.Sum(); for (var i = 0; i < k.Length; i++) k[i] /= sum; return k;
    }
    private static void BlurInto(float[] a, float[] result, double sigma, Scratch s)
    {
        const int n = 32;
        var k = sigma > 1 ? Kernel6 : KernelHalf;
        var radius = k.Length / 2;
        var temp = s.BlurTemp;
        var transposed = s.BlurTransposed;
        var padded = s.Padded;
        static int Reflect(int x) { while (x < 0 || x >= n) x = x < 0 ? -x : 2 * n - 2 - x; return x; }
        void Horizontal(float[] source, float[] destination)
        {
            var count = Vector<float>.Count;
            for (var y = 0; y < n; y++)
            {
                var row = y * n;
                for (var x = -radius; x < 0; x++) padded[x + radius] = source[row + Reflect(x)];
                Array.Copy(source, row, padded, radius, n);
                for (var x = n; x < n + radius; x++) padded[x + radius] = source[row + Reflect(x)];
                for (var x = 0; x < n; x += count)
                {
                    var sum = Vector<float>.Zero;
                    for (var j = 0; j < k.Length; j++) sum += new Vector<float>(padded, x + j) * k[j];
                    sum.CopyTo(destination, row + x);
                }
            }
        }
        Horizontal(a, temp);
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) transposed[x * n + y] = temp[y * n + x];
        Horizontal(transposed, temp);
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) result[y * n + x] = temp[x * n + y];
    }
}

internal sealed class RunePixels
{
    private readonly byte[] _pixels;
    private readonly int _stride;
    internal byte[] RawBytes => _pixels;
    internal int Stride => _stride;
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
    public int LumAt(int x, int y) { var i = Math.Clamp(y, 0, Height - 1) * _stride + Math.Clamp(x, 0, Width - 1) * 3; return (_pixels[i] + _pixels[i + 1] + _pixels[i + 2]) / 3; }
    public bool SampleGrayGrid(Rectangle bounds, float[] dest)
    {
        const int n = RuneRecognitionConstants.MaskSize;
        var maxX = Width - 1;
        var maxY = Height - 1;
        var startX = bounds.X + bounds.Width * .12;
        var stepX = bounds.Width * .76 / n;
        var startY = bounds.Y + bounds.Height * .12;
        var stepY = bounds.Height * .76 / n;
        float min = float.MaxValue, max = float.MinValue;
        var idx = 0;
        for (var y = 0; y < n; y++)
        {
            var sy = startY + y * stepY;
            var iy0 = (int)Math.Floor(sy);
            var dy = (float)(sy - iy0);
            var y0 = Math.Clamp(iy0, 0, maxY) * _stride;
            var y1 = Math.Clamp(iy0 + 1, 0, maxY) * _stride;
            var wy0 = 1f - dy;
            for (var x = 0; x < n; x++)
            {
                var sx = startX + x * stepX;
                var ix0 = (int)Math.Floor(sx);
                var dx = (float)(sx - ix0);
                var x0 = Math.Clamp(ix0, 0, maxX) * 3;
                var x1 = Math.Clamp(ix0 + 1, 0, maxX) * 3;
                var i00 = y0 + x0; var i10 = y0 + x1;
                var i01 = y1 + x0; var i11 = y1 + x1;
                var l00 = .299f * _pixels[i00 + 2] + .587f * _pixels[i00 + 1] + .114f * _pixels[i00];
                var l10 = .299f * _pixels[i10 + 2] + .587f * _pixels[i10 + 1] + .114f * _pixels[i10];
                var l01 = .299f * _pixels[i01 + 2] + .587f * _pixels[i01 + 1] + .114f * _pixels[i01];
                var l11 = .299f * _pixels[i11 + 2] + .587f * _pixels[i11 + 1] + .114f * _pixels[i11];
                var g = (l00 * (1f - dx) + l10 * dx) * wy0 + (l01 * (1f - dx) + l11 * dx) * dy;
                dest[idx++] = g;
                if (g < min) min = g;
                if (g > max) max = g;
            }
        }
        return max - min >= 1f;
    }
    public bool HasInteriorContrast(Rectangle b, int minRange)
    {
        var min = 255; var max = 0;
        var maxX = Width - 1; var maxY = Height - 1;
        for (var y = 0; y < 8; y++)
        {
            var py = Math.Clamp(b.Top + (int)(b.Height * (.15 + .7 * y / 7)), 0, maxY) * _stride;
            for (var x = 0; x < 8; x++)
            {
                var off = py + Math.Clamp(b.Left + (int)(b.Width * (.15 + .7 * x / 7)), 0, maxX) * 3;
                var v = (_pixels[off] + _pixels[off + 1] + _pixels[off + 2]) / 3;
                if (v < min) min = v;
                if (v > max) max = v;
                if (max - min >= minRange) return true;
            }
        }
        return false;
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
