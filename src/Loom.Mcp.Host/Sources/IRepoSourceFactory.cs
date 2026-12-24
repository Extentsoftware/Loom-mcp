using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Host.Sources;

/// <summary>Builds the reader for one kind of source. A new kind of source is one of these and a registration.</summary>
public interface IRepoSourceFactory
{
    string Type { get; }

    IRepoSource Create(SourceDefinition definition);
}
