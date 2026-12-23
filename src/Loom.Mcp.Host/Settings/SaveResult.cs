namespace Loom.Mcp.Host.Settings;

public sealed record SaveResult(bool Saved, IReadOnlyList<string> Errors, IReadOnlyList<string> Notes, bool RestartNeeded)
{
    public static SaveResult Failed(params string[] errors) => new(false, errors, [], false);
}
