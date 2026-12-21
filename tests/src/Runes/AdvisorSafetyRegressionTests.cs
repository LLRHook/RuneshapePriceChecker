using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Contracts;
using RuneshapePriceChecker.OCR;
using RuneshapePriceChecker.Overlay;
using RuneshapePriceChecker.Runes;
using Xunit;
using Xunit.Abstractions;
namespace RuneshapePriceChecker.Tests.Runes;
public class AdvisorSafetyRegressionTests(ITestOutputHelper output)
{
    private static readonly int[] Centers = Enumerable.Range(0, 8).Select(i => (int)Math.Round(17.5 + i * 47.2)).ToArray();
    private static Bitmap Example() { using var s = typeof(RuneCatalog).Assembly.GetManifestResourceStream("RuneshapePriceChecker.img.example.png")!; using var b = new Bitmap(s); return b.Clone(new Rectangle(49, 117, 497, 536), System.Drawing.Imaging.PixelFormat.Format24bppRgb); }
    private static string Describe(RowRuneScanResult r) => string.Join(",", r.Tiles.Select(t => $"{t.RuneName ?? "?"}({t.Score:F2},{t.BorderKind},{t.RedMinusBlue},{t.MaxChannel})"));
    // Swap a tile for a copy of another real tile, so row 4 is Opulent,Bloodletting,Momentum,Opulent
    private static Bitmap WithSafeFirstTile(out IReadOnlyList<RowRuneScanResult> rows)
    {
        var img = Example(); rows = new RuneTileLocator().Locate(img, Centers, 1080, 49);
        var from = rows[4].Tiles[3].Bounds; var to = rows[4].Tiles[0].Bounds;
        using var t = img.Clone(from, img.PixelFormat); using var g = Graphics.FromImage(img); g.DrawImage(t, to); return img;
    }
    [Fact] public void CoveredMiddleTileNeverBecomesBest()
    {
        foreach (var mode in new[] { "flat-dark", "flat-parchment", "dark-60%", "cursor", "dark-top-half", "white-text-tooltip" })
        {
            using var img = WithSafeFirstTile(out var rows0); var b = rows0[4].Tiles[1].Bounds;
            using (var g = Graphics.FromImage(img))
            {
                if (mode == "flat-dark") g.FillRectangle(Brushes.Black, b);
                if (mode == "flat-parchment") { using var brush = new SolidBrush(Color.FromArgb(160, 140, 100)); g.FillRectangle(brush, b); }
                if (mode == "dark-60%") g.FillRectangle(Brushes.Black, b.X, b.Y, b.Width, b.Height * 6 / 10);
                if (mode == "dark-top-half") g.FillRectangle(Brushes.Black, b.X, b.Y, b.Width, b.Height / 2);
                if (mode == "cursor") { var p = new[] { new Point(b.X + 6, b.Y + 3), new Point(b.X + 6, b.Y + 30), new Point(b.X + 14, b.Y + 23), new Point(b.X + 28, b.Y + 23) }; g.FillPolygon(Brushes.Gainsboro, p); using var pen = new Pen(Color.Black, 2); g.DrawPolygon(pen, p); }
                if (mode == "white-text-tooltip") { g.FillRectangle(Brushes.Black, b); using var f = new Font("Segoe UI", 9); g.DrawString("Bleed", f, Brushes.White, b.X, b.Y + 8); }
            }
            var row = new RuneBorderClassifier().Classify(img, new RuneTileLocator().Locate(img, Centers, 1080, 49))[4] with { RowIndex = 0 };
            var adv = new RemnantAdvisor().Evaluate(new(["unknown reward"], DateTimeOffset.UtcNow, RowRunes: [row]), new());
            Assert.Equal(RowVerdict.CheckRunes, adv.Rows[0].Verdict); Assert.Null(adv.BestPickRowIndex);
            var recipeAdvice = new RemnantAdvisor().Evaluate(new(["Ancient Rune of the Horde"], DateTimeOffset.UtcNow, RowRunes: [row]), new());
            Assert.Equal(RowVerdict.AvoidRed, recipeAdvice.Rows[0].Verdict); Assert.Null(recipeAdvice.BestPickRowIndex);
            var a = adv.Rows[0]; var badge = PricingOverlayRenderer.BuildBadge(a, adv.BestPickRowIndex == 0, new());
            output.WriteLine($"{mode}: tiles={Describe(row)} => {a.Verdict} fully={a.FullyRead} best={adv.BestPickRowIndex} PILL='{badge?.Text}' fill={badge?.Fill}");
        }
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void CoveredLastTileWithoutRecipeRequiresCheck(bool tooltip)
    {
        using var img = WithSafeFirstTile(out var rows);
        var b = rows[4].Tiles[3].Bounds;
        using (var g = Graphics.FromImage(img))
        {
            // Remove the other Avoid so that an unreadable terminal slot is the only safety signal.
            using var opulent = img.Clone(b, img.PixelFormat);
            g.DrawImage(opulent, rows[4].Tiles[1].Bounds);
            if (tooltip) { g.FillRectangle(Brushes.Black, b); using var font = new Font("Segoe UI", 9); g.DrawString("Bleed", font, Brushes.White, b.X, b.Y + 8); }
            else { var p = new[] { new Point(b.X+6,b.Y+3), new Point(b.X+6,b.Y+30), new Point(b.X+14,b.Y+23), new Point(b.X+28,b.Y+23) }; g.FillPolygon(Brushes.Gainsboro,p); using var pen = new Pen(Color.Black,2); g.DrawPolygon(pen,p); }
        }
        var row = new RuneTileLocator().Locate(img,Centers,1080,49)[4] with { RowIndex = 0 };
        Assert.Equal(4,row.Tiles.Count); Assert.Equal(RuneMatchKind.Unknown,row.Tiles[3].MatchKind);
        var advice = new RemnantAdvisor().Evaluate(new(["unmatched"],DateTimeOffset.UtcNow,RowRunes:[row]),new());
        Assert.Equal(RowVerdict.CheckRunes,advice.Rows[0].Verdict); Assert.Null(advice.BestPickRowIndex);
    }
    [Fact] public void EveryRecipePrefixIncludesHiddenAvoid()
    {
        var cat = RuneCatalog.Default; var tiers = cat.ResolveTiers(new());
        var hits = cat.Recipes.Where(r => r.Runes.All(n => cat.Find(n) != null)).SelectMany(r => Enumerable.Range(1, r.Runes.Count - 1).Select(k => (r, k)))
            .Where(p => p.r.Runes.Skip(p.k).Any(n => tiers[n] == RuneTier.Avoid) && !p.r.Runes.Take(p.k).Any(n => tiers[n] == RuneTier.Avoid)).ToArray();
        var bad = 0; string? ex = null;
        foreach (var (r, k) in hits)
        {
            var tiles = r.Runes.Take(k).Select(n => new RuneTileScanResult(new(0, 0, 33, 33), n, .9f, .1f, RuneMatchKind.Recognized)).ToArray();
            var name = r.Quantity > 1 ? $"{r.Quantity}x {r.RewardName}" : r.RewardName;
            var adv = new RemnantAdvisor().Evaluate(new([name], DateTimeOffset.UtcNow, RowRunes: [new(0, tiles)]), new());
            if (adv.Rows[0].Verdict != RowVerdict.AvoidRed) { bad++; if (adv.Rows[0].Verdict == RowVerdict.HasCarryS) ex ??= $"{name}: recipe={string.Join(",", r.Runes)} seen={k} => {adv.Rows[0].Text} best={adv.BestPickRowIndex}"; }
        }
        Assert.Equal(241, hits.Length); Assert.Equal(0, bad);
        output.WriteLine($"prefix cases={hits.Length} notRed={bad} example={ex}");
    }
    [Fact] public void DebugBoxesPreserveBorderClassificationAtEveryResolution()
    {
        foreach (var h in new[] { 1080, 1440, 2160 })
        {
            using var src = Example(); var u = h / 1080.0; using var img = new Bitmap(src, new Size((int)Math.Round(src.Width * u), (int)Math.Round(src.Height * u)));
            var ys = Centers.Select(y => (int)Math.Round(y * u)).ToArray(); var ox = (int)Math.Round(49 * u);
            var before = new RuneBorderClassifier().Classify(img, new RuneTileLocator().Locate(img, ys, h, ox));
            using (var g = Graphics.FromImage(img)) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; foreach (var e in DebugOverlayService.BuildRuneDebugEntries(before, true)) { using var p = new Pen(e.Color, 1); g.DrawRectangle(p, e.Bounds); } }
            var after = new RuneBorderClassifier().Classify(img, new RuneTileLocator().Locate(img, ys, h, ox));
            Assert.Equal(before.SelectMany(r => r.Tiles).Select(t => t.BorderKind), after.SelectMany(r => r.Tiles).Select(t => t.BorderKind));
            output.WriteLine($"{h}: changedKinds={before.Zip(after).Sum(p => p.First.Tiles.Zip(p.Second.Tiles).Count(t => t.First.BorderKind != t.Second.BorderKind))} changedMetrics={before.Zip(after).Sum(p => p.First.Tiles.Zip(p.Second.Tiles).Count(t => t.First.RedMinusBlue != t.Second.RedMinusBlue || t.First.MaxChannel != t.Second.MaxChannel))}\n  B {Describe(before[1])}\n  A {Describe(after[1])}");
        }
    }
    [Theory] [InlineData("")] [InlineData("12")] [InlineData("x")] [InlineData("rejected text")]
    public void UnreadableRewardKeepsRuneAdviceAndExactBounds(string text)
    {
        var r = (OcrLeagueWindowReader)RuntimeHelpers.GetUninitializedObject(typeof(OcrLeagueWindowReader));
        void Set(string n, object v) => typeof(OcrLeagueWindowReader).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(r, v);
        static RowRuneScanResult Row(int i, string n) => new(i, [new(new(0, 0, 33, 33), n, .9f, .1f, RuneMatchKind.Recognized)]);
        Set("_lastRowRunes", new[] { Row(0, "Opulent"), Row(1, "Toxic") }); Set("_lastOcrRowYPositions", new[] { 10, 57 }); Set("_lastOcrRowHeights", new[] { 17, 19 });
        var (names, ys) = OcrTextPostProcessor.ExtractFromRowTexts(["Mind Rune", text], [10, 57]);
        if (text == "rejected text") { names = names.Take(1).ToArray(); ys = ys.Take(1).ToArray(); }
        (names, ys) = r.PreserveRuneRows(names, ys);
        Assert.Equal(new[] { "Mind Rune", "" }, names); Assert.Equal(new[] { 10, 57 }, ys);
        var bounds = r.MapRowBounds(ys); Assert.Equal(new Rectangle(0,57,0,19), bounds[1]);
        var mapped = (IReadOnlyList<RowRuneScanResult>)typeof(OcrLeagueWindowReader).GetMethod("MapRuneRows", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(r, [ys])!;
        var adv = new RemnantAdvisor().Evaluate(new(names, DateTimeOffset.UtcNow, ys, RowRunes: mapped), new());
        Assert.Equal(RowVerdict.AvoidRed, adv.Rows[1].Verdict); Assert.Contains("Toxic", adv.Rows[1].Text);
        var snapshot = new LeagueWindowSnapshot(names, DateTimeOffset.UtcNow, ys, RowRunes: mapped, RowBounds: bounds);
        var entries = PricingOverlayRenderer.BuildEntries(snapshot, new Dictionary<string,PriceQuote?>(), bounds.ToList(), new(), adv, new());
        var red = Assert.Single(entries.Where(e => e.RowY == 57)); Assert.Equal(19, red.RowHeight); Assert.Equal(Color.FromArgb(185,28,28), red.Badge!.Fill);
        Assert.Null(new RuneshapePriceChecker.Pricing.InMemoryPricingCache(null!, null!, null!).TryGetPriceQuote(names[1]));
        Assert.Equal("", RuneshapePriceChecker.Pricing.ItemNameParser.ParseDetectedItem(names[1]).Name);
        var banner = typeof(RuneshapePriceChecker.App.LeaguePricingWorker).GetMethod("BuildUnpriceableBanner", BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.Null(banner.Invoke(null, [names, "poe2scout", null]));
        var allRed = mapped.Select(row => row with { Tiles = row.Tiles.Select(tile => tile with { RuneName = "Toxic" }).ToArray() }).ToArray();
        Assert.Contains("Toxic", new RemnantAdvisor().Evaluate(snapshot with { RowRunes = allRed }, new()).RemnantWarning);
        output.WriteLine($"names={string.Join("|", names)} advice={string.Join("|", adv.Rows.Select(x => x.RowIndex + ":" + x.Verdict))} (Toxic row 1 recognized but unread text)");
    }
    [Fact] public void GoldColumnOneIsConfirmedIncludingTwoTileRows()
    {
        using var img = Example(); var rows = new RuneTileLocator().Locate(img, Centers, 1080, 49);
        using (var g = Graphics.FromImage(img)) using (var pen = new Pen(Color.FromArgb(222, 182, 90), 4)) foreach (var row in rows) { var t = row.Tiles[1].Bounds; g.DrawRectangle(pen, t.X + 1, t.Y + 1, t.Width - 3, t.Height - 3); }
        var classified = new RuneBorderClassifier().Classify(img, rows);
        Assert.Equal(8, classified.Count); Assert.All(classified, r => { Assert.Equal(GoldDetectionConfidence.Confirmed, r.GoldConfidence); Assert.Equal(RuneBorderKind.GoldCarry, r.Tiles[1].BorderKind); });
        foreach (var r in classified) output.WriteLine($"{r.RowIndex} {r.GoldConfidence} {Describe(r)}");
    }
    [Theory] [InlineData(1080)] [InlineData(1440)] [InlineData(2160)]
    public void BlankPrecheckRetainsIsolatedOcclusion(int height)
    {
        var u = height / 1080.0;
        using var image = new Bitmap((int)(497*u), (int)(536*u));
        var centers = Centers.Select(y => (int)Math.Round(y*u)).ToArray();
        using (var graphics = Graphics.FromImage(image))
        {
            graphics.Clear(Color.Tan);
            graphics.FillRectangle(Brushes.Black,(int)Math.Round(8*u),centers[1]-(int)Math.Round(16.5*u),(int)Math.Round(33*u),(int)Math.Round(33*u));
        }
        var rows = new RuneTileLocator().Locate(image,centers,height,(int)Math.Round(49*u));
        Assert.Equal(RuneMatchKind.Unknown,Assert.Single(rows[1].Tiles).MatchKind);
        Assert.All(rows.Where(r => r.RowIndex != 1),r => Assert.Empty(r.Tiles));
    }
    [Fact]
    public void GoldTwoTileOnlyPanelUsesParchmentFallback()
    {
        using var image = Example();
        var rows = new RuneTileLocator().Locate(image,Centers,1080,49).Select(r => r with { Tiles = r.Tiles.Take(2).ToArray() }).ToArray();
        using (var graphics = Graphics.FromImage(image)) using (var pen = new Pen(Color.FromArgb(222,182,90),4))
            foreach (var row in rows) { var b = row.Tiles[1].Bounds; graphics.DrawRectangle(pen,b.X+1,b.Y+1,b.Width-3,b.Height-3); }
        Assert.All(new RuneBorderClassifier().Classify(image,rows),r => { Assert.Equal(GoldDetectionConfidence.Confirmed,r.GoldConfidence); Assert.Equal(RuneBorderKind.GoldCarry,r.Tiles[1].BorderKind); });
    }
    [Fact] public void BlankAndPopulatedTimingAtEveryResolution()
    {
        foreach (var h in new[] { 1080, 1440, 2160 })
        {
            using var src = Example(); var u = h / 1080.0; using var img = new Bitmap(src, new Size((int)Math.Round(src.Width * u), (int)Math.Round(src.Height * u)));
            var ys = Centers.Select(y => (int)Math.Round(y * u)).ToArray(); var ts = new List<double>(); var tb = new List<double>();
            using var blank = new Bitmap(img.Width, img.Height); using (var g = Graphics.FromImage(blank)) g.Clear(Color.Tan);
            for (var i = 0; i < 5; i++) { var w = Stopwatch.StartNew(); var populated = new RuneBorderClassifier().Classify(img, new RuneTileLocator().Locate(img, ys, h, (int)Math.Round(49 * u))); Assert.Equal(26,populated.Sum(r => r.Tiles.Count)); ts.Add(w.Elapsed.TotalMilliseconds); w.Restart(); var empty = new RuneTileLocator().Locate(blank, ys, h, (int)Math.Round(49 * u)); Assert.All(empty, r => Assert.Empty(r.Tiles)); tb.Add(w.Elapsed.TotalMilliseconds); }
            output.WriteLine($"{h}: scan median {ts.Order().ElementAt(2):F0} ms; 8 blank rows median {tb.Order().ElementAt(2):F0} ms");
        }
    }
}
