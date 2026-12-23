using Loom.Mcp.Host.Options;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Scanning;

/// <summary>Runs a scan at startup, then every <see cref="CatalogueOptions.ScanIntervalHours"/> hours.</summary>
public sealed partial class ScanBackgroundService(
    CatalogueScanService scans,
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
        try
        {
            await scans.RunAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogScanFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Catalogue scan failed; the previous snapshot is kept")]
    private partial void LogScanFailed(Exception exception);
}
