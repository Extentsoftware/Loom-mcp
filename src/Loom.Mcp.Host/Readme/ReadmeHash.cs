using System.Security.Cryptography;
using System.Text;

namespace Loom.Mcp.Host.Readme;

/// <summary>Identifies one version of a README so a stored brief is reused only while the text is unchanged.</summary>
public static class ReadmeHash
{
    public static string Of(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
