using System.Globalization;
using Microsoft.Extensions.Logging;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Contracts;
using RuneshapePriceChecker.Pricing;

namespace RuneshapePriceChecker.Runes;

public enum RowVerdict { AvoidRed, CarryS, HasCarryS, CarefulAmber, CheckRunes, Safe }
public enum RemnantAction { RunBest, RerollLiquidVerisium, IgnoreRemnant, CheckRunes }
public sealed record RowRuneAdvice(int RowIndex, RowVerdict Verdict, string Text, IReadOnlyList<string> Runes,
    IReadOnlyList<string> CarrySRunes, IReadOnlyList<string> CarriedRunes, bool FullyRead, bool FromRecipe, int? CarryRank);
public sealed record RemnantAdvice(IReadOnlyList<RowRuneAdvice> Rows, string? RemnantWarning, int? BestPickRowIndex,
    RemnantAction Action = RemnantAction.RunBest, string? ActionBanner = null);

public sealed class RemnantAdvisor(RuneCatalog? catalog = null, ILogger<RemnantAdvisor>? logger = null)
{
    private readonly RuneCatalog _catalog = catalog ?? RuneCatalog.Default;
    public RemnantAdvice Evaluate(LeagueWindowSnapshot snapshot, AdvisorOptions options, IReadOnlyDictionary<int, decimal>? chaosPrices = null,
        decimal? divineChaosValue = null, bool alreadyRerolled = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled) return new([], null, null);
        var tiers = _catalog.ResolveTiers(options); var priority = _catalog.ResolvePriority(options);
        int Rank(string name) { for (var i = 0; i < priority.Count; i++) if (priority[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i + 1; return int.MaxValue; }
        var hardAvoidSet = (options.HardAvoidRunes ?? "Bloodletting")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var advice = new List<RowRuneAdvice>(); var inscribedAvoid = new HashSet<string>(); var softAvoidByRow = new Dictionary<int, string[]>();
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
            var carriedAvoid = carried.Where(n => Tier(n) == RuneTier.Avoid).Distinct().ToArray();
            var hardAvoid = avoid.Where(n => hardAvoidSet.Contains(n)).ToArray();
            var oneTimeSoftAvoid = options.AllowOneTimeSoftAvoid && avoid.Length > 0 && hardAvoid.Length == 0 && carriedAvoid.Length == 0;
            foreach (var (tile, i) in tiles.Select((t, i) => (t, i)))
                if (tile.BorderKind == RuneBorderKind.BlueInscribed && i < names.Length && names[i] is { } name && Tier(name) == RuneTier.Avoid
                    && (!options.AllowOneTimeSoftAvoid || hardAvoidSet.Contains(name)))
                    inscribedAvoid.Add(name);
            var carriedS = carried.Where(n => Tier(n) == RuneTier.CarryS).OrderBy(Rank).ToArray();
            RowVerdict verdict; string text;
            var powerLabel = carried.Length > 0 ? "Power: " + string.Join(", ", carried) : null;
            if (oneTimeSoftAvoid) softAvoidByRow[scan.RowIndex] = avoid;
            var softNote = oneTimeSoftAvoid ? " (! 1x " + string.Join(", ", avoid) + ")" : "";
            if (avoid.Length > 0 && !oneTimeSoftAvoid)
            {
                verdict = RowVerdict.AvoidRed;
                text = "DO NOT RUN: " + string.Join(", ", avoid);
                if (carriedAvoid.Length > 0) text += " (CARRIES " + string.Join(", ", carriedAvoid) + ")";
                else if (powerLabel is not null) text += " | " + powerLabel;
            }
            else if (!complete) { verdict = RowVerdict.CheckRunes; text = "CHECK RUNES" + (s.Length > 0 ? " (S: " + string.Join(", ", s) + ")" : ""); }
            else if (carriedS.Length > 0) { verdict = RowVerdict.CarryS; text = $"CARRY {carriedS[0]} #{Rank(carriedS[0])}{softNote}"; }
            else if (oneTimeSoftAvoid)
            {
                if (carried.Length == 0 && s.Length > 0)
                {
                    verdict = RowVerdict.HasCarryS;
                    text = "S: " + string.Join(", ", s) + (scan.GoldConfidence == GoldDetectionConfidence.Uncertain || !options.ExperimentalGoldBorderDetection ? " (carry ?)" : "") + softNote;
                }
                else
                {
                    verdict = RowVerdict.CarefulAmber;
                    text = "1x " + string.Join(", ", avoid) + (powerLabel is not null ? " | " + powerLabel : "");
                }
            }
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
        var remnantWarning = warningRunes.Count > 0 ? "DO NOT RUN THIS REMNANT: " + string.Join(", ", warningRunes.Order()) : null;

        var divRate = divineChaosValue is > 0m ? divineChaosValue.Value : 0m;
        var minDropChaos = options.MinKeepDropChaos > 0m ? options.MinKeepDropChaos : 2m;
        var softPenaltyChaos = divRate > 0m && options.SoftAvoidPenaltyDivines > 0m ? divRate * options.SoftAvoidPenaltyDivines : 0m;
        decimal ChaosOf(RowRuneAdvice a) => chaosPrices?.GetValueOrDefault(a.RowIndex) ?? 0m;
        bool IsWorthRunningDrop(RowRuneAdvice a) => ChaosOf(a) > minDropChaos;
        int SoftPenalty(RowRuneAdvice a) => softAvoidByRow.ContainsKey(a.RowIndex) ? 1 : 0;
        decimal EffectiveChaos(RowRuneAdvice a) => ChaosOf(a) - (softAvoidByRow.ContainsKey(a.RowIndex) ? softPenaltyChaos : 0m);
        string RewardLabel(RowRuneAdvice a) => a.RowIndex >= 0 && a.RowIndex < snapshot.ItemNames.Count && !string.IsNullOrWhiteSpace(snapshot.ItemNames[a.RowIndex]) ? snapshot.ItemNames[a.RowIndex] : $"Row {a.RowIndex + 1}";
        string FormatChaos(decimal chaos)
        {
            var cText = (Math.Floor(chaos * 10m) / 10m).ToString("0.#", CultureInfo.InvariantCulture) + "c";
            if (divRate > 0m && chaos >= divRate)
            {
                var dText = (Math.Floor(chaos / divRate * 10m) / 10m).ToString("0.#", CultureInfo.InvariantCulture) + "d";
                return $"{cText} / {dText}";
            }
            return cText;
        }
        var floorText = minDropChaos.ToString("0.#", CultureInfo.InvariantCulture) + "c";

        var runnable = advice.Where(a => a.FullyRead && a.Verdict != RowVerdict.AvoidRed && a.Verdict != RowVerdict.CheckRunes).ToArray();
        // Decision hierarchy: always prioritize passing on an S-tier rune first;
        // otherwise any runnable drop > MinKeepDropChaos (default 2c) is worth running;
        // otherwise garbage (reroll once with Liquid Verisium, then ignore).
        // A one-time soft-avoid pays a SoftAvoidPenaltyDivines (default 0.5d) tax when comparing options,
        // so you skip soft-avoid when clean is within 0.5d, but never give up > 0.5d to dodge it.
        var bestCarry = runnable.Where(a => a.Verdict is RowVerdict.CarryS or RowVerdict.HasCarryS)
            .OrderBy(a => a.Verdict == RowVerdict.CarryS ? 0 : 1)
            .ThenBy(a => a.CarryRank ?? int.MaxValue)
            .ThenByDescending(EffectiveChaos)
            .ThenBy(SoftPenalty)
            .ThenByDescending(ChaosOf)
            .ThenBy(a => a.RowIndex).FirstOrDefault();
        var bestDrop = runnable.Where(IsWorthRunningDrop)
            .OrderByDescending(EffectiveChaos)
            .ThenBy(SoftPenalty)
            .ThenByDescending(ChaosOf)
            .ThenBy(a => a.RowIndex).FirstOrDefault();

        RowRuneAdvice? best = null;
        var action = RemnantAction.RunBest;
        string? actionBanner = null;
        var runPrefix = alreadyRerolled ? "REROLLED -> RUN IT: " : "RUN IT: ";

        if (bestCarry is not null)
        {
            best = bestCarry;
            var detail = bestCarry.Verdict == RowVerdict.CarryS ? bestCarry.Text : bestCarry.Text + " (check gold)";
            var priceTag = ChaosOf(bestCarry) > 0m ? $" ({FormatChaos(ChaosOf(bestCarry))})" : "";
            actionBanner = $"{runPrefix}PICK {RewardLabel(bestCarry)}{priceTag} — {detail}";
        }
        else if (bestDrop is not null)
        {
            best = bestDrop;
            var extra = softAvoidByRow.TryGetValue(bestDrop.RowIndex, out var sa)
                ? " (! 1x " + string.Join(", ", sa) + ")"
                : bestDrop.Verdict == RowVerdict.CarefulAmber ? " (! Careful)" : "";
            actionBanner = $"{runPrefix}PICK {RewardLabel(bestDrop)} ({FormatChaos(ChaosOf(bestDrop))}){extra}";
        }
        else if (detected.Length > 0)
        {
            if (advice.Any(a => a.Verdict == RowVerdict.CheckRunes))
            {
                action = RemnantAction.CheckRunes;
                actionBanner = "CHECK RUNES — Unreadable tile (move cursor off runes)";
            }
            else if (inscribedAvoid.Count > 0)
            {
                action = RemnantAction.IgnoreRemnant;
                actionBanner = "IGNORE / SKIP REMNANT — Inscribed Avoid: " + string.Join(", ", inscribedAvoid.Order());
            }
            else if (alreadyRerolled)
            {
                action = RemnantAction.IgnoreRemnant;
                actionBanner = detected.All(a => a.Verdict == RowVerdict.AvoidRed)
                    ? "IGNORE / SKIP REMNANT — Reroll still all Avoid"
                    : $"IGNORE / SKIP REMNANT — Reroll still garbage (<={floorText} / no S-carry)";
            }
            else
            {
                action = RemnantAction.RerollLiquidVerisium;
                actionBanner = detected.All(a => a.Verdict == RowVerdict.AvoidRed)
                    ? "REROLL (Liquid Verisium) — All rows Avoid"
                    : $"REROLL (Liquid Verisium) — Garbage (<={floorText} / no S-carry)";
            }
        }

        return new(advice.AsReadOnly(), remnantWarning, best?.RowIndex, action, actionBanner);
    }
}

/// <summary>Tracks Liquid Verisium rerolls across clicks on the same Remnant so garbage prompts reroll once, then run or ignore.</summary>
public sealed class RemnantRerollTracker
{
    private static readonly TimeSpan RerollWindow = TimeSpan.FromSeconds(25);
    private string? _pendingRerollRows;
    private string? _rerolledRows;
    private DateTimeOffset _updatedAt;

