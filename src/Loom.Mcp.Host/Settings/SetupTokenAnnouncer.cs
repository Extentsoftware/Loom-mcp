using Microsoft.Extensions.Hosting;

namespace Loom.Mcp.Host.Settings;

/// <summary>Writes the generated setup token to the log (container log stream, console) so the operator can open the settings page.</summary>
public sealed partial class SetupTokenAnnouncer(SetupToken token, ILogger<SetupTokenAnnouncer> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (token.GeneratedActive)
        {
            LogToken(token.Generated);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings are not locked to an admin yet. Open /settings and enter this setup token: {Token}. It changes on every start and stops working once sign-in and an admin email are set.")]
    private partial void LogToken(string token);
}
