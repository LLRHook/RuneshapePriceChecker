using Microsoft.Extensions.Logging;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Contracts;
using RuneshapePriceChecker.Pricing;

namespace RuneshapePriceChecker.Runes;

public enum RowVerdict { AvoidRed, CarryS, HasCarryS, CarefulAmber, CheckRunes, Safe }
public sealed record RowRuneAdvice(int RowIndex, RowVerdict Verdict, string Text, IReadOnlyList<string> Runes,
    IReadOnlyList<string> CarrySRunes, IReadOnlyList<string> CarriedRunes, bool FullyRead, bool FromRecipe, int? CarryRank);
public sealed record RemnantAdvice(IReadOnlyList<RowRuneAdvice> Rows, string? RemnantWarning, int? BestPickRowIndex);

public sealed class RemnantAdvisor(RuneCatalog? catalog = null, ILogger<RemnantAdvisor>? logger = null)
{
    private readonly RuneCatalog _catalog = catalog ?? RuneCatalog.Default;
    public RemnantAdvice Evaluate(LeagueWindowSnapshot snapshot, AdvisorOptions options, IReadOnlyDictionary<int, decimal>? chaosPrices = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled) return new([], null, null);
        var tiers = _catalog.ResolveTiers(options); var priority = _catalog.ResolvePriority(options);
        int Rank(string name) { for (var i = 0; i < priority.Count; i++) if (priority[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i + 1; return int.MaxValue; }
        var advice = new List<RowRuneAdvice>(); var inscribedAvoid = new HashSet<string>();
        foreach (var scan in snapshot.RowRunes ?? [])
        {
            var tiles = scan.Tiles; var names = tiles.Select(t => t.RuneName).ToArray();
            var complete = tiles.Count > 0 && tiles.All(t => t.MatchKind == RuneMatchKind.Recognized && t.RuneName != null);
            var fromRecipe = false;
            if (scan.RowIndex >= 0 && scan.RowIndex < snapshot.ItemNames.Count)
            {
                var item = ItemNameParser.ParseDetectedItem(snapshot.ItemNames[scan.RowIndex]);
                var recipe = (item.Level > 0 ? _catalog.FindRecipe($"{item.Name} (Level {item.Level})", item.Quantity) : null)
                    ?? _catalog.FindRecipe(item.Name, item.Quantity);
                if (recipe != null && recipe.Runes.All(n => _catalog.Find(n) != null))
                {
                    if (recipe.Runes.Count > names.Length) complete = false;
                    if (complete && !names.SequenceEqual(recipe.Runes)) logger?.LogWarning("Rune recipe disagrees with confident glyphs at row {Row}; keeping glyphs", scan.RowIndex);
                    else if (!complete)
                    {
                        // Preserve every confident glyph, including an Avoid rune, when filling gaps.
                        var count = Math.Max(names.Length, recipe.Runes.Count); var merged = new string?[count];
                        for (var i = 0; i < count; i++) merged[i] = i < names.Length && names[i] != null ? names[i] : i < recipe.Runes.Count ? recipe.Runes[i] : null;
                        names = merged; complete = names.All(n => n != null); fromRecipe = true;
                    }
                }
            }
            RuneTier Tier(string n) => tiers.GetValueOrDefault(n, RuneTier.Fine);
            var known = names.OfType<string>().ToArray();
            var avoid = known.Where(n => Tier(n) == RuneTier.Avoid).Distinct().ToArray();
            var s = known.Where(n => Tier(n) == RuneTier.CarryS).Distinct().OrderBy(Rank).ToArray();
            var careful = known.Where(n => Tier(n) == RuneTier.Careful).Distinct().ToArray();
            var carried = scan.GoldConfidence == GoldDetectionConfidence.Confirmed && options.ExperimentalGoldBorderDetection
                ? tiles.Select((t, i) => (t, i)).Where(p => p.t.BorderKind == RuneBorderKind.GoldCarry && p.i < names.Length && names[p.i] != null).Select(p => names[p.i]!).ToArray() : [];
            foreach (var (tile, i) in tiles.Select((t, i) => (t, i)))
                if (tile.BorderKind == RuneBorderKind.BlueInscribed && i < names.Length && names[i] is { } name && Tier(name) == RuneTier.Avoid) inscribedAvoid.Add(name);
            var carriedS = carried.Where(n => Tier(n) == RuneTier.CarryS).OrderBy(Rank).ToArray();
            RowVerdict verdict; string text;
            var powerLabel = carried.Length > 0 ? "Power: " + string.Join(", ", carried) : null;
            if (avoid.Length > 0)
            {
                verdict = RowVerdict.AvoidRed;
                text = "DO NOT RUN: " + string.Join(", ", avoid);
                if (carried.Any(n => Tier(n) == RuneTier.Avoid)) text += " (CARRIES " + string.Join(", ", carried.Where(n => Tier(n) == RuneTier.Avoid)) + ")";
                else if (powerLabel is not null) text += " | " + powerLabel;
            }
            else if (!complete) { verdict = RowVerdict.CheckRunes; text = "CHECK RUNES" + (s.Length > 0 ? " (S: " + string.Join(", ", s) + ")" : ""); }
            else if (carriedS.Length > 0) { verdict = RowVerdict.CarryS; text = $"CARRY {carriedS[0]} #{Rank(carriedS[0])}"; }
            else if (carried.Any(n => Tier(n) == RuneTier.Careful)) { verdict = RowVerdict.CarefulAmber; text = "CARRIES " + string.Join(", ", carried.Where(n => Tier(n) == RuneTier.Careful)); }
            else if (powerLabel is not null)
            {
                if (careful.Length > 0) { verdict = RowVerdict.CarefulAmber; text = "Careful: " + string.Join(", ", careful) + " | " + powerLabel; }
                else if (s.Length > 0) { verdict = RowVerdict.Safe; text = powerLabel + " | S: " + string.Join(", ", s); }
                else { verdict = RowVerdict.Safe; text = powerLabel; }
            }
            else if (s.Length > 0) { verdict = RowVerdict.HasCarryS; text = "S: " + string.Join(", ", s) + (scan.GoldConfidence == GoldDetectionConfidence.Uncertain || !options.ExperimentalGoldBorderDetection ? " (carry ?)" : ""); }
            else if (careful.Length > 0) { verdict = RowVerdict.CarefulAmber; text = "Careful: " + string.Join(", ", careful); }
            else if (!complete) { verdict = RowVerdict.CheckRunes; text = "CHECK RUNES"; }
            else { verdict = RowVerdict.Safe; text = ""; }
            advice.Add(new(scan.RowIndex, verdict, text, Array.AsReadOnly(known), Array.AsReadOnly(s), Array.AsReadOnly(carried), complete, fromRecipe, carriedS.Length > 0 ? Rank(carriedS[0]) : carried.Length == 0 && s.Length > 0 ? Rank(s[0]) : null));
        }
        var detected = advice.Where(a => a.Runes.Count > 0 || snapshot.RowRunes!.Any(r => r.RowIndex == a.RowIndex && r.Tiles.Count > 0)).ToArray();
        var warningRunes = inscribedAvoid.Count > 0 ? inscribedAvoid : detected.Length > 0 && detected.All(a => a.Verdict == RowVerdict.AvoidRed) ? detected.SelectMany(a => a.Runes.Where(n => tiers[n] == RuneTier.Avoid)).ToHashSet() : [];
        var best = advice.Where(a => a.FullyRead && a.Verdict != RowVerdict.AvoidRed && a.Verdict != RowVerdict.CheckRunes)
            .OrderBy(a => a.Verdict == RowVerdict.CarryS ? 0 : a.Verdict == RowVerdict.HasCarryS ? 1 : 2).ThenBy(a => a.CarryRank ?? int.MaxValue)
            .ThenByDescending(a => chaosPrices?.GetValueOrDefault(a.RowIndex) ?? 0).ThenBy(a => a.RowIndex).FirstOrDefault();
        return new(advice.AsReadOnly(), warningRunes.Count > 0 ? "DO NOT RUN THIS REMNANT: " + string.Join(", ", warningRunes.Order()) : null, best?.RowIndex);
    }
}
