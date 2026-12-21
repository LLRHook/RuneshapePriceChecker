using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using RuneshapePriceChecker.OCR;
using Xunit;
using Xunit.Abstractions;

namespace RuneshapePriceChecker.Tests.OCR;

public sealed class WindowsOcrEngineTests(ITestOutputHelper output)
{
    private static Bitmap RenderRow(string text)
    {
        var bmp = new Bitmap(900, 96, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        using var font = new Font("Segoe UI", 36, FontStyle.Regular, GraphicsUnit.Pixel);
        g.DrawString(text, font, Brushes.Black, 16, 18);
        return bmp;
    }

    [Fact]
    public void RecognizeBatch_MultipleRowsInParallel_MatchesExpectedTextWithoutComException()
    {
        var engine = new WindowsOcrEngine("eng");
        var labels = new[]
        {
            "3x Greater Orb of Augmentation",
            "1x Uncut Spirit Gem (Level 19)",
            "1x Lesser Jeweller's Orb",
            "3x Regal Orb",
            "2x Exalted Orb",
            "1x Divine Orb"
        };
        var bitmaps = labels.Select(RenderRow).ToArray();
        try
        {
            // Warmup once, then measure live parallel batch speed.
            _ = engine.RecognizeBatch(bitmaps);
            var sw = Stopwatch.StartNew();
            var results = engine.RecognizeBatch(bitmaps);
            sw.Stop();
            output.WriteLine($"RecognizeBatch(6 rows): {sw.Elapsed.TotalMilliseconds:F1} ms");
            for (var i = 0; i < labels.Length; i++)
            {
                output.WriteLine($"  [{i}] '{results[i]}'");
                Assert.Contains(labels[i].Split(' ')[^1], results[i], StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            foreach (var b in bitmaps) b.Dispose();
        }
    }

    [Fact]
    public void FusedZeroBitmapPipeline_Real1440pFiveRowScreenshot_RecognizesAllRowsFast()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "RuneshapePriceChecker.csproj"))) root = root.Parent;
        var path = Path.Combine(root!.FullName, "tests", "fixtures", "real-5row-1440p.png");
        using var full = new Bitmap(path);
        using var cropPanel = full.Clone(new Rectangle(69, 105, 663, 715), PixelFormat.Format24bppRgb);
        var opts = new OcrOptions();
        var engine = new WindowsOcrEngine("eng");

        // Warmup once, then measure end-to-end fused preprocessing + row detection + parallel OCR.
        var rpWarm = new RuneshapePriceChecker.Runes.RunePixels(cropPanel);
        var binWarm = OcrImagePreprocessor.PreprocessTextRegionBytes(rpWarm.RawBytes, rpWarm.Width, rpWarm.Height, rpWarm.Stride, opts);
        var cropWarm = OcrImagePreprocessor.FindContentBoundsBinary(binWarm, rpWarm.Width, rpWarm.Height, (int)(rpWarm.Width * opts.PanelLeftFraction));
        var (ysWarm, hsWarm) = OcrPipeline.DetectRowPositionsBinary(binWarm, rpWarm.Width, rpWarm.Height, cropWarm);
        _ = engine.RecognizeRowsFromBinary(binWarm, rpWarm.Width, rpWarm.Height, cropWarm, ysWarm, hsWarm);

        var sw = Stopwatch.StartNew();
        var rp = new RuneshapePriceChecker.Runes.RunePixels(cropPanel);
        var binary = OcrImagePreprocessor.PreprocessTextRegionBytes(rp.RawBytes, rp.Width, rp.Height, rp.Stride, opts);
        var tPre = sw.Elapsed.TotalMilliseconds;
        var contentCrop = OcrImagePreprocessor.FindContentBoundsBinary(binary, rp.Width, rp.Height, (int)(rp.Width * opts.PanelLeftFraction));
        var (rowYs, rowHeights) = OcrPipeline.DetectRowPositionsBinary(binary, rp.Width, rp.Height, contentCrop);
        var tDetect = sw.Elapsed.TotalMilliseconds - tPre;
        var texts = engine.RecognizeRowsFromBinary(binary, rp.Width, rp.Height, contentCrop, rowYs, rowHeights);
        var tOcr = sw.Elapsed.TotalMilliseconds - tPre - tDetect;
        output.WriteLine($"Fused 1440p 5-row: Preprocess={tPre:F1}ms Detect={tDetect:F1}ms ParallelOCR={tOcr:F1}ms Total={sw.Elapsed.TotalMilliseconds:F1}ms");
        for (var i = 0; i < texts.Length; i++) output.WriteLine($"  [{i}] '{texts[i]}'");

        Assert.Equal(5, texts.Length);
        Assert.Contains("Augmentation", texts[0], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Spirit Gem", texts[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Jeweller", texts[2], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Regal", texts[3], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Exalted", texts[4], StringComparison.OrdinalIgnoreCase);
    }
}
