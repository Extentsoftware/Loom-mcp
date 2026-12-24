using Microsoft.Extensions.Configuration;

namespace Loom.Mcp.Host.Settings;

/// <summary>Reads, validates and saves the settings the page edits. Every write checks access again and leaves an audit entry without the value.</summary>
public sealed class SettingsService(
    IConfiguration configuration,
    SettingsDatabase database,
    SettingsProtector protector,
    SettingsConfigurationSource source,
    SettingDefinitions definitions,
    IHostApplicationLifetime lifetime)
{
    private volatile bool _restartPending;

    public bool RestartPending => _restartPending;

    /// <summary>Notes that something saved elsewhere on the page waits for a restart.</summary>
    public void RequireRestart() => _restartPending = true;

    public IReadOnlyList<SettingView> Describe()
    {
        var saved = database.ReadAll().ToDictionary(s => s.Key, StringComparer.OrdinalIgnoreCase);
        return [.. definitions.All.Select(d => View(d, saved))];
    }

    public IReadOnlyList<SettingsAuditEntry> RecentAudit() => database.RecentAudit(30);

    public async Task<SaveResult> SaveAsync(IReadOnlyList<SettingEdit> edits, SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return SaveResult.Failed("You are not allowed to change settings.");
        }

        var errors = new List<string>();
        var known = new List<(SettingEdit Edit, SettingDefinition Definition)>();
        foreach (var edit in edits)
        {
            var definition = definitions.Find(edit.Key);
            if (definition is null)
            {
                errors.Add($"{edit.Key} is not a setting that can be changed here.");
            }
            else if (SettingsEnvironment.IsSetByEnvironment(definition.Key))
            {
                errors.Add($"{definition.Label} is set by an environment variable, which takes priority. Remove the variable to change it here.");
            }
            else
            {
                known.Add((edit, definition));
                if (!string.IsNullOrWhiteSpace(edit.Value) && !edit.Clear)
                {
                    errors.AddRange(SettingsValidator.CheckEdit(definition, edit.Value.Trim()));
                }
            }
        }

        if (errors.Count == 0)
        {
            errors.AddRange(SettingsValidator.CheckCombination(key => After(key, known)));
        }

        if (errors.Count > 0)
        {
            return new SaveResult(false, errors, [], false);
        }

        var restart = Apply(known, access.Actor);
        source.Provider.Refresh();
        _restartPending |= restart;
        var notes = new List<string>();
        if (restart)
        {
            notes.Add("Some of these changes only take effect after a restart.");
        }

        if (known.Any(k => k.Definition.Key.StartsWith("Discovery:", StringComparison.OrdinalIgnoreCase)))
        {
            notes.Add("Discovery rules changed. Run a scan so the catalogue reflects them.");
        }

        return new SaveResult(true, [], notes, restart);
    }

    /// <summary>The keys of retired settings that still have a saved value.</summary>
    public IReadOnlyList<string> RetiredSaved() =>
        [.. database.ReadAll().Select(s => s.Key).Where(k => SettingCatalogue.Retired.Contains(k, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)];

    public async Task<bool> RemoveRetiredAsync(SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return false;
        }

        foreach (var key in RetiredSaved())
        {
            database.Delete(key);
            database.Audit(access.Actor, key, "cleared");
        }

        source.Provider.Refresh();
        return true;
    }

    public async Task<bool> RestartAsync(SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return false;
        }

        database.Audit(access.Actor, "(application)", "restart requested");
        lifetime.StopApplication();
        return true;
    }

    private bool Apply(List<(SettingEdit Edit, SettingDefinition Definition)> edits, string actor)
    {
        var restart = false;
        foreach (var (edit, definition) in edits)
        {
            var value = edit.Value?.Trim();
            if (edit.Clear || (string.IsNullOrEmpty(value) && !definition.Secret))
            {
                if (database.Delete(definition.Key))
                {
                    database.Audit(actor, definition.Key, edit.Clear ? "cleared" : "reset to default");
                    restart |= definition.NeedsRestart;
                }
            }
            else if (!string.IsNullOrEmpty(value))
            {
                database.Upsert(definition.Key, definition.Secret ? protector.Protect(value) : value, definition.Secret, actor);
                database.Audit(actor, definition.Key, "set");
                restart |= definition.NeedsRestart;
            }
        }

        return restart;
    }

    private string? After(string key, List<(SettingEdit Edit, SettingDefinition Definition)> edits)
    {
        var match = edits.FirstOrDefault(e => string.Equals(e.Definition.Key, key, StringComparison.OrdinalIgnoreCase));
        if (match.Edit is null)
        {
            return configuration[key];
        }

        if (match.Edit.Clear)
        {
            return WithoutSavedSettings(key);
        }

        if (string.IsNullOrWhiteSpace(match.Edit.Value))
        {
            return match.Definition.Secret ? configuration[key] : WithoutSavedSettings(key);
        }

        return match.Edit.Value.Trim();
    }

    // What the setting would be if its saved override were removed: the value from the other configuration sources.
    private string? WithoutSavedSettings(string key)
    {
        if (configuration is not IConfigurationRoot root)
        {
            return null;
        }

        foreach (var provider in root.Providers.Reverse())
        {
            if (!ReferenceEquals(provider, source.Provider) && provider.TryGet(key, out var value))
            {
                return value;
            }
        }

        return null;
    }

    private SettingView View(SettingDefinition definition, Dictionary<string, StoredSetting> saved)
    {
        var effective = configuration[definition.Key];
        var isSet = !string.IsNullOrWhiteSpace(effective);
        var origin = SettingsEnvironment.IsSetByEnvironment(definition.Key) ? SettingSource.Environment
            : saved.ContainsKey(definition.Key) ? SettingSource.Saved
            : isSet ? SettingSource.Default
            : SettingSource.NotSet;
        return new SettingView(definition, definition.Secret ? null : effective, isSet, origin);
    }
}
