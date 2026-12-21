using System.Drawing;
using System.IO;
using System.Diagnostics;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Contracts;
using RuneshapePriceChecker.Runes;
using Xunit;
using Xunit.Abstractions;
namespace RuneshapePriceChecker.Tests.Runes;
public class RuneRecognitionRealImageTests(ITestOutputHelper output)
{
    private static readonly int[] Centers = Enumerable.Range(0, 8).Select(i => (int)Math.Round(17.5 + i * 47.2)).ToArray();
    private static readonly string[][] Truth = [["Volcanic", "Lightning", "Earth", "Tempest"], ["Volcanic", "Earth", "Stone", "Opulent"], ["Volcanic", "Sky", "Momentum", "Opulent"], ["Volcanic", "Momentum", "Rage", "Opulent"], ["Volcanic", "Bloodletting", "Momentum", "Opulent"], ["Volcanic", "Vision"], ["Volcanic", "Fire"], ["Volcanic", "Fire"]];
    private static Bitmap Example()
    {
        using var stream = typeof(RuneCatalog).Assembly.GetManifestResourceStream("RuneshapePriceChecker.img.example.png")!;
        using var original = new Bitmap(stream);
        return original.Clone(new Rectangle(49, 117, 497, 536), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
    }
    [Fact]
    public void All26RealGlyphsAndEightAvoidRows()
    {
        using var image = Example(); var locator = new RuneTileLocator();
        var watch = Stopwatch.StartNew();
        var rows = new RuneBorderClassifier().Classify(image, locator.Locate(image, Centers, 1080, 49));
        var advice = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(Enumerable.Repeat("unknown reward", 8).ToArray(), DateTimeOffset.UtcNow, RowRunes: rows), new AdvisorOptions());
        watch.Stop(); output.WriteLine($"Single scan including advisor: {watch.Elapsed.TotalMilliseconds:F3} ms");
        foreach (var row in rows) output.WriteLine($"{row.RowIndex}: " + string.Join("; ", row.Tiles.Select(t => $"{t.RuneName ?? "?"} {t.Score:F3}/{t.SecondBestScore:F3} {t.Bounds} {t.BorderKind} R-B={t.RedMinusBlue}")));
        Assert.Equal(26, rows.Sum(r => r.Tiles.Count));
        for (var i = 0; i < 8; i++) { Assert.Equal(Truth[i], rows[i].Tiles.Select(t => t.RuneName)); Assert.Equal(RuneBorderKind.BlueInscribed, rows[i].Tiles[0].BorderKind); }
        Assert.All(advice.Rows, r => Assert.Equal(RowVerdict.AvoidRed, r.Verdict)); Assert.Contains("Volcanic", advice.RemnantWarning);
    }
    [Fact]
    public void EmptyParchmentHasNoTiles()
    {
        using var image = new Bitmap(497, 536); using var g = Graphics.FromImage(image); g.Clear(Color.FromArgb(160, 140, 100));
        Assert.All(new RuneTileLocator().Locate(image, Centers, 1080, 49), r => Assert.Empty(r.Tiles));
    }
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void GoldColumnsRequireConsensusAndAvoidStillWins(int goldCount)
    {
        using var image = Example(); var rows = new RuneTileLocator().Locate(image, Centers, 1080, 49);
        using (var g = Graphics.FromImage(image)) using (var pen = new Pen(Color.FromArgb(222, 182, 90), 4))
            foreach (var row in rows.Take(5)) foreach (var tile in row.Tiles.Skip(4 - goldCount)) g.DrawRectangle(pen, tile.Bounds.X + 1, tile.Bounds.Y + 1, tile.Bounds.Width - 3, tile.Bounds.Height - 3);
        var classified = new RuneBorderClassifier().Classify(image, rows);
        Assert.All(classified.Take(5), r => { Assert.Equal(GoldDetectionConfidence.Confirmed, r.GoldConfidence); Assert.Equal(goldCount, r.Tiles.Count(t => t.BorderKind == RuneBorderKind.GoldCarry)); });
        var advice = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(Enumerable.Repeat("unknown", 8).ToArray(), DateTimeOffset.UtcNow, RowRunes: classified), new());
        Assert.All(advice.Rows, r => Assert.Equal(RowVerdict.AvoidRed, r.Verdict));
        var safe = classified[1] with { RowIndex = 0, Tiles = classified[1].Tiles.Select((t, i) => i == 0 ? t with { RuneName = "Fire" } : t).ToArray() };
        var safeAdvice = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(["unknown"], DateTimeOffset.UtcNow, RowRunes: [safe]), new());
        Assert.Equal("CARRY Opulent #1", safeAdvice.Rows[0].Text);
        Assert.All(new RuneBorderClassifier().Classify(image, rows, false), r => { Assert.Equal(GoldDetectionConfidence.Uncertain, r.GoldConfidence); Assert.DoesNotContain(r.Tiles, t => t.BorderKind == RuneBorderKind.GoldCarry); });
    }
    [Fact]
    public void HoverOutlineNeverClaimsGold()
    {
        using var image = Example(); var rows = new RuneTileLocator().Locate(image, Centers, 1080, 49);
        using (var g = Graphics.FromImage(image)) using (var pen = new Pen(Color.FromArgb(205, 190, 147), 3))
        { g.DrawRectangle(pen, 1, rows[2].Tiles[0].Bounds.Top - 2, 490, 37); foreach (var tile in rows[2].Tiles) g.DrawRectangle(pen, tile.Bounds); }
        Assert.All(new RuneBorderClassifier().Classify(image, rows), r => Assert.DoesNotContain(r.Tiles, t => t.BorderKind == RuneBorderKind.GoldCarry));
    }
    [Fact]
    public void DenseHashDetectsSingleBorderPixelChange()
    {
        using var image = Example(); var before = RuneTileLocator.ComputeDenseFrameHash(image); var c = image.GetPixel(10, 10); image.SetPixel(10, 10, Color.FromArgb(c.R ^ 1, c.G, c.B)); Assert.NotEqual(before, RuneTileLocator.ComputeDenseFrameHash(image));
    }
    [Fact]
    public void CacheInvalidatesOnBorderAndGeometryChanges()
    {
        using var image = Example(); var locator = new RuneTileLocator();
        var rows = locator.Locate(image, Centers, 1080, 49);
        Assert.Same(rows, locator.Locate(image, Centers, 1080, 49));
        image.SetPixel(10, 10, Color.Magenta);
        var changed = locator.Locate(image, Centers, 1080, 49); Assert.NotSame(rows, changed);
        Assert.NotSame(changed, locator.Locate(image, Centers.Select(y => y + 1).ToArray(), 1080, 49));
    }
    [Theory]
    [InlineData(900)]
    [InlineData(1440)]
    [InlineData(2160)]
    public void ScaledImagesKeepAll26Glyphs(int height)
    {
        using var image = Example(); var u = height / 1080.0;
        using var scaled = new Bitmap(image, new Size((int)Math.Round(image.Width * u), (int)Math.Round(image.Height * u)));
        var rows = new RuneTileLocator().Locate(scaled, Centers.Select(y => (int)Math.Round(y * u)).ToArray(), height, (int)Math.Round(49 * u));
        for (var i = 0; i < 8; i++) Assert.Equal(Truth[i], rows[i].Tiles.Select(t => t.RuneName));
    }
    [Fact]
    public void PublicHoveredScreenshotWhenAvailableHasNoGold()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "RuneshapePriceChecker.csproj"))) root = root.Parent;
        var path = Path.Combine(root!.FullName, ".git", "agent-handoffs", "driver-remnant-advisor", "evidence", "L1", "web", "img", "rsui2.jpg");
        if (!File.Exists(path)) { output.WriteLine("Optional public screenshot absent; synthetic hover test remains mandatory."); return; }
        using var image = new Bitmap(path);
        var rows = new RuneTileLocator().Locate(image, Enumerable.Range(0, 4).Select(i => 416 + i * 95).ToArray(), 2160, 0);
        Assert.Equal(16, rows.Sum(r => r.Tiles.Count));
        var classified = new RuneBorderClassifier().Classify(image, rows);
        Assert.All(classified, r => Assert.DoesNotContain(r.Tiles, t => t.BorderKind == RuneBorderKind.GoldCarry));
    }
    [Fact]
    public void ControllerLayoutSearchesStripAboveText()
    {
        using var image = Example();
        var rows = new RuneTileLocator().Locate(image, Centers.Select(y => y + 36).ToArray(), 1080, 49, true);
        for (var i = 0; i < 8; i++) Assert.Equal(Truth[i], rows[i].Tiles.Select(t => t.RuneName));
    }
    [Fact]
    public void Real1440pGoldCarryScreenshotRecognizesAll24TilesAndConfirmsGoldColumnZero()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "RuneshapePriceChecker.csproj"))) root = root.Parent;
        var path = Path.Combine(root!.FullName, "tests", "fixtures", "real-gold-1440p.png");
        using var image = new Bitmap(path);
        var rowCenters = Enumerable.Range(0, 7).Select(i => 92 + i * 63).ToArray();
        var rewards = new[] { "1x Cyclonic Alloy", "3x Orb of Alchemy", "3x Glassblower's Bauble", "1x Expansive Alloy", "2x Glassblower's Bauble", "3x Regal Orb", "2x Exalted Orb" };
        var rows = new RuneBorderClassifier().Classify(image, new RuneTileLocator().Locate(image, rowCenters, 1440, 14));
        var advice = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(rewards, DateTimeOffset.UtcNow, RowRunes: rows), new AdvisorOptions());
        for (var i = 0; i < rows.Count; i++)
            output.WriteLine($"{i} ({rewards[i]}): [{advice.Rows[i].Verdict}] {advice.Rows[i].Text} | " + string.Join("; ", rows[i].Tiles.Select(t => $"{t.RuneName ?? "?"} {t.Bounds} {t.BorderKind} RB={t.RedMinusBlue} M={t.MaxChannel}")));
        Assert.Equal(24, rows.Sum(r => r.Tiles.Count));
        Assert.All(rows, r =>
        {
            Assert.Equal(GoldDetectionConfidence.Confirmed, r.GoldConfidence);
            Assert.Equal(RuneBorderKind.GoldCarry, r.Tiles[0].BorderKind);
            Assert.Equal(RuneBorderKind.Plain, r.Tiles[1].BorderKind);
            Assert.Equal(RuneBorderKind.BlueInscribed, r.Tiles[2].BorderKind);
            if (r.Tiles.Count > 3) Assert.Equal(RuneBorderKind.Plain, r.Tiles[3].BorderKind);
            Assert.All(r.Tiles, t => Assert.Equal(RuneMatchKind.Recognized, t.MatchKind));
        });
    }
    [Fact]
    public void Real1440pSixRuneTallRowsFindGoldPowerSlotAboveText()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "RuneshapePriceChecker.csproj"))) root = root.Parent;
        var path = Path.Combine(root!.FullName, "tests", "fixtures", "real-6rune-1440p.png");
        using var image = new Bitmap(path);
        var rowCenters = new[] { 230, 337 };
        var rewards = new[] { "1x Uhtred's Saga", "3x Greater Chaos Orb" };
        var rows = new RuneBorderClassifier().Classify(image, new RuneTileLocator().Locate(image, rowCenters, 1440, 0));
        var advice = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(rewards, DateTimeOffset.UtcNow, RowRunes: rows), new AdvisorOptions());
        for (var i = 0; i < rows.Count; i++)
            output.WriteLine($"{i} ({rewards[i]}): [{advice.Rows[i].Verdict}] {advice.Rows[i].Text} | " + string.Join("; ", rows[i].Tiles.Select(t => $"{t.RuneName ?? "?"} {t.Score:F2} {t.BorderKind} RB={t.RedMinusBlue} M={t.MaxChannel}")));
        Assert.Equal(12, rows.Sum(r => r.Tiles.Count));
        Assert.Equal(["Ward", "Vision", "Stone", "Arcane", "Wisdom", "Time"], rows[0].Tiles.Select(t => t.RuneName));
        Assert.Equal(["Oath", "Ward", "Rage", "Volcanic", "Opulent", "Time"], rows[1].Tiles.Select(t => t.RuneName));
        Assert.All(rows, r =>
        {
            Assert.Equal(GoldDetectionConfidence.Confirmed, r.GoldConfidence);
            Assert.Equal(RuneBorderKind.GoldCarry, r.Tiles[1].BorderKind);
            Assert.Equal(RuneBorderKind.BlueInscribed, r.Tiles[5].BorderKind);
            Assert.All(r.Tiles.Where((_, c) => c != 1 && c != 5), t => Assert.Equal(RuneBorderKind.Plain, t.BorderKind));
        });
        Assert.Equal(RowVerdict.CarefulAmber, advice.Rows[0].Verdict);
        Assert.Contains("Power: Vision", advice.Rows[0].Text);
        Assert.Equal(RowVerdict.AvoidRed, advice.Rows[1].Verdict);
        Assert.Contains("Volcanic", advice.Rows[1].Text);
        Assert.Contains("Power: Ward", advice.Rows[1].Text);
    }
    [Fact]
    public void Real1440pFiveRowMixedScreenshotHasNoPhantomTilesAndRecommendsReroll()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "RuneshapePriceChecker.csproj"))) root = root.Parent;
        var path = Path.Combine(root!.FullName, "tests", "fixtures", "real-5row-1440p.png");
        using var image = new Bitmap(path);
        var rowCenters = new[] { 147, 210, 273, 336, 399 };
        var rewards = new[] { "3x Greater Orb of Augmentation", "1x Uncut Spirit Gem (Level 19)", "1x Lesser Jeweller's Orb", "3x Regal Orb", "2x Exalted Orb" };
        // Warmup once, then measure cold-cache scan latency.
        _ = new RuneTileLocator().Locate(image, rowCenters, 1440, 0);
        var sw = Stopwatch.StartNew();
        var located = new RuneTileLocator().Locate(image, rowCenters, 1440, 0);
        var tLocate = sw.Elapsed.TotalMilliseconds;
        var rows = new RuneBorderClassifier().Classify(image, located);
        var tClassify = sw.Elapsed.TotalMilliseconds - tLocate;
        var prices = new Dictionary<int, decimal> { [0] = 0.1m, [1] = 1.5m, [2] = 0.05m, [3] = 0.2m, [4] = 0.15m };
        var advice = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(rewards, DateTimeOffset.UtcNow, RowRunes: rows), new AdvisorOptions(), prices, divineChaosValue: 26m);
        output.WriteLine($"Locate={tLocate:F1}ms Classify={tClassify:F1}ms Action={advice.Action} Banner={advice.ActionBanner}");
        for (var i = 0; i < rows.Count; i++)
            output.WriteLine($"{i} ({rewards[i]}): [{advice.Rows[i].Verdict}] {advice.Rows[i].Text} | " +
                string.Join("; ", rows[i].Tiles.Select(t => $"{t.RuneName ?? "?"}({t.MatchKind}) {t.Score:F3}/{t.SecondBestScore:F3} {t.BorderKind}")));
        Assert.Equal([5, 5, 3, 3, 3], rows.Select(r => r.Tiles.Count));
        Assert.All(rows.SelectMany(r => r.Tiles), t => Assert.Equal(RuneMatchKind.Recognized, t.MatchKind));
        Assert.Equal(RowVerdict.AvoidRed, advice.Rows[0].Verdict);
        Assert.Equal(RowVerdict.CarefulAmber, advice.Rows[1].Verdict);
        Assert.Equal(RowVerdict.AvoidRed, advice.Rows[2].Verdict);
        Assert.Equal(RowVerdict.CarefulAmber, advice.Rows[3].Verdict);
        Assert.Equal(RowVerdict.CarefulAmber, advice.Rows[4].Verdict);
        Assert.Equal(RemnantAction.RerollLiquidVerisium, advice.Action);
    }
    [Fact]
    public void Real1440pThreeDivineTallRowPicksThreeDivineOverTwoDivine()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "RuneshapePriceChecker.csproj"))) root = root.Parent;
        var path = Path.Combine(root!.FullName, "tests", "fixtures", "real-3div-1440p.png");
        using var image = new Bitmap(path);
        var rowCenters = new[] { 181, 236, 299 };
        var rewards = new[] { "3x Divine Orb", "2x Divine Orb", "1x Divine Orb" };
        var located = new RuneTileLocator().Locate(image, rowCenters, 1440, 0);
        var rows = new RuneBorderClassifier().Classify(image, located);
        var prices = new Dictionary<int, decimal> { [0] = 78m, [1] = 52m, [2] = 26m };
        var opts = new AdvisorOptions { AllowOneTimeSoftAvoid = true, HardAvoidRunes = "Bloodletting", MinKeepDropChaos = 2m };
        var advice = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(rewards, DateTimeOffset.UtcNow, RowRunes: rows), opts, prices, divineChaosValue: 26m);
        Assert.Equal([6, 5, 4], rows.Select(r => r.Tiles.Count));
        Assert.All(rows.SelectMany(r => r.Tiles), t => Assert.Equal(RuneMatchKind.Recognized, t.MatchKind));
        Assert.Equal(RemnantAction.RunBest, advice.Action);
        Assert.Equal(0, advice.BestPickRowIndex);
        Assert.Contains("3x Divine Orb", advice.ActionBanner);
        Assert.Contains("1x Celestial", advice.ActionBanner);
    }
}
