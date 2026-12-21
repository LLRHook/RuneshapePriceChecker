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
    [Fact]
    public void CarryPrioritizesOverDropsAndDropsOverTwoChaosRunInsteadOfRerolling()
    {
        var advisor = new RemnantAdvisor();
        var options = new AdvisorOptions();
        var snapshot = new LeagueWindowSnapshot(["1x Good Drop", "1x Cheap Carry", "1x Brick Drop"], DateTimeOffset.UtcNow, RowRunes:
        [
            Row(0, ["Fire", "Vision"], 0),
            Row(1, ["Opulent", "Fire"], 0),
            Row(2, ["Volcanic", "Fire"], 0)
        ]);
        // S-tier carry always prioritized over drops (even > 2c or >= 1d); Avoid row still ignored!
        var withCarry = advisor.Evaluate(snapshot, options, new Dictionary<int, decimal> { [0] = 50m, [1] = 0.5m, [2] = 500m }, divineChaosValue: 26m);
        Assert.Equal(RemnantAction.RunBest, withCarry.Action);
        Assert.Equal(1, withCarry.BestPickRowIndex);
        Assert.Contains("CARRY Opulent", withCarry.ActionBanner);

        // No S-tier carry: > 2c drop runs; <= 2c drop triggers Liquid Verisium reroll!
        var noCarrySnap = new LeagueWindowSnapshot(["1x Drop A", "1x Drop B"], DateTimeOffset.UtcNow, RowRunes:
        [
            Row(0, ["Fire", "Vision"], 0),
            Row(1, ["Ward", "Cold"], 0)
        ]);
        var over2c = advisor.Evaluate(noCarrySnap, options, new Dictionary<int, decimal> { [0] = 2.5m, [1] = 1m }, divineChaosValue: 26m);
        Assert.Equal(RemnantAction.RunBest, over2c.Action);
        Assert.Equal(0, over2c.BestPickRowIndex);
        Assert.Contains("1x Drop A (2.5c)", over2c.ActionBanner);

        var atOrBelow2c = advisor.Evaluate(noCarrySnap, options, new Dictionary<int, decimal> { [0] = 2.0m, [1] = 1m }, divineChaosValue: 26m);
        Assert.Equal(RemnantAction.RerollLiquidVerisium, atOrBelow2c.Action);
        Assert.Null(atOrBelow2c.BestPickRowIndex);
    }
    [Fact]
    public void GarbagePromptsRerollOnceThenEvaluatesRerolledRemnantIntoRunOrIgnore()
    {
        var advisor = new RemnantAdvisor();
        var tracker = new RemnantRerollTracker();
        var options = new AdvisorOptions();
        var t0 = DateTimeOffset.UtcNow;
        var garbage1 = new LeagueWindowSnapshot(["1x Cheap A", "1x Cheap B"], t0, RowRunes:
        [
            new(0, [Tile("Fire", gold: true), Tile("Tidal", blue: true)], GoldDetectionConfidence.Confirmed),
            new(1, [Tile("Ward", gold: true), Tile("Tidal", blue: true)], GoldDetectionConfidence.Confirmed)
        ]);
        var prices = new Dictionary<int, decimal> { [0] = 1.5m, [1] = 0.5m };
        // 1st click: garbage -> REROLL (Liquid Verisium)
        var first = tracker.Evaluate(advisor, garbage1, options, prices, 150m, t0);
        Assert.Equal(RemnantAction.RerollLiquidVerisium, first.Action);
        Assert.Null(first.BestPickRowIndex);
        // Re-opening the same un-rerolled Remnant still recommends REROLL
        var same = tracker.Evaluate(advisor, garbage1, options, prices, 150m, t0.AddSeconds(4));
        Assert.Equal(RemnantAction.RerollLiquidVerisium, same.Action);
        // Transient cursor occlusion does not wipe pending reroll state
        var occluded = new LeagueWindowSnapshot(["1x Cheap A"], t0.AddSeconds(6), RowRunes:
        [
            new(0, [Tile(null)], GoldDetectionConfidence.None)
        ]);
        Assert.Equal(RemnantAction.CheckRunes, tracker.Evaluate(advisor, occluded, options, prices, 150m, t0.AddSeconds(6)).Action);
        // After Liquid Verisium reroll (even if the Blue socketed rune changed!) into STILL garbage -> IGNORE / SKIP
        var garbage2 = new LeagueWindowSnapshot(["1x Cheap C", "1x Cheap D"], t0.AddSeconds(8), RowRunes:
        [
            new(0, [Tile("Cold", gold: true), Tile("Arcane", blue: true)], GoldDetectionConfidence.Confirmed),
            new(1, [Tile("Life", gold: true), Tile("Arcane", blue: true)], GoldDetectionConfidence.Confirmed)
        ]);
        var stillBad = tracker.Evaluate(advisor, garbage2, options, prices, 150m, t0.AddSeconds(8));
        Assert.Equal(RemnantAction.IgnoreRemnant, stillBad.Action);
        Assert.Null(stillBad.BestPickRowIndex);
        // Staying on rerolled Remnant stays IGNORE
        Assert.Equal(RemnantAction.IgnoreRemnant, tracker.Evaluate(advisor, garbage2, options, prices, 150m, t0.AddSeconds(10)).Action);
        // Moving to a 3rd distinct Remnant resets to fresh REROLL, then rerolling into Opulent -> RUN IT!
        var nextRemnant = new LeagueWindowSnapshot(["1x Cheap E"], t0.AddSeconds(15), RowRunes:
        [
            new(0, [Tile("Vision", gold: true), Tile("Tidal", blue: true)], GoldDetectionConfidence.Confirmed)
        ]);
        Assert.Equal(RemnantAction.RerollLiquidVerisium, tracker.Evaluate(advisor, nextRemnant, options, prices, 150m, t0.AddSeconds(15)).Action);
        var rerolledGood = new LeagueWindowSnapshot(["1x Cheap F"], t0.AddSeconds(20), RowRunes:
        [
            new(0, [Tile("Opulent", gold: true), Tile("Tidal", blue: true)], GoldDetectionConfidence.Confirmed)
        ]);
        var good = tracker.Evaluate(advisor, rerolledGood, options, prices, 150m, t0.AddSeconds(20));
        Assert.Equal(RemnantAction.RunBest, good.Action);
        Assert.Equal(0, good.BestPickRowIndex);
        Assert.Contains("REROLLED -> RUN IT", good.ActionBanner);
        // Inscribed Avoid immediately says IGNORE (never waste Liquid Verisium)
        var inscribedAvoid = new LeagueWindowSnapshot(["1x Anything"], t0, RowRunes:
        [
            new(0, [Tile("Fire", gold: true), Tile("Volcanic", blue: true)], GoldDetectionConfidence.Confirmed)
        ]);
        Assert.Equal(RemnantAction.IgnoreRemnant, advisor.Evaluate(inscribedAvoid, options, prices, 150m).Action);
    }
    [Fact]
    public void AllowOneTimeSoftAvoidToleratesOneTimeVolcanicForSCarryOrDivineButNeverBloodlettingOrCarriedAvoid()
    {
        var advisor = new RemnantAdvisor();
        var options = new AdvisorOptions { AllowOneTimeSoftAvoid = true, HardAvoidRunes = "Bloodletting" };
        // Row 0: Opulent carried + one-time Volcanic (not carried) -> RUN IT!
        // Row 1: Opulent carried + Bloodletting -> NEVER RUN!
        // Row 2: Volcanic carried + Opulent carried -> NEVER RUN (would carry Volcanic forward)!
        var snapshot = new LeagueWindowSnapshot(["1x Cheap A", "1x Cheap B", "1x Cheap C"], DateTimeOffset.UtcNow, RowRunes:
        [
            new(0, [Tile("Opulent", gold: true), Tile("Volcanic")], GoldDetectionConfidence.Confirmed),
            new(1, [Tile("Opulent", gold: true), Tile("Bloodletting")], GoldDetectionConfidence.Confirmed),
            new(2, [Tile("Opulent", gold: true), Tile("Volcanic", gold: true)], GoldDetectionConfidence.Confirmed)
        ]);
        var res = advisor.Evaluate(snapshot, options, new Dictionary<int, decimal> { [0] = 5m, [1] = 500m, [2] = 500m }, divineChaosValue: 150m);
        Assert.Equal(RemnantAction.RunBest, res.Action);
        Assert.Equal(0, res.BestPickRowIndex);
        Assert.Equal(RowVerdict.CarryS, res.Rows[0].Verdict);
        Assert.Contains("! 1x Volcanic", res.ActionBanner);
        Assert.Equal(RowVerdict.AvoidRed, res.Rows[1].Verdict);
        Assert.Equal(RowVerdict.AvoidRed, res.Rows[2].Verdict);

        // One-time Volcanic + 1 Div drop -> RUN IT! Bloodletting + 5 Div drop -> NEVER!
        var divSnap = new LeagueWindowSnapshot(["3x Greater Chaos Orb", "1x Mirror Shard"], DateTimeOffset.UtcNow, RowRunes:
        [
            new(0, [Tile("Ward", gold: true), Tile("Volcanic")], GoldDetectionConfidence.Confirmed),
            new(1, [Tile("Ward", gold: true), Tile("Bloodletting")], GoldDetectionConfidence.Confirmed)
        ]);
        var divRes = advisor.Evaluate(divSnap, options, new Dictionary<int, decimal> { [0] = 150m, [1] = 900m }, divineChaosValue: 150m);
        Assert.Equal(RemnantAction.RunBest, divRes.Action);
        Assert.Equal(0, divRes.BestPickRowIndex);
        Assert.Contains("! 1x Volcanic", divRes.ActionBanner);

        // Inscribed Bloodletting -> instant IGNORE; inscribed Volcanic + garbage -> REROLL (not instant ignore)
        var blueBlood = new LeagueWindowSnapshot(["1x Anything"], DateTimeOffset.UtcNow, RowRunes:
        [
            new(0, [Tile("Opulent", gold: true), Tile("Bloodletting", blue: true)], GoldDetectionConfidence.Confirmed)
        ]);
        Assert.Equal(RemnantAction.IgnoreRemnant, advisor.Evaluate(blueBlood, options, new Dictionary<int, decimal> { [0] = 500m }, 150m).Action);
        var blueVolcGarbage = new LeagueWindowSnapshot(["1x Cheap"], DateTimeOffset.UtcNow, RowRunes:
        [
            new(0, [Tile("Fire", gold: true), Tile("Volcanic", blue: true)], GoldDetectionConfidence.Confirmed)
        ]);
        Assert.Equal(RemnantAction.RerollLiquidVerisium, advisor.Evaluate(blueVolcGarbage, options, new Dictionary<int, decimal> { [0] = 1m }, 26m).Action);

        // Soft-avoid 0.5 Div tax: clean wins if gap <= 0.5d (13c at 26c/div), soft-avoid wins if gap > 0.5d!
        var tieSnap = new LeagueWindowSnapshot(["Soft Row", "Clean Row"], DateTimeOffset.UtcNow, RowRunes:
        [
            new(0, [Tile("Death", gold: true), Tile("Celestial")], GoldDetectionConfidence.Confirmed),
            new(1, [Tile("Death", gold: true), Tile("Vision")], GoldDetectionConfidence.Confirmed)
        ]);
        // Gap = 10c (< 13c = 0.5d): clean wins!
        Assert.Equal(1, advisor.Evaluate(tieSnap, options, new Dictionary<int, decimal> { [0] = 62m, [1] = 52m }, 26m).BestPickRowIndex);
        // Gap = 13c (== 0.5d): clean wins tie!
        Assert.Equal(1, advisor.Evaluate(tieSnap, options, new Dictionary<int, decimal> { [0] = 65m, [1] = 52m }, 26m).BestPickRowIndex);
        // Gap = 26c (1.0d > 0.5d, e.g. 3d vs 2d): soft-avoid 3d wins!
        Assert.Equal(0, advisor.Evaluate(tieSnap, options, new Dictionary<int, decimal> { [0] = 78m, [1] = 52m }, 26m).BestPickRowIndex);
    }
}
