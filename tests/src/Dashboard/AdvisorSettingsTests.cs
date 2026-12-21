using System.IO;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RuneshapePriceChecker.App.Dashboard;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Runes;
using Xunit;
namespace RuneshapePriceChecker.Tests.Dashboard;
public class AdvisorSettingsTests
{
    [Fact]
    public void TierPriorityPresetAndSwitchesRoundTripFromJson()
    {
        var dir = Path.Combine(Path.GetTempPath(), "advisor-" + Guid.NewGuid()); Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "appsettings.json");
        try
        {
            var vm = new DashboardViewModel(path);
            vm.SetRuneTier("Fire", RuneTier.CarryS); Assert.Equal("Fire", vm.CarryPriority.Last());
            vm.MoveCarryRune("Power", -1); Assert.Equal("Power", vm.CarryPriority[0]);
            vm.SetRuneTier("Opulent", RuneTier.Fine); Assert.DoesNotContain("Opulent", vm.CarryPriority);
            vm.Advisor.ShowAvoidWarnings = false; vm.Advisor.ExperimentalGoldBorderDetection = false;
            vm.DebugOverlayElements["RuneTiles"] = false;
            Assert.Null(vm.SaveSettings());
            var loaded = new DashboardViewModel(path); loaded.LoadSettings();
            Assert.Equal(vm.CarryPriority, loaded.CarryPriority); Assert.Equal(RuneTier.CarryS, RuneCatalog.Default.ResolveTiers(loaded.Advisor)["Fire"]);
            Assert.False(loaded.Advisor.ShowAvoidWarnings); Assert.False(loaded.Advisor.ExperimentalGoldBorderDetection); Assert.False(loaded.DebugOverlayElements["RuneTiles"]);
            loaded.ResetAdvisorPreset(); Assert.Null(loaded.SaveSettings()); vm.LoadSettings();
            var tiers = RuneCatalog.Default.ResolveTiers(vm.Advisor);
            Assert.Equal(33, tiers.Count); Assert.Equal(7, tiers.Count(p => p.Value == RuneTier.CarryS)); Assert.Equal(6, tiers.Count(p => p.Value == RuneTier.Avoid)); Assert.Equal(8, tiers.Count(p => p.Value == RuneTier.Careful)); Assert.Equal(12, tiers.Count(p => p.Value == RuneTier.Fine));
            Assert.Equal("Opulent,Power,Death,Bond,Oath,Soul,Time", vm.Advisor.CarryPriority);
        }
        finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public async Task RapidConsecutiveSavesAlwaysReloadLatestJson()
    {
        var dir = Path.Combine(Path.GetTempPath(), "advisor-debounce-" + Guid.NewGuid()); Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "appsettings.json");
        try
        {
            var vm = new DashboardViewModel(path); Assert.Null(vm.SaveSettings());
            var config = new ConfigurationBuilder().AddJsonFile(path, false, false).Build();
            using var configLifetime = (IDisposable)config;
            using var controller = new SettingsController(config, NullLogger<SettingsController>.Instance);
            vm.Advisor.ShowBestPick = false; Assert.Null(vm.SaveSettings()); controller.ScheduleReload();
            await Task.Delay(100);
            vm.SetRuneTier("Fire", RuneTier.Avoid); vm.Advisor.ShowBestPick = true; Assert.Null(vm.SaveSettings()); controller.ScheduleReload();
            await Task.Delay(800);
            Assert.Equal("Avoid", config["Advisor:RuneTiers:Fire"]); Assert.Equal("True", config["Advisor:ShowBestPick"]);
        }
        finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void BuildPresetsAndHardAvoidToggleCurateRulesCleanly()
    {
        var catalog = RuneCatalog.Default;
        foreach (var preset in AdvisorBuildPresets.All)
        {
            foreach (var name in preset.HardAvoidRunes.Concat(preset.SoftAvoidRunes).Concat(preset.SafeOverrideRunes))
                Assert.NotNull(catalog.Find(name));
        }
        foreach (var (name, _) in AdvisorBuildPresets.QuickHazardRunes)
            Assert.NotNull(catalog.Find(name));

        var dir = Path.Combine(Path.GetTempPath(), "advisor-presets-" + Guid.NewGuid()); Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "appsettings.json");
        try
        {
            var vm = new DashboardViewModel(path);
            vm.ApplyBuildPreset("ci-es");
            Assert.Equal("ci-es", vm.Advisor.BuildPreset);
            Assert.True(vm.Advisor.AllowOneTimeSoftAvoid);
            Assert.Contains("Volcanic", vm.Advisor.HardAvoidRunes);
            Assert.Contains("Bloodletting", vm.Advisor.HardAvoidRunes);
            Assert.Equal(RuneTier.Fine, catalog.ResolveTiers(vm.Advisor)["Toxic"]);

            vm.ToggleHardAvoidRune("Vision", true);
            Assert.Equal(AdvisorBuildPresets.CustomPresetId, vm.Advisor.BuildPreset);
            Assert.Contains("Vision", vm.Advisor.HardAvoidRunes);
            Assert.Equal(RuneTier.Avoid, catalog.ResolveTiers(vm.Advisor)["Vision"]);

            vm.ToggleHardAvoidRune("Volcanic", false);
            Assert.DoesNotContain("Volcanic", vm.Advisor.HardAvoidRunes);

            Assert.Null(vm.SaveSettings());
            var loaded = new DashboardViewModel(path); loaded.LoadSettings();
            Assert.Equal(vm.Advisor.HardAvoidRunes, loaded.Advisor.HardAvoidRunes);
            Assert.Equal(AdvisorBuildPresets.CustomPresetId, loaded.Advisor.BuildPreset);

            vm.ApplyBuildPreset("hc-strict");
            Assert.False(vm.Advisor.AllowOneTimeSoftAvoid);
        }
        finally { Directory.Delete(dir, true); }
    }
}
