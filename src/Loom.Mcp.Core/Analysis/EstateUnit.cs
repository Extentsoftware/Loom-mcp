using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Core.Analysis;

/// <summary>Something a repo deploys.</summary>
public sealed record EstateUnit(string Repo, DeploymentUnitFact Unit);
