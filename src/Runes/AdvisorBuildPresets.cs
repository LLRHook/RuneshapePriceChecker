using RuneshapePriceChecker.Configuration;

namespace RuneshapePriceChecker.Runes;

public sealed record AdvisorBuildPreset(
    string Id,
    string Name,
    string Summary,
    string[] HardAvoidRunes,
    string[] SoftAvoidRunes,
    string[] SafeOverrideRunes,
    bool AllowOneTimeSoftAvoid);

public static class AdvisorBuildPresets
{
    public const string CustomPresetId = "custom";

    public static readonly IReadOnlyList<AdvisorBuildPreset> All =
    [
        new(
            "phys-leech",
            "Phys Melee / Cyclone (Leech)",
            "Leech melee (Cyclone, Master at Arms, Attack Leech). Never runs Bloodletting (no leech + CB); tolerates 1x elemental/death mods for S-carry or >0.5d.",
            ["Bloodletting"],
            ["Volcanic", "Celestial", "Toxic", "Cyclonic", "Electrocuting"],
            [],
            AllowOneTimeSoftAvoid: true),
        new(
            "armour-slam",
            "Armour Tank / Slam (Warrior / Smith)",
            "Armour & Shield Wall / Slam builds. Hard-blocks Armour Break (Cyclonic) and Bloodletting; flags Stone armour/stun.",
            ["Cyclonic", "Bloodletting"],
            ["Volcanic", "Celestial", "Toxic", "Electrocuting", "Stone"],
            [],
            AllowOneTimeSoftAvoid: true),
        new(
            "life-regen",
            "Life Regen Tank (No Leech)",
            "Regen-sustained tanks without leech. Hard-blocks 80% reduced Life Regen (Life) + Poison volatiles (Toxic); ignores Bloodletting.",
            ["Life", "Toxic"],
            ["Volcanic", "Celestial", "Cyclonic", "Electrocuting"],
            ["Bloodletting"],
            AllowOneTimeSoftAvoid: true),
        new(
            "ci-es",
            "Chaos Inoculation / Energy Shield (CI)",
            "CI & Energy Shield builds. Immune to Toxic poison! Hard-blocks Ignited Ground (Volcanic) + ES-leech block (Bloodletting).",
            ["Volcanic", "Bloodletting"],
            ["Electrocuting", "Celestial", "Cyclonic", "Arcane"],
            ["Toxic"],
            AllowOneTimeSoftAvoid: true),
        new(
            "ranged-ele",
            "Ranged Elemental (Bow / Spell / Spear)",
            "Ranged elemental & shock/chill builds. Hard-blocks Reflect (Vision) & Electrocute; flags Proximity Shields (Protective) & Adaptive.",
            ["Vision", "Electrocuting"],
            ["Protective", "Adaptive", "Volcanic", "Toxic", "Celestial"],
            [],
            AllowOneTimeSoftAvoid: true),
        new(
            "minion",
            "Minion / Summoner (Witch / Knight)",
            "Minion & Companion builds. Unaffected by player leech/reflect; hard-blocks pack-wiping on-death explosions (Celestial).",
            ["Celestial"],
            ["Volcanic", "Toxic", "Electrocuting", "Cyclonic"],
            ["Bloodletting", "Vision"],
            AllowOneTimeSoftAvoid: true),
        new(
            "chaos-curse",
            "Chaos / Poison / Curse (Acolyte / DoT)",
            "Curse & Chaos DoT builds. Hard-blocks Curse Reflect (Vision) and Wither/Exposure (Cyclonic).",
            ["Vision", "Cyclonic"],
            ["Volcanic", "Celestial", "Electrocuting", "Bloodletting"],
            ["Toxic"],
            AllowOneTimeSoftAvoid: true),
        new(
            "hc-strict",
            "Strict Safe / Hardcore (Avoid All)",
            "Zero-risk Hardcore mode. Hard-blocks all 6 dangerous runes — never takes 1x soft-avoid even for Opulent or Divine drops.",
            ["Bloodletting", "Volcanic", "Celestial", "Toxic", "Cyclonic", "Electrocuting"],
            [],
            [],
            AllowOneTimeSoftAvoid: false)
    ];

    public static readonly (string Name, string ShortDanger)[] QuickHazardRunes =
    [
        ("Bloodletting", "Cannot Leech Life/ES + Corrupted Blood on Hit"),
        ("Volcanic", "Extra Fire + All Damage Ignites + Ignited Ground Trails"),
        ("Celestial", "Fire / Cold / Lightning Explosion on Death"),
        ("Toxic", "All Damage Poisons + Toxic Volatiles on Death"),
        ("Cyclonic", "Armour Break + Exposure + Wither on Hit"),
        ("Electrocuting", "Extra Lightning + Electrocute Buildup + Shocked Ground"),
        ("Vision", "Reflects Curses, Shock, and Chill"),
        ("Life", "Shared Life + 80% Reduced Life Regeneration"),
        ("Protective", "Periodically Gains Verisium Proximity Shields"),
        ("Adaptive", "+5% Max Ele Res + 30% Less Ele Damage per Adaptation"),
        ("Stone", "Armoured + Increased Stun Threshold + Earthly Prison"),
        ("Tempest", "Cannot be Shocked or Chilled")
    ];

    public static AdvisorBuildPreset? Find(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : All.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static HashSet<string> ParseHardAvoidSet(string? hardAvoidRunes) =>
        (hardAvoidRunes ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static void ApplyTo(AdvisorOptions options, AdvisorBuildPreset preset)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(preset);

        options.BuildPreset = preset.Id;
        options.AllowOneTimeSoftAvoid = preset.AllowOneTimeSoftAvoid;
        options.HardAvoidRunes = string.Join(",", preset.HardAvoidRunes);

        // Start from default catalog tiers, then apply this build's Avoid & Safe overrides.
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rune in preset.SafeOverrideRunes) overrides[rune] = RuneTier.Fine.ToString();
        foreach (var rune in preset.SoftAvoidRunes) overrides[rune] = RuneTier.Avoid.ToString();
        foreach (var rune in preset.HardAvoidRunes) overrides[rune] = RuneTier.Avoid.ToString();
        options.RuneTiers = overrides.Count > 0 ? overrides : null;
    }

    public static void ToggleHardAvoid(AdvisorOptions options, string runeName, bool isHardAvoid)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(runeName)) return;

        var set = ParseHardAvoidSet(options.HardAvoidRunes);
        if (isHardAvoid)
        {
            set.Add(runeName);
            options.RuneTiers ??= new(StringComparer.OrdinalIgnoreCase);
            options.RuneTiers[runeName] = RuneTier.Avoid.ToString();
        }
        else
        {
            set.Remove(runeName);
        }

        options.HardAvoidRunes = string.Join(",", set.OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
        options.BuildPreset = CustomPresetId;
    }
}
