namespace RuneshapePriceChecker.Configuration;

public sealed class AdvisorOptions
{
    public bool Enabled { get; set; } = true;
    public bool ShowAvoidWarnings { get; set; } = true;
    public bool ShowCarryBadges { get; set; } = true;
    public bool ShowCarefulNotes { get; set; } = true;
    public bool ShowBestPick { get; set; } = true;
    public bool ShowRemnantBanner { get; set; } = true;
    public bool ExperimentalGoldBorderDetection { get; set; } = true;
    public bool AllowOneTimeSoftAvoid { get; set; }
    public bool MinimalBestOnly { get; set; }
    public string? BuildPreset { get; set; } = "phys-leech";
    public string? HardAvoidRunes { get; set; } = "Bloodletting";
    public decimal MinKeepDropChaos { get; set; } = 2m;
    public decimal SoftAvoidPenaltyDivines { get; set; } = 0.5m;
    public Dictionary<string, string>? RuneTiers { get; set; }
    public string? CarryPriority { get; set; } = "Opulent,Power,Death,Bond,Oath,Soul,Time";
}
