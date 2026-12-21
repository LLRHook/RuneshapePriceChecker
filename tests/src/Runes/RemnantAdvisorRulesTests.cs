using System.Drawing;
using Microsoft.Extensions.Configuration;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Contracts;
using RuneshapePriceChecker.Runes;
using Xunit;
namespace RuneshapePriceChecker.Tests.Runes;
public class RemnantAdvisorRulesTests
{
    private static RuneTileScanResult Tile(string? name, bool gold = false, bool blue = false) => new(new Rectangle(0, 0, 33, 33), name, name is null ? .45f : .9f, .1f, name is null ? RuneMatchKind.Unknown : RuneMatchKind.Recognized, gold ? RuneBorderKind.GoldCarry : blue ? RuneBorderKind.BlueInscribed : RuneBorderKind.Plain);
    private static RowRuneScanResult Row(int i, string?[] names, int gold = -1, GoldDetectionConfidence confidence = GoldDetectionConfidence.Confirmed) => new(i, names.Select((n, c) => Tile(n, c == gold)).ToArray(), confidence);
    private static RemnantAdvice Evaluate(params RowRuneScanResult[] rows) => new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(Enumerable.Repeat("unknown", rows.Length).ToArray(), DateTimeOffset.UtcNow, RowRunes: rows), new());
    [Theory]
    [InlineData("Toxic", false, RowVerdict.AvoidRed, "DO NOT RUN: Toxic")]
    [InlineData("Toxic", true, RowVerdict.AvoidRed, "DO NOT RUN: Toxic (CARRIES Toxic)")]
    [InlineData("Opulent", true, RowVerdict.CarryS, "CARRY Opulent #1")]
    [InlineData("Stone", true, RowVerdict.CarefulAmber, "CARRIES Stone")]
    [InlineData("Opulent", false, RowVerdict.HasCarryS, "S: Opulent")]
    [InlineData("Stone", false, RowVerdict.CarefulAmber, "Careful: Stone")]
    [InlineData("Fire", false, RowVerdict.Safe, "")]
    [InlineData(null, false, RowVerdict.CheckRunes, "CHECK RUNES")]
    public void VerdictPriority(string? name, bool gold, RowVerdict expected, string text)
    { var result = Evaluate(Row(0, [name], gold ? 0 : -1)); Assert.Equal(expected, result.Rows[0].Verdict); Assert.Equal(text, result.Rows[0].Text); }
    [Fact]
    public void AvoidOverridesUncarriedSAndPreservesCarryInfo()
    { var result = Evaluate(Row(0, ["Toxic", "Opulent"], 1)); Assert.Equal(RowVerdict.AvoidRed, result.Rows[0].Verdict); Assert.Contains("Opulent", result.Rows[0].CarrySRunes); Assert.Null(result.BestPickRowIndex); }
    [Fact]
    public void UnknownIsNeverSafeOrBestPick()
    { var result = Evaluate(Row(0, ["Fire", null]), Row(1, ["Opulent", null])); Assert.Equal(RowVerdict.CheckRunes, result.Rows[0].Verdict); Assert.False(result.Rows[1].FullyRead); Assert.Null(result.BestPickRowIndex); }
    [Theory]
    [InlineData(-1)] [InlineData(0)]
    public void UnknownBesideSAlwaysRequiresCheckEvenWithConfirmedCarry(int gold)
    {
        var result = Evaluate(Row(0, ["Opulent", null], gold));
        Assert.Equal(RowVerdict.CheckRunes, result.Rows[0].Verdict);
        Assert.Equal("CHECK RUNES (S: Opulent)", result.Rows[0].Text);
        Assert.Null(result.BestPickRowIndex);
    }
    [Fact]
    public void PriorityBeatsPricesAndDuplicateNamesUseRowIndex()
    {
        var rows = new[] { Row(0, ["Power"], 0), Row(1, ["Opulent"], 0), Row(2, ["Opulent"]) };
        var snapshot = new LeagueWindowSnapshot(["duplicate", "duplicate", "duplicate"], DateTimeOffset.UtcNow, RowRunes: rows);
        var result = new RemnantAdvisor().Evaluate(snapshot, new(), new Dictionary<int, decimal> { { 0, 999 }, { 1, 1 }, { 2, 10000 } });
        Assert.Equal(1, result.BestPickRowIndex); Assert.Equal(3, result.Rows.Count);
    }
    [Fact]
    public void UnconfirmedPriorityThenPriceBreaksTies()
    {
        var rows = new[] { Row(0, ["Power"]), Row(1, ["Opulent"]), Row(2, ["Opulent"]) };
        var result = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(["same", "same", "same"], DateTimeOffset.UtcNow, RowRunes: rows), new(), new Dictionary<int, decimal> { { 0, 999 }, { 1, 1 }, { 2, 2 } });
        Assert.Equal(2, result.BestPickRowIndex);
    }
    [Theory]
    [InlineData(GoldDetectionConfidence.None, "S: Opulent")]
    [InlineData(GoldDetectionConfidence.Uncertain, "S: Opulent (carry ?)")]
    public void NoConfirmedGoldNeverClaimsCarry(GoldDetectionConfidence confidence, string expected)
    { Assert.Equal(expected, Evaluate(Row(0, ["Opulent"], 0, confidence)).Rows[0].Text); }
    [Fact]
    public void InscribedAvoidWarnsEvenWithSafeOtherRow()
    {
        var row = new RowRuneScanResult(0, [Tile("Volcanic", blue: true)]); var result = Evaluate(row, Row(1, ["Fire"])); Assert.Contains("Volcanic", result.RemnantWarning);
    }
    [Fact]
    public void AllAvoidRowsWarnAndSafeRowSuppressesWholeWarning()
    { Assert.NotNull(Evaluate(Row(0, ["Toxic"]), Row(1, ["Celestial"])).RemnantWarning); Assert.Null(Evaluate(Row(0, ["Toxic"]), Row(1, ["Fire"])).RemnantWarning); }
    [Fact]
    public void RecipeFillsUnknownButConfidentGlyphWins()
    {
        var recipe = RuneCatalog.Default.Recipes.First();
        var names = new[] { recipe.RewardName }; var snapshot = new LeagueWindowSnapshot(names, DateTimeOffset.UtcNow, RowRunes: [Row(0, [null])]);
        var result = new RemnantAdvisor().Evaluate(snapshot, new()); Assert.True(result.Rows[0].FromRecipe); Assert.Equal(recipe.Runes, result.Rows[0].Runes);
        result = new RemnantAdvisor().Evaluate(snapshot with { RowRunes = [Row(0, Enumerable.Repeat<string?>("Fire", recipe.Runes.Count).ToArray())] }, new()); Assert.False(result.Rows[0].FromRecipe); Assert.Equal(Enumerable.Repeat("Fire", recipe.Runes.Count), result.Rows[0].Runes);
        result = new RemnantAdvisor().Evaluate(snapshot with { RowRunes = [Row(0, ["Toxic", null])] }, new()); Assert.Equal(RowVerdict.AvoidRed, result.Rows[0].Verdict);
    }
    [Fact]
    public void CatalogAndNormalizedTemplatesAreComplete()
    {
        var catalog = RuneCatalog.Default; Assert.Equal(33, catalog.Runes.Count); Assert.Equal(324, catalog.Recipes.Count); Assert.Null(catalog.Find("Bait"));
        foreach (var rune in catalog.Runes) { Assert.Equal(1024, rune.Mask.Count); Assert.InRange(Math.Abs(rune.Mask.Sum()), 0, .001); Assert.InRange(rune.Mask.Sum(v => v * v), .999, 1.001); Assert.NotEmpty(rune.EffectSummary); }
    }
    [Fact]
    public void OptionsBinderDoesNotDuplicatePriorityAndCustomTierWins()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { { "Advisor:CarryPriority", "Power,Power,Opulent" }, { "Advisor:RuneTiers:Opulent", "Avoid" } }).Build();
        var options = new AdvisorOptions(); config.GetSection("Advisor").Bind(options); config.GetSection("Advisor").Bind(options);
        Assert.Equal(new[] { "Power", "Opulent" }, RuneCatalog.Default.ResolvePriority(options)); Assert.Equal(RuneTier.Avoid, RuneCatalog.Default.ResolveTiers(options)["Opulent"]);
        Assert.Null(new AdvisorOptions().RuneTiers); Assert.All(new[] { "Wisdom", "Rebirth", "Fire", "Cold", "Lightning", "Life", "Ward", "Protective", "Adaptive", "Prismatic", "Tempest", "Vision" }, n => Assert.Equal(RuneTier.Fine, RuneCatalog.Default.ResolveTiers(new())[n]));
    }
    [Fact]
    public void DisabledAdvisorReturnsNothing()
    { Assert.Empty(new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(["unknown"], DateTimeOffset.UtcNow, RowRunes: [Row(0, ["Toxic"])]), new() { Enabled = false }).Rows); }
    [Fact]
    public void RecipeQuantitiesRemainDistinctAndBaitNeverBecomesSafe()
    {
        var catalog = RuneCatalog.Default;
        Assert.NotEqual(catalog.FindRecipe("Artificer's Orb", 1)!.Runes, catalog.FindRecipe("Artificer's Orb", 2)!.Runes);
        Assert.NotNull(catalog.FindRecipe("Artificer's Orb", 3));
        var result = new RemnantAdvisor().Evaluate(new LeagueWindowSnapshot(["Krillson's Bay Key"], DateTimeOffset.UtcNow, RowRunes: [Row(0, [null])]), new());
        Assert.Equal(RowVerdict.CheckRunes, result.Rows[0].Verdict);
        Assert.Null(Evaluate(Row(0, ["Toxic"]), Row(1, [null])).RemnantWarning);
    }
}
