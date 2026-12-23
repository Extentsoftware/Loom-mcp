using Loom.Mcp.Host.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Settings;

/// <summary>Decides, per browser circuit, whether the person may read and change settings. The save path asks again, so a page that was already open cannot outlive a change in who is allowed.</summary>
public sealed class SettingsAccess(AuthenticationStateProvider authentication, AuthOptions auth, IOptionsMonitor<SetupOptions> setup, SetupToken token)
{
    private string? _suppliedToken;

    /// <summary>Who to record in the audit log.</summary>
    public string Actor { get; private set; } = "unknown";

    public bool Supply(string? supplied)
    {
        if (!token.Verify(supplied))
        {
            return false;
        }

        _suppliedToken = supplied;
        return true;
    }

    public async Task<AccessState> EvaluateAsync()
    {
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        var email = auth.Enabled ? UserEmail.Find(user) : null;
        var admins = UserEmail.SplitList(setup.CurrentValue.AdminEmail);

        if (email is not null && admins.Contains(email, StringComparer.OrdinalIgnoreCase))
        {
            Actor = email;
            return AccessState.Granted;
        }

        if (token.Verify(_suppliedToken))
        {
            Actor = email is null ? "setup-token" : $"{email} (setup token)";
            return AccessState.Granted;
        }

        return token.AnyAccepted ? AccessState.NeedsToken : AccessState.Denied;
    }
}
