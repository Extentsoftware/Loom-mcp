using Loom.Mcp.Core.Model;

namespace Loom.Mcp.Host.Persistence.Views;

/// <summary>One thing a repo deploys, with how many endpoints, database objects and bus links come from the code it is built from. Shared code counts for every unit that uses it.</summary>
public sealed record DeploymentUnitView(DeploymentUnitFact Unit, int Endpoints, int DatabaseObjects, int BusLinks);
