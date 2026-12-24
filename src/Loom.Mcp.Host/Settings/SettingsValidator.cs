using System.Globalization;

namespace Loom.Mcp.Host.Settings;

/// <summary>Checks edits one by one, then checks the combination that would result, so a save can never switch on sign-in nobody can use.</summary>
public static class SettingsValidator
{
    private const int MaxListLength = 4000;

    public static IReadOnlyList<string> CheckEdit(SettingDefinition definition, string value)
    {
        var errors = new List<string>();
        var label = definition.Label;
        switch (definition.Kind)
        {
            case SettingKind.Choice when definition.Choices?.Contains(value, StringComparer.OrdinalIgnoreCase) != true:
                errors.Add($"{label}: choose one of {string.Join(", ", definition.Choices ?? [])}.");
                break;
            case SettingKind.Number when !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1:
                errors.Add($"{label}: enter a whole number of 1 or more.");
                break;
            case SettingKind.Bool when !bool.TryParse(value, out _):
                errors.Add($"{label}: must be true or false.");
                break;
            case SettingKind.List or SettingKind.Patterns when value.Length > MaxListLength:
                errors.Add($"{label}: too long (at most {MaxListLength} characters).");
                break;
            case SettingKind.Patterns:
                errors.AddRange(CheckPatterns(label, value));
                break;
        }

        if (definition.Key.EndsWith("Url", StringComparison.Ordinal) || definition.Key.EndsWith("Endpoint", StringComparison.Ordinal) || definition.Key.EndsWith("Authority", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                errors.Add($"{label}: enter a full http or https address.");
            }
        }

        if (definition.Key == SettingCatalogue.AdminEmail && Loom.Mcp.Host.Security.UserEmail.SplitList(value).Any(e => !IsEmail(e)))
        {
            errors.Add($"{label}: every entry must be an email address.");
        }

        return errors;
    }

    /// <summary>Rules on the settings as they will be after the save. <paramref name="get"/> reads the effective value of a key.</summary>
    public static IReadOnlyList<string> CheckCombination(Func<string, string?> get, bool sourcesListed = false)
    {
        var errors = new List<string>();
        bool Has(string key) => !string.IsNullOrWhiteSpace(get(key));
        void Need(string key, string reason)
        {
            if (!Has(key))
            {
                errors.Add($"{SettingCatalogue.Find(key)?.Label ?? key} is required {reason}.");
            }
        }

        if (bool.TryParse(get(SettingCatalogue.AuthEnabled), out var authOn) && authOn)
        {
            Need(SettingCatalogue.AdminEmail, "to turn sign-in on, or nobody could open settings afterwards");
            if (string.Equals(get(SettingCatalogue.AuthProvider), "Oidc", StringComparison.OrdinalIgnoreCase))
            {
                Need("Oidc:Authority", "for OpenID Connect sign-in");
                Need("Oidc:ClientId", "for OpenID Connect sign-in");
                Need("Oidc:ClientSecret", "for OpenID Connect sign-in");
            }
            else
            {
                Need("AzureAdB2C:ClientId", "for B2C sign-in");
            }
        }

        // With Catalogue:Sources listed, the single-source settings are not what is scanned, so they are not required.
        switch (sourcesListed ? null : get(SettingCatalogue.RepoSource)?.Trim().ToUpperInvariant())
        {
            case "GITHUB":
                Need("Catalogue:GitHub:Owner", "for the GitHub source");
                Need("Catalogue:GitHub:Token", "for the GitHub source");
                break;
            case "AZUREDEVOPS":
                Need("Catalogue:AzureDevOps:Organization", "for the Azure DevOps source");
                Need("Catalogue:AzureDevOps:Project", "for the Azure DevOps source");
                break;
        }

        return errors;
    }

    private static IEnumerable<string> CheckPatterns(string label, string value)
    {
        var lines = value.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = 0; i < lines.Length; i++)
        {
            string? problem = null;
            try
            {
                _ = new System.Text.RegularExpressions.Regex(lines[i], System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
            }
            catch (ArgumentException ex)
            {
                problem = ex.Message;
            }

            if (problem is not null)
            {
                yield return $"{label}: line {i + 1} is not a valid regular expression ({problem}).";
            }
        }
    }

    private static bool IsEmail(string value)
    {
        var at = value.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == value.LastIndexOf('@') && value.IndexOf('.', at) > at + 1 && !value.EndsWith('.');
    }
}
