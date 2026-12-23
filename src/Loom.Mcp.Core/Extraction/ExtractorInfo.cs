namespace Loom.Mcp.Core.Extraction;

/// <summary>How a discovery plugin describes itself. <paramref name="Id"/> is stable: it names the settings (Discovery:{Id}:Enabled) so it must not change once released.</summary>
public sealed record ExtractorInfo(string Id, string Name, string Description, IReadOnlyList<ExtractorOption> Options, bool CanDisable = true)
{
    public ExtractorInfo(string id, string name, string description)
        : this(id, name, description, [])
    {
    }
}
