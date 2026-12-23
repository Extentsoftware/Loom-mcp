namespace Loom.Mcp.Host.Settings;

/// <summary>A setting as the page shows it. Value is null for secrets.</summary>
public sealed record SettingView(SettingDefinition Definition, string? Value, bool IsSet, SettingSource Source)
{
    public bool Locked => Source == SettingSource.Environment;
}
