namespace RuneshapePriceChecker.Startup;

public static class ForkInfo
{
    public const string StartupRegistryValueName = "RuneshapePriceChecker_RemnantAdvisor";
    public const string ExitEventName = @"Global\RuneshapePriceChecker_RemnantAdvisor_ExitService";
    public const string ServiceActiveEventName = @"Global\RuneshapePriceChecker_RemnantAdvisor_ServiceActive";
    public const string CloseByPoe2EventName = @"Global\RuneshapePriceChecker_RemnantAdvisor_CloseByPoe2";
    public const string ManualCloseEventName = @"Global\RuneshapePriceChecker_RemnantAdvisor_ManualClose";

    public static bool MatchesExecutablePath(string? candidate, string? ownPath)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(ownPath)) return false;
        try { return string.Equals(System.IO.Path.GetFullPath(candidate), System.IO.Path.GetFullPath(ownPath), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    public static bool IsCurrentForkProcess(System.Diagnostics.Process process) => IsOwnProcess(process);

    public static bool IsOwnProcess(System.Diagnostics.Process process)
    {
        try { return MatchesExecutablePath(process.MainModule?.FileName, Environment.ProcessPath); }
        catch { return false; } // Access denied or exited: never terminate an unverified process.
    }

    public const string GitHubRepoOwner = "LLRHook";
    public const string GitHubRepoName = "RuneshapePriceChecker";
    public const string AppDisplayName = "RuneshapePriceChecker (Remnant Advisor)";
    public const string SingleInstanceMutexName = @"Global\RuneshapePriceChecker_RemnantAdvisor_SingleInstance";
}
