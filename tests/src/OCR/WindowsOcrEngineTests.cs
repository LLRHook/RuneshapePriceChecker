using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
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
}
