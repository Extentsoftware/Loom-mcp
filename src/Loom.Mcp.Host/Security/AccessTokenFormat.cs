using System.Security.Cryptography;
using System.Text;

namespace Loom.Mcp.Host.Security;

/// <summary>
/// Personal access tokens look like <c>loom_pat_</c> plus 43 URL-safe characters (256 random bits). The fixed prefix lets the bearer handler tell them from
/// provider tokens without trying to parse them, and lets secret scanners recognise a leaked one. Because the value is random and long, a plain SHA-256 is enough to store.
/// </summary>
public static class AccessTokenFormat
{
    public const string Prefix = "loom_pat_";

    public static string Generate() => Prefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    public static bool LooksLikeToken(string? value) => value is { Length: > 20 } && value.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>The part safe to show in a list, so people can tell tokens apart.</summary>
    public static string Display(string token) => token[..Math.Min(token.Length, Prefix.Length + 4)];

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
