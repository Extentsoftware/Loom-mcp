using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds the Key Vault secret names a repo asks for. It records names only, never values.
/// Certain: a string literal passed to GetSecret/GetSecretAsync, @Microsoft.KeyVault(...) settings, the SecretsFilter of an
/// AzureKeyVault task, az keyvault secret calls and Helm CSI objectName entries.
/// Probable: a setting or property called ...SecretName or ...KeySecret whose value looks like a secret name (kebab-case with a
/// hyphen), so a stray password or token in a property of another name is never recorded.
/// Names with a run-time placeholder ({0}, {env}) are kept as written and labelled "pattern".
/// The vault is recorded only when the repo names exactly one.
/// </summary>
public sealed partial class KeyVaultSecretExtractor : IDiscoveryPlugin
{
    private static readonly ExtractorInfo Description = new(
        "key-vault-secrets",
        "Key Vault secrets",
        "Finds Azure Key Vault secret names read by code, settings and pipelines. Switch off if you do not use Key Vault.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var found = new HashSet<SecretRefFact>();
        var vaults = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in files.Paths.Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p)))
        {
            var text = IsCandidate(path) ? files.ReadText(path) : null;
            if (text is null)
            {
                continue;
            }

            foreach (Match v in VaultHostRegex().Matches(text))
            {
                vaults.Add(v.Groups[1].Value);
            }

            ReadReferences(text, path, found);
            if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                ReadCode(text, path, found);
            }
            else if (AppSettingsExtractor.IsAppSettings(path))
            {
                ReadSettings(AppSettingsExtractor.Flatten(text), path, found);
            }
            else if (IsPipeline(path))
            {
                ReadPipeline(text, path, found);
            }
        }

        var vault = vaults.Count == 1 ? vaults.First() : null;
        facts.SecretRefs.AddRange(found
            .Select(f => f.Vault is null && vault is not null ? f with { Vault = vault } : f)
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Kind, StringComparer.Ordinal).ThenBy(f => f.SourceFile, StringComparer.Ordinal));
    }

    private static bool IsCandidate(string path) =>
        path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
        || IsPipeline(path) || path.EndsWith(".config", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".bicep", StringComparison.OrdinalIgnoreCase);

    private static bool IsPipeline(string path) =>
        path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase);

    private static void ReadReferences(string text, string path, HashSet<SecretRefFact> found)
    {
        foreach (Match m in KeyVaultReferenceUriRegex().Matches(text))
        {
            found.Add(new SecretRefFact(m.Groups[2].Value, "reference", "certain", m.Groups[1].Value, path));
        }

        foreach (Match m in KeyVaultReferenceNamedRegex().Matches(text))
        {
            found.Add(new SecretRefFact(m.Groups[2].Value, "reference", "certain", m.Groups[1].Value, path));
        }
    }

    private static void ReadCode(string text, string path, HashSet<SecretRefFact> found)
    {
        foreach (Match m in GetSecretLiteralRegex().Matches(text))
        {
            Add(found, m.Groups[1].Value, "code", "certain", path);
        }

        foreach (Match m in SecretNamePropertyRegex().Matches(text))
        {
            if (LooksLikeSecretName(m.Groups[1].Value))
            {
                Add(found, m.Groups[1].Value, "setting", "probable", path);
            }
        }
    }

    private static void ReadSettings(List<(string Path, string Value)> leaves, string path, HashSet<SecretRefFact> found)
    {
        foreach (var (settingPath, value) in leaves)
        {
            var key = settingPath[(settingPath.LastIndexOf(':') + 1)..];
            if (SecretNameKeyRegex().IsMatch(key) && LooksLikeSecretName(value))
            {
                Add(found, value, "setting", "probable", path);
            }
        }
    }

    private static void ReadPipeline(string text, string path, HashSet<SecretRefFact> found)
    {
        foreach (Match m in SecretsFilterRegex().Matches(text))
        {
            foreach (var name in m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(n => n != "*"))
            {
                Add(found, name, "pipeline", "certain", path);
            }
        }

        foreach (Match m in AzKeyVaultSecretRegex().Matches(text))
        {
            Add(found, m.Groups[1].Value, "pipeline", "certain", path);
        }

        if (text.Contains("SecretProviderClass", StringComparison.Ordinal))
        {
            foreach (Match m in CsiObjectNameRegex().Matches(text))
            {
                Add(found, m.Groups[1].Value, "helm", "certain", path);
            }
        }
    }

    private static void Add(HashSet<SecretRefFact> found, string name, string kind, string confidence, string path)
    {
        if (!IsPlausibleName(name))
        {
            return;
        }

        var pattern = name.Contains('{', StringComparison.Ordinal) || name.Contains("$(", StringComparison.Ordinal);
        found.Add(new SecretRefFact(name, kind, pattern ? "pattern" : confidence, null, path));
    }

    /// <summary>Key Vault names hold letters, digits and hyphens; a placeholder such as {0} or $(env) may stand in for part.</summary>
    private static bool IsPlausibleName(string name) =>
        name.Length is >= 2 and <= 127 && PlausibleNameRegex().IsMatch(name) && PlaceholderRegex().Replace(name, string.Empty).Count(char.IsLetterOrDigit) >= 3;

    private static bool LooksLikeSecretName(string value) =>
        value.Contains('-', StringComparison.Ordinal) && value.Length >= 8 && KebabRegex().IsMatch(value);

    [GeneratedRegex(@"\bGetSecret(?:Value)?(?:Async)?\s*\(\s*\$?""([^""\r\n]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex GetSecretLiteralRegex();

    [GeneratedRegex(@"\b\w*(?:SecretName|KeySecret)\s*(?:\{[^}]*\}\s*)?=\s*""([^""\r\n]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex SecretNamePropertyRegex();

    [GeneratedRegex(@"^(?:\w*SecretName|\w*KeySecret|KeyVaultSecret\w*)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SecretNameKeyRegex();

    [GeneratedRegex(@"@Microsoft\.KeyVault\(\s*SecretUri\s*=\s*https://([a-z0-9-]+)\.vault\.azure\.net/secrets/([A-Za-z0-9-]+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex KeyVaultReferenceUriRegex();

    [GeneratedRegex(@"@Microsoft\.KeyVault\(\s*VaultName\s*=\s*([A-Za-z0-9-]+)\s*;\s*SecretName\s*=\s*([A-Za-z0-9-]+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex KeyVaultReferenceNamedRegex();

    [GeneratedRegex(@"\bSecretsFilter\s*:\s*['""]?([^'""\r\n#]+)", RegexOptions.CultureInvariant)]
    private static partial Regex SecretsFilterRegex();

    [GeneratedRegex(@"az\s+keyvault\s+secret\s+(?:show|download)\b[^\r\n]*?(?:--name|-n)\s+['""]?([A-Za-z0-9\-$()_{}.]+)", RegexOptions.CultureInvariant)]
    private static partial Regex AzKeyVaultSecretRegex();

    [GeneratedRegex(@"\bobjectName\s*:\s*['""]?([A-Za-z0-9\-{}$()._]+)", RegexOptions.CultureInvariant)]
    private static partial Regex CsiObjectNameRegex();

    [GeneratedRegex(@"https://([a-z0-9][a-z0-9-]{1,22}[a-z0-9])\.vault\.azure\.net", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex VaultHostRegex();

    [GeneratedRegex(@"\{[^}]*\}|\$\([^)]*\)|\$\w+", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"^[A-Za-z0-9{}$()._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PlausibleNameRegex();

    [GeneratedRegex(@"^[a-z0-9]+(?:[-.{}0-9a-z]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex KebabRegex();
}
