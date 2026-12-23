using System.Security.Cryptography;

namespace Loom.Mcp.Host.Security;

/// <summary>A random key made at startup. The chat sends it to this host's own <c>/mcp</c>, so it never leaves the process.</summary>
public sealed class InternalCallerKey
{
    public const string HeaderName = "X-Loom-Internal-Key";

    public string Value { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
}
