using System.Text.Json;
using RuneshapePriceChecker.Configuration;

namespace RuneshapePriceChecker.Runes;

public enum RuneTier { CarryS, Avoid, Careful, Fine }
public sealed record RuneDefinition(string Id, string DisplayName, string ShortLabel, string Category, string EffectSummary, IReadOnlyList<float> Mask);
public sealed record RuneRecipe(string RewardName, int Quantity, IReadOnlyList<string> Runes);

public sealed class RuneCatalog
{
    public static RuneCatalog Default { get; } = new();
    public IReadOnlyList<RuneDefinition> Runes { get; }
    public IReadOnlyList<RuneRecipe> Recipes { get; }
    private readonly Dictionary<string, RuneDefinition> _names;
    private readonly Dictionary<(string, int), RuneRecipe> _recipes;
    public RuneCatalog()
    {
        Runes = Array.AsReadOnly(Load<RuneDefinition[]>("rune-templates.json"));
        Recipes = Array.AsReadOnly(Load<RuneRecipe[]>("runeshape-combinations.json"));
        _names = Runes.ToDictionary(r => r.DisplayName, StringComparer.OrdinalIgnoreCase);
        _recipes = Recipes.ToDictionary(r => (r.RewardName.ToUpperInvariant(), r.Quantity));
    }
    private static T Load<T>(string suffix)
    {
        var assembly = typeof(RuneCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith(suffix, StringComparison.Ordinal)))!;
        return JsonSerializer.Deserialize<T>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }
    public RuneDefinition? Find(string name) => _names.GetValueOrDefault(name);
    public RuneRecipe? FindRecipe(string rewardName, int quantity)
    {
        ArgumentNullException.ThrowIfNull(rewardName);
        return _recipes.GetValueOrDefault((rewardName.Trim().ToUpperInvariant(), quantity));
    }
    public IReadOnlyDictionary<string, RuneTier> ResolveTiers(AdvisorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var tiers = Runes.ToDictionary(r => r.DisplayName, _ => RuneTier.Fine, StringComparer.OrdinalIgnoreCase);
        foreach (var name in "Opulent,Power,Death,Bond,Oath,Soul,Time".Split(',')) tiers[name] = RuneTier.CarryS;
        foreach (var name in "Bloodletting,Toxic,Cyclonic,Electrocuting,Volcanic,Celestial".Split(',')) tiers[name] = RuneTier.Avoid;
        foreach (var name in "Stone,Rage,Momentum,Arcane,Earth,Moon,Sky,Tidal".Split(',')) tiers[name] = RuneTier.Careful;
        if (options.RuneTiers is not null)
            foreach (var (name, value) in options.RuneTiers)
                if (_names.ContainsKey(name) && Enum.TryParse<RuneTier>(value, true, out var tier) && Enum.IsDefined(tier)) tiers[name] = tier;
        return tiers;
    }
    public IReadOnlyList<string> ResolvePriority(AdvisorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return (options.CarryPriority ?? "Opulent,Power,Death,Bond,Oath,Soul,Time")
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(_names.ContainsKey).Select(n => _names[n].DisplayName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
