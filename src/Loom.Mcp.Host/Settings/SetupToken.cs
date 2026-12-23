using System.Security.Cryptography;
using System.Text;
using Loom.Mcp.Host.Security;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Settings;

/// <summary>
/// Proves the person at the page is whoever runs the server. Without a signed-in admin the page is open to whoever holds a token that
/// only the operator can see: a random one written to the log at startup, or one set in LOOM_SETUP_TOKEN.
/// </summary>
public sealed class SetupToken(AuthOptions auth, IOptionsMonitor<SetupOptions> setup)
{
    private readonly string _generated = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public string Generated => _generated;

    /// <summary>The operator's own token, if they set one.</summary>
    public string? Configured
    {
        get
        {
            var value = Environment.GetEnvironmentVariable("LOOM_SETUP_TOKEN");
            if (string.IsNullOrWhiteSpace(value))
            {
                value = setup.CurrentValue.Token;
            }

            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }

    /// <summary>The random token is only good while nobody could be identified by signing in, so it stops working once sign-in and an admin email are both in place.</summary>
    public bool GeneratedActive => !(auth.Enabled && UserEmail.SplitList(setup.CurrentValue.AdminEmail).Count > 0);

    public bool AnyAccepted => Configured is not null || GeneratedActive;

    public bool Verify(string? supplied)
    {
        if (string.IsNullOrWhiteSpace(supplied))
        {
            return false;
        }

        var candidate = Encoding.UTF8.GetBytes(supplied.Trim());
        var configured = Configured;
        var matchesConfigured = configured is not null && CryptographicOperations.FixedTimeEquals(candidate, Encoding.UTF8.GetBytes(configured));
        var matchesGenerated = GeneratedActive && CryptographicOperations.FixedTimeEquals(candidate, Encoding.UTF8.GetBytes(_generated));
        return matchesConfigured || matchesGenerated;
    }
}
