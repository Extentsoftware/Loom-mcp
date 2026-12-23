using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>One static-analysis pass over a repo. Extractors only add facts; they never throw on odd input.</summary>
public interface IFactExtractor
{
    void Extract(IRepoFiles files, RepoFacts facts);
}
