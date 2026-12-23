using System.Security.Claims;

namespace Loom.Mcp.Host.Security;

/// <summary>Finds the signed-in user's email across providers: B2C sends "emails", most others "email", some only a user principal name.</summary>
public static class UserEmail
{
    private static readonly string[] ClaimNames = [ClaimTypes.Email, "email", "emails", "preferred_username", ClaimTypes.Upn, "upn"];

    public static string? Find(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true || user.FindFirst("email_verified")?.Value.Equals("false", StringComparison.OrdinalIgnoreCase) == true)
        {
            return null;
        }

        foreach (var name in ClaimNames)
        {
            var value = user.FindAll(name).Select(c => c.Value).FirstOrDefault(v => v.Contains('@', StringComparison.Ordinal));
            if (value is not null)
            {
                return value.Trim();
            }
        }

        return null;
    }

    /// <summary>Splits a list typed as "a@x.com; b@y.com" (commas and spaces also work).</summary>
    public static IReadOnlyList<string> SplitList(string? list) =>
        [.. (list ?? string.Empty).Split([';', ',', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