    public RemnantAdvice Evaluate(RemnantAdvisor advisor, LeagueWindowSnapshot snapshot, AdvisorOptions options,
        IReadOnlyDictionary<int, decimal>? chaosPrices = null, decimal? divineChaosValue = null, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(advisor);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        var time = now ?? DateTimeOffset.UtcNow;
        var rowRunes = snapshot.RowRunes;
        if (!options.Enabled || rowRunes is null || rowRunes.Count == 0)
            return advisor.Evaluate(snapshot, options, chaosPrices, divineChaosValue, false);

        var rowsSig = BuildRowsSignature(rowRunes);
        if (string.IsNullOrEmpty(rowsSig))
            return advisor.Evaluate(snapshot, options, chaosPrices, divineChaosValue, false);
        // Never wipe reroll memory on a cursor-occluded or partially unread frame.
        if (rowRunes.Any(r => r.Tiles.Count > 0 && r.Tiles.Any(t => t.MatchKind != RuneMatchKind.Recognized || t.RuneName is null)))
            return advisor.Evaluate(snapshot, options, chaosPrices, divineChaosValue, false);

        if ((time - _updatedAt) > RerollWindow)
        {
            _pendingRerollRows = null;
            _rerolledRows = null;
        }

        var alreadyRerolled = false;
        if (_rerolledRows is not null)
        {
            if (string.Equals(_rerolledRows, rowsSig, StringComparison.Ordinal))
            {
                alreadyRerolled = true;
            }
            else
            {
                // A 3rd distinct row set after seeing the reroll means a new Remnant.
                _pendingRerollRows = null;
                _rerolledRows = null;
            }
        }
        else if (_pendingRerollRows is not null && !string.Equals(_pendingRerollRows, rowsSig, StringComparison.Ordinal))
        {
            // Newly rolled runes within the reroll window -> Liquid Verisium reroll detected!
            // Do not gate on BlueInscribed staying identical, because Liquid Verisium can reroll
            // the Remnant's socketed rune too.
            alreadyRerolled = true;
            _rerolledRows = rowsSig;
            _pendingRerollRows = null;
        }

        var advice = advisor.Evaluate(snapshot, options, chaosPrices, divineChaosValue, alreadyRerolled);
        if (advice.Action != RemnantAction.CheckRunes)
        {
            _updatedAt = time;
            if (!alreadyRerolled && advice.Action == RemnantAction.RerollLiquidVerisium)
                _pendingRerollRows = rowsSig;
            else if (!alreadyRerolled && advice.Action == RemnantAction.RunBest)
                _pendingRerollRows = null;
        }
        return advice;
    }

    private static string BuildRowsSignature(IReadOnlyList<RowRuneScanResult> rows) =>
        string.Join(";", rows.Select(r => string.Join(",", r.Tiles.Select(t => t.RuneName ?? "?"))));
}
