using System.IO;
using System.Net.Http;
using Microsoft.Extensions.Options;
using RuneshapePriceChecker.App;
using RuneshapePriceChecker.Startup;
using Xunit;
namespace RuneshapePriceChecker.Tests.Startup;
public class ForkHygieneTests
{
    private static string Root { get { var p = new DirectoryInfo(AppContext.BaseDirectory); while (p != null && !File.Exists(Path.Combine(p.FullName, "RuneshapePriceChecker.csproj"))) p = p.Parent; return p!.FullName; } }
    [Fact] public void RuntimeSourcesTargetFork() { foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))) Assert.DoesNotContain("Barragek0", File.ReadAllText(file)); }
    [Fact] public void BugReportsTargetFork() { var url = BugReportService.BuildGitHubIssueUrl("test issue title", "test description"); Assert.StartsWith("https://github.com/LLRHook/RuneshapePriceChecker/issues/new?", url); Assert.DoesNotContain("assignees=", url); }
    [Fact]
    public async Task DisabledRepairDoesNotCreateHttpClient()
    {
        // Simulate the broken updater that would otherwise trigger a repair download.
        var directory = Path.Combine(Path.GetTempPath(), "fork-hygiene-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using (var file = File.Create(Path.Combine(directory, "Update.exe"))) file.SetLength(10_000_001);
            var factory = new RejectFactory();
            var checker = new UpdateChecker(Options.Create(new UpdateOptions { AutoUpdate = false }), null!, null!,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<UpdateChecker>.Instance, null!, factory);
            await checker.RepairBrokenUpdaterIfNeededAsync(directory);
            Assert.Equal(0, factory.Requests);
        }
        finally { Directory.Delete(directory, true); }
    }
    [Fact]
    public void RpcIdentifiersAreForkScopedAndWiredFromForkInfo()
    {
        var source = File.ReadAllText(Path.Combine(Root,"src","Dashboard","RpcServiceRunner.cs"));
        foreach (var name in new[] { "StartupRegistryValueName", "ExitEventName", "ServiceActiveEventName", "CloseByPoe2EventName", "ManualCloseEventName" })
        {
            Assert.Contains("ForkInfo." + name, source);
            var value = (string)typeof(ForkInfo).GetField(name)!.GetRawConstantValue()!;
            Assert.Contains("RuneshapePriceChecker_RemnantAdvisor",value);
            if (name != "StartupRegistryValueName") Assert.StartsWith(@"Global\",value);
        }
        Assert.DoesNotContain("\"RuneshapePriceChecker\";",source);
        foreach(var file in new[] { "src/Dashboard/RpcServiceRunner.cs", "src/Program.cs", "src/Startup/UpdateChecker.cs" })
            Assert.Contains("ForkInfo.IsOwnProcess(",File.ReadAllText(Path.Combine(Root,file)));
    }
    [Theory]
    [InlineData(@"C:\fork\RuneshapePriceChecker.exe",true)]
    [InlineData(@"c:\FORK\RuneshapePriceChecker.exe",true)]
    [InlineData(@"C:\Users\Victor\AppData\Local\RuneshapePriceChecker\RuneshapePriceChecker.exe",false)]
    [InlineData(@"C:\fork-other\RuneshapePriceChecker.exe",false)]
    [InlineData(null,false)]
    public void ProcessMatchRequiresExactExecutablePath(string? candidate,bool expected)
        => Assert.Equal(expected,ForkInfo.MatchesExecutablePath(candidate,@"C:\fork\RuneshapePriceChecker.exe"));

    [Fact]
    public void RpcPresenceChecksUsePathMatchedForkProcesses()
    {
        var source = File.ReadAllText(Path.Combine(Root, "src/Dashboard/RpcServiceRunner.cs"));
        Assert.Equal(3, source.Split("FindProcessIdsByName(\"RuneshapePriceChecker\")").Length - 1);
        Assert.Contains("if (ForkInfo.IsCurrentForkProcess(process)) results.Add(process.Id);", source);
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        Assert.True(ForkInfo.IsCurrentForkProcess(current));
        Assert.False(ForkInfo.MatchesExecutablePath(@"C:\upstream\RuneshapePriceChecker.exe", @"C:\fork\RuneshapePriceChecker.exe"));
    }

    private sealed class RejectFactory : IHttpClientFactory { public int Requests; public HttpClient CreateClient(string name) { Requests++; throw new InvalidOperationException("Network forbidden"); } }
}
