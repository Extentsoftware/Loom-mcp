using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Options;

/// <summary>
/// IOptions that follows configuration changes instead of freezing the first value, so a setting saved on the settings page reaches
/// code that already holds <c>IOptions&lt;T&gt;</c> without rewriting every consumer.
/// </summary>
public sealed class LiveOptions<T>(IOptionsMonitor<T> monitor) : IOptions<T>
    where T : class
{
    public T Value => monitor.CurrentValue;
}
