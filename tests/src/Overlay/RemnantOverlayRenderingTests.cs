using System.Drawing;
using System.Text.Json;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Contracts;
using RuneshapePriceChecker.OCR;
using RuneshapePriceChecker.Overlay;
using RuneshapePriceChecker.Runes;
using Xunit;

namespace RuneshapePriceChecker.Tests.Overlay;
public class RemnantOverlayRenderingTests
{
    [Theory]
    [InlineData(200, 160)] [InlineData(10, 0)] [InlineData(-980, -1020)]
    public void BannerExtendsUpwardClampsToScreenAndPreservesRowAlignment(int captureY, int expectedY)
    {
        var screenTop = captureY < 0 ? -1080 : 0;
        var bounds = PricingOverlayRenderer.ComputeOverlayBounds(new(100,captureY,500,400), 900, 40, screenTop);
        Assert.Equal(605, bounds.X); Assert.Equal(expectedY, bounds.Y); Assert.Equal(900, bounds.Width);
        var rowY = 30; var rowOffset = captureY - bounds.Y;
        Assert.Equal(captureY + rowY, bounds.Y + rowOffset + rowY); Assert.Equal(captureY + 400, bounds.Bottom);
    }
    [Fact]
    public void LiveFormPaintsOpaqueAvoidPillPriceStrikeAndBannerOutsideCapture()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var type = typeof(PricingOverlayRenderer).GetNestedType("PriceOverlayForm", System.Reflection.BindingFlags.NonPublic)!;
                using var form = (System.Windows.Forms.Form)Activator.CreateInstance(type, true)!;
                void Set(string name, object value) => type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(form, value);
                var entries = PricingOverlayRenderer.BuildEntries(new(["one"], DateTimeOffset.UtcNow), new Dictionary<string, PriceQuote?> { ["one"] = new("9c",9,false) }, [new(0,60,100,24)], new(), new([Row(RowVerdict.AvoidRed)], "danger", null), new());
                form.Size = new Size(800,180); Set("_entries", entries); Set("_pillX", 220f); Set("_rowOffset", 30); Set("_banner", "!!! danger !!!");
                using var bitmap = new Bitmap(800,180); using var graphics = Graphics.FromImage(bitmap);
                graphics.Clear(Color.FromArgb(1,2,3));
                using var args = new System.Windows.Forms.PaintEventArgs(graphics, new Rectangle(0,0,800,180));
                type.GetMethod("OnPaint", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(form,[args]);
                Assert.Equal(Color.FromArgb(185,28,28).ToArgb(), bitmap.GetPixel(224,94).ToArgb());
                Assert.Equal(Color.FromArgb(185,28,28).ToArgb(), bitmap.GetPixel(6,5).ToArgb());
                Assert.True(Enumerable.Range(85, 35).Any(y => bitmap.GetPixel(10,y).ToArgb() == Color.FromArgb(255,92,92).ToArgb()));
                Assert.Equal(60, entries[0].RowY); Assert.True(entries[0].Badge!.StrikePrice);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (error is not null) throw new InvalidOperationException("Live advisor paint failed", error);
    }
    private static RowRuneAdvice Row(RowVerdict verdict) => new(0, verdict, verdict == RowVerdict.CheckRunes ? "CHECK RUNES (S: Opulent)" : "Opulent", ["Opulent"], ["Opulent"], [], true, false, 1);
    [Theory]
    [InlineData(RowVerdict.AvoidRed, 185, 28, 28, true, "X ")]
    [InlineData(RowVerdict.CarryS, 20, 83, 45, false, "* BEST ")]
    [InlineData(RowVerdict.HasCarryS, 15, 61, 46, false, "* BEST ")]
    [InlineData(RowVerdict.CarefulAmber, 120, 53, 15, false, "! ")]
    [InlineData(RowVerdict.CheckRunes, 55, 65, 81, false, "? ")]
    [InlineData(RowVerdict.Safe, 75, 55, 10, false, "* BEST")]
    public void EveryVerdictHasOpaqueDistinctPill(RowVerdict verdict, int red, int green, int blue, bool strike, string prefix)
    {
        var badge = PricingOverlayRenderer.BuildBadge(Row(verdict), true, new())!;
        Assert.StartsWith(prefix, badge.Text);
        Assert.Equal(Color.FromArgb(red, green, blue), badge.Fill);
        Assert.Equal(255, badge.Fill.A); Assert.Equal(255, badge.Border.A); Assert.Equal(255, badge.Foreground.A);
        Assert.Equal(strike, badge.StrikePrice);
        if (strike) Assert.Contains("S: Opulent", badge.Suffix);
    }
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void UnpricedAvoidSurvivesPricingToggle(bool showPrices)
    {
        var entries = PricingOverlayRenderer.BuildEntries(new(["unknown"], DateTimeOffset.UtcNow), new Dictionary<string, PriceQuote?>(), [new(0, 40, 100, 24)], new(), new([Row(RowVerdict.AvoidRed)], "DO NOT RUN", null), new(), showPrices);
        var entry = Assert.Single(entries); Assert.Empty(entry.Segments); Assert.True(entry.Badge!.StrikePrice); Assert.Equal(40, entry.RowY);
    }
    [Theory]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, true, false)]
    public void MasterDisableAndAdvisorOnlyVisibility(bool disabled, bool prices, bool advisor, bool expected)
    {
        Assert.Equal(expected, PricingOverlayRenderer.ShouldDisplay(new() { AllOverlaysDisabled = disabled, PricingOverlay = prices }, new() { Enabled = advisor }));
    }
    [Fact]
    public void DisabledAdvisorPreservesPriceOnlyEntriesAndNoBanner()
    {
        var snapshot = new LeagueWindowSnapshot(["one", "two"], DateTimeOffset.UtcNow);
        var prices = new Dictionary<string, PriceQuote?> { ["one"] = new("1c", 1, false) };
        var rows = new List<Rectangle> { new(0, 10, 100, 24), new(0, 40, 100, 24) };
        var baseline = PricingOverlayRenderer.BuildEntries(snapshot, prices, rows, new());
        var advice = new RemnantAdvice([Row(RowVerdict.AvoidRed)], "warning", 0);
        var options = new AdvisorOptions { Enabled = false };
        var disabled = PricingOverlayRenderer.BuildEntries(snapshot, prices, rows, new(), advice, options);
        Assert.Single(disabled); Assert.Null(disabled[0].Badge);
        Assert.Equal(baseline[0].Segments, disabled[0].Segments);
        Assert.Null(PricingOverlayRenderer.BuildBanner(advice, options));
        Assert.Empty(PricingOverlayRenderer.BuildEntries(snapshot, prices, rows, new(), advice, options, false));
    }
    [Fact]
    public void DisplaySwitchesHideTheirPillsAndBestButNeverUnknown()
    {
        var options = new AdvisorOptions { ShowAvoidWarnings = false, ShowCarryBadges = false, ShowCarefulNotes = false, ShowBestPick = false, ShowRemnantBanner = false };
        foreach (var verdict in new[] { RowVerdict.AvoidRed, RowVerdict.CarryS, RowVerdict.HasCarryS, RowVerdict.CarefulAmber, RowVerdict.Safe }) Assert.Null(PricingOverlayRenderer.BuildBadge(Row(verdict), true, options));
        Assert.Contains("CHECK RUNES", PricingOverlayRenderer.BuildBadge(Row(RowVerdict.CheckRunes), true, options)!.Text);
        Assert.Null(PricingOverlayRenderer.BuildBanner(new([], "danger", null), options));
        Assert.Equal("!!! danger !!!", PricingOverlayRenderer.BuildBanner(new([], "danger", null), new()));
        Assert.DoesNotContain("BEST", PricingOverlayRenderer.BuildBadge(Row(RowVerdict.CarryS), true, withDummy())!.Text);
    }
    private static AdvisorOptions withDummy() => new() { ShowBestPick = false };
    [Fact]
    public void HashIncludesTiersTogglesBordersAdviceAndPriority()
    {
        var snapshot = new LeagueWindowSnapshot(["one"], DateTimeOffset.UtcNow);
        var prices = new Dictionary<string, PriceQuote?>(); var options = new AdvisorOptions();
        var advice = new RemnantAdvice([Row(RowVerdict.AvoidRed)], "danger", null);
        string Hash(AdvisorOptions o, RemnantAdvice? a = null, LeagueWindowSnapshot? s = null) => PricingOverlayRenderer.BuildContentHash(s ?? snapshot, prices, a ?? advice, o);
        var first = Hash(options);
        foreach (var property in typeof(AdvisorOptions).GetProperties().Where(p => p.PropertyType == typeof(bool)))
        {
            var changed = new AdvisorOptions(); property.SetValue(changed, !(bool)property.GetValue(changed)!); Assert.NotEqual(first, Hash(changed));
        }
        Assert.NotEqual(first, Hash(new() { CarryPriority = "Power,Opulent" }));
        Assert.NotEqual(first, Hash(new() { RuneTiers = new() { ["Fire"] = "Avoid" } }));
        Assert.NotEqual(first, Hash(options, advice with { BestPickRowIndex = 0 }));
        Assert.NotEqual(first, Hash(options, advice with { RemnantWarning = null }));
        var tile = new RuneTileScanResult(new(10,10,33,33), "Fire", .9f, .1f, RuneMatchKind.Recognized);
        var withTiles = snapshot with { RowRunes = [new(0, [tile])] };
        Assert.NotEqual(Hash(options, s: withTiles), Hash(options, s: withTiles with { RowRunes = [new(0, [tile with { BorderKind = RuneBorderKind.GoldCarry }])] }));
    }
    [Theory]
    [InlineData(RuneBorderKind.BlueInscribed, RuneMatchKind.Recognized, "Cyan")]
    [InlineData(RuneBorderKind.GoldCarry, RuneMatchKind.Recognized, "Gold")]
    [InlineData(RuneBorderKind.Plain, RuneMatchKind.Recognized, "Silver")]
    [InlineData(RuneBorderKind.Plain, RuneMatchKind.Unknown, "LightCoral")]
    public void RuneTilesHaveOutsideBoundsMetricsAndToggle(RuneBorderKind border, RuneMatchKind match, string color)
    {
        var tile = new RuneTileScanResult(new(10,20,33,33), "Opulent", .91f, .1f, match, border, 44, 188);
        var rows = new RowRuneScanResult[] { new(0, [tile]) };
        var entry = Assert.Single(DebugOverlayService.BuildRuneDebugEntries(rows, true));
        Assert.Equal(new Rectangle(6,16,41,41), entry.Bounds); Assert.Equal((color == "Silver" ? Color.FromArgb(210,210,210) : color == "LightCoral" ? Color.FromArgb(255,110,110) : Color.FromName(color)).ToArgb(), entry.Color.ToArgb());
        Assert.Contains("0.91 RB=44 M=188", entry.Label); Assert.Empty(DebugOverlayService.BuildRuneDebugEntries(rows, false));
        var options = JsonSerializer.Deserialize<DebugOverlayElements>(JsonSerializer.Serialize(new DebugOverlayElements { RuneTiles = false }))!;
        Assert.False(options.RuneTiles); Assert.True(new DebugOverlayElements().RuneTiles);
    }
    [Fact]
    public void MinimalBestOnlyHighlightsOnlyWinningRowAndHidesClutter()
    {
        var minimal = new AdvisorOptions { MinimalBestOnly = true };
        var rows = new[] { Row(RowVerdict.AvoidRed) with { RowIndex = 0 }, Row(RowVerdict.CarryS) with { RowIndex = 1 }, Row(RowVerdict.CarefulAmber) with { RowIndex = 2 } };
        var runAdvice = new RemnantAdvice(rows, null, 1, RemnantAction.RunBest, "RUN IT: PICK two");
        var snapshot = new LeagueWindowSnapshot(["one", "two", "three"], DateTimeOffset.UtcNow);
        var prices = new Dictionary<string, PriceQuote?> { ["one"] = new("0.1c", 0.1m, false), ["two"] = new("5c", 5m, false), ["three"] = new("0.2c", 0.2m, false) };
        var bounds = new List<Rectangle> { new(0, 10, 100, 24), new(0, 40, 100, 24), new(0, 70, 100, 24) };

        Assert.Null(PricingOverlayRenderer.BuildBanner(runAdvice, minimal));
        Assert.Null(PricingOverlayRenderer.BuildBannerBadge(runAdvice, minimal));
        var entries = PricingOverlayRenderer.BuildEntries(snapshot, prices, bounds, new(), runAdvice, minimal);
        Assert.Null(entries[0].Badge); Assert.False(entries[0].Highlight);
        Assert.NotNull(entries[1].Badge); Assert.True(entries[1].Highlight); Assert.Contains("PICK", entries[1].Badge!.Text);
        Assert.Null(entries[2].Badge); Assert.False(entries[2].Highlight);

        var rerollAdvice = new RemnantAdvice(rows, null, null, RemnantAction.RerollLiquidVerisium, "REROLL (Liquid Verisium)");
        Assert.NotNull(PricingOverlayRenderer.BuildBannerBadge(rerollAdvice, minimal));
        var rerollEntries = PricingOverlayRenderer.BuildEntries(snapshot, prices, bounds, new(), rerollAdvice, minimal);
        Assert.All(rerollEntries, e => { Assert.Null(e.Badge); Assert.False(e.Highlight); });
    }
}
