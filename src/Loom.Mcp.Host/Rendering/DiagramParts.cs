namespace Loom.Mcp.Host.Rendering;

/// <summary>Which kinds of connection a repo diagram shows. Tables and stored procedures are off by default: a repo can touch dozens.</summary>
[Flags]
public enum DiagramParts
{
    None = 0,
    Callers = 1,
    Calls = 2,
    ServiceBus = 4,
    SqlDatabases = 8,
    SqlObjects = 16,
    Elasticsearch = 32,
    Cosmos = 64,
    Redis = 128,
    Containers = 256,
    /// <summary>The other repos on each of this repo's Service Bus topics. Off by default: a shared topic can have dozens.</summary>
    BusPeers = 512,
    Default = Containers | Callers | Calls | ServiceBus | SqlDatabases | Elasticsearch | Cosmos | Redis,
    All = Default | SqlObjects | BusPeers,
}
