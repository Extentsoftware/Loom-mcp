namespace Loom.Mcp.Host.Settings;

public sealed record StoredSetting(string Key, string Value, bool Secret);
