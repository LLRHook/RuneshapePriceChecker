using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace RuneshapePriceChecker.Configuration;

public sealed class SettingsController(
    IConfiguration configuration,
    ILogger<SettingsController> logger) : BackgroundService
{
    private const string SettingsFileName = "appsettings.json";
    private FileSystemWatcher? _watcher;
    private readonly object _reloadSync = new();
    private System.Threading.Timer? _reloadTimer;
    private bool _disposed;

    internal void ScheduleReload()
    {
        lock (_reloadSync)
        {
            if (_disposed) return;
            _reloadTimer ??= new System.Threading.Timer(_ =>
            {
                lock (_reloadSync)
                {
                    if (_disposed) return;
                    try { RefreshConfiguration(); }
                    catch (Exception ex) { logger.LogError(ex, "Failed to reload settings"); }
                }
            });
            _reloadTimer.Change(500, Timeout.Infinite);
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        RefreshConfiguration();

        var settingsPath = ResolveSettingsPath();
        if (settingsPath is not null && File.Exists(settingsPath))
        {
            var dir = Path.GetDirectoryName(settingsPath)!;
            _watcher = new FileSystemWatcher(dir, SettingsFileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };

            _watcher.Changed += (_, _) => ScheduleReload();
            _watcher.Created += (_, _) => ScheduleReload();
            _watcher.Renamed += (_, _) => ScheduleReload();
        }
        else
        {
            logger.LogWarning("Settings file not found; file watching disabled.");
        }

        _ = stoppingToken.Register(() => _watcher?.Dispose());
        return Task.CompletedTask;
    }

    private void RefreshConfiguration()
    {
        if (configuration is not IConfigurationRoot root)
        {
            logger.LogWarning("Configuration root does not support reload.");
            return;
        }

        var settingsPath = ResolveSettingsPath();
        if (settingsPath is not null && File.Exists(settingsPath))
        {
            try
            {
                var text = File.ReadAllText(settingsPath);
                _ = JsonDocument.Parse(text);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Settings file contains invalid JSON — reload skipped: {Context} ({Path})", ErrorContext.FromException(ex), settingsPath);
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not read settings file — reload skipped.");
                return;
            }
        }

        root.Reload();
        logger.LogInformation("Settings reloaded successfully.");
    }

    public override void Dispose()
    {
        _watcher?.Dispose();
        lock (_reloadSync) { _disposed = true; _reloadTimer?.Dispose(); }
        base.Dispose();
    }

    private static string? ResolveSettingsPath()
    {
        var configPath = Path.Combine(AppContext.BaseDirectory, "config", SettingsFileName);
        if (File.Exists(configPath))
        {
            return configPath;
        }

        var appBasePath = Path.Combine(AppContext.BaseDirectory, SettingsFileName);
        if (File.Exists(appBasePath))
        {
            return appBasePath;
        }

        var cwdPath = Path.Combine(Environment.CurrentDirectory, SettingsFileName);
        if (File.Exists(cwdPath))
        {
            return cwdPath;
        }

        return null;
    }
}
