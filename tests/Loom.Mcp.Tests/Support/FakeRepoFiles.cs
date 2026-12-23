using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Tests.Support;

internal sealed class FakeRepoFiles(IDictionary<string, string> files) : IRepoFiles
{
    public IReadOnlyList<string> Paths { get; } = [.. files.Keys];

    public string? ReadText(string path) => files.TryGetValue(path, out var text) ? text : null;
}
