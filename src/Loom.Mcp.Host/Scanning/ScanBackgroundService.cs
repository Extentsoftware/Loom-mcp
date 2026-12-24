using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Scanning;

/// <summary>Runs a scan at startup, then every <see cref="CatalogueOptions.ScanIntervalHours"/> hours.</summary>
public sealed partial class ScanBackgroundService(
    Loom.Mcp.Host.Groups.CatalogueGroups groups,
    IOptions<CatalogueOptions> options,
    ILogger<ScanBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (settings.RunOnStartup)
        {
            await TryScanAsync(stoppingToken);
        }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(Math.Max(1, settings.ScanIntervalHours)));
        while (await WaitAsync(timer, stoppingToken))
        {
            await TryScanAsync(stoppingToken);
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task TryScanAsync(CancellationToken cancellationToken)
    {
        // One group at a time, so hosts are not asked for two estates at once. A failure stops only its own group.
        foreach (var group in groups.All)
        {
            try
            {
                await group.Scans.RunAsync(cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                LogScanFailed(ex, group.Id);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Catalogue scan of group {Group} failed; the previous snapshot is kept")]
    private partial void LogScanFailed(Exception exception, string group);
}
