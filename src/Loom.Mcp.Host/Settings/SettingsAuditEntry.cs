namespace Loom.Mcp.Host.Settings;

/// <summary>Who changed which setting and when. The value is never recorded.</summary>
public sealed record SettingsAuditEntry(DateTimeOffset At, string Actor, string Key, string Action);
