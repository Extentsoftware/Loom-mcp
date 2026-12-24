using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Loom.Mcp.Host.Groups;
using Loom.Mcp.Host.Options;

namespace Loom.Mcp.Host.Settings;

/// <summary>
/// The source profile: repository sources and the groups that pick from them. It is saved as ordinary
/// <c>Catalogue:Connections</c> and <c>Catalogue:Groups</c> settings, so it reads the same as one written in a configuration
/// file, and it can be exported and imported as JSON. Tokens are stored encrypted and never leave through here.
/// Every write checks access again and is audited.
/// </summary>
public sealed partial class SourceProfileService(
    IConfiguration configuration,
    SettingsDatabase database,
    SettingsProtector protector,
    SettingsConfigurationSource source,
    SettingsService settings)
{
    private const string Connections = "Catalogue:Connections";
    private const string Groups = "Catalogue:Groups";
    private const string DefaultGroupKey = "Catalogue:DefaultGroup";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public IReadOnlyList<ConnectionForm> Sources()
    {
        var elsewhere = DeclaredElsewhere(Connections);
        return [.. configuration.GetSection(Connections).GetChildren()
            .OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
            .Select(c => new ConnectionForm
            {
                Name = c.Key,
                Type = c["Type"] ?? string.Empty,
                Owner = c["Owner"] ?? string.Empty,
                Organization = c["Organization"] ?? string.Empty,
                Projects = string.Join('\n', List(c, "Projects")),
                Root = c["Root"] ?? string.Empty,
                ApiUrl = c["ApiUrl"] ?? string.Empty,
                HasToken = !string.IsNullOrEmpty(c["Token"]),
                Editable = !elsewhere.Contains(c.Key),
            })];
    }

    public IReadOnlyList<GroupForm> RepositoryGroups()
    {
        var elsewhere = DeclaredElsewhere(Groups);
        return [.. configuration.GetSection(Groups).GetChildren()
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => ReadGroup(g, !elsewhere.Contains(g.Key)))];
    }

    /// <summary>The id of the group chosen to be the default, or blank when none has been.</summary>
    public string DefaultGroup => configuration[DefaultGroupKey] ?? string.Empty;

    public async Task<SaveResult> SetDefaultGroupAsync(string id, SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return Denied();
        }

        var known = RepositoryGroups().Select(g => g.Id).Append(CatalogueGroups.DefaultId);
        var match = known.FirstOrDefault(g => g.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return SaveResult.Failed($"There is no group called {id}.");
        }

        database.Upsert(DefaultGroupKey, match, false, access.Actor);
        database.Audit(access.Actor, DefaultGroupKey, "set");
        source.Provider.Refresh();
        return new SaveResult(true, [], ["Default group saved."], false);
    }

    public async Task<SaveResult> SaveSourceAsync(ConnectionForm form, bool isNew, SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return Denied();
        }

        var existing = Find(Sources(), form.Name.Trim());
        if (existing is { Editable: false })
        {
            return SaveResult.Failed($"Source {existing.Name} is declared in a configuration file or environment variable. Change it there.");
        }

        if (isNew && existing is not null)
        {
            return SaveResult.Failed($"There is already a source called {existing.Name}.");
        }

        var errors = CheckSource(form);
        if (errors.Count > 0)
        {
            return new SaveResult(false, errors, [], false);
        }

        WriteSource(form, existing, access.Actor);
        source.Provider.Refresh();
        return new SaveResult(true, [], ["Source saved."], false);
    }

    public async Task<SaveResult> DeleteSourceAsync(string name, SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return Denied();
        }

        var existing = Find(Sources(), name);
        if (existing is not { Editable: true })
        {
            return SaveResult.Failed($"Source {name} cannot be removed here.");
        }

        var users = RepositoryGroups().Where(g => g.Entries.Any(e => e.Source.Equals(existing.Name, StringComparison.OrdinalIgnoreCase))).Select(g => g.Id).ToList();
        if (users.Count > 0)
        {
            return SaveResult.Failed($"Source {existing.Name} is used by {string.Join(", ", users)}. Take it out of them first.");
        }

        Remove($"{Connections}:{existing.Name}");
        database.Audit(access.Actor, $"{Connections}:{existing.Name}", "source removed");
        source.Provider.Refresh();
        return new SaveResult(true, [], ["Source removed."], false);
    }

    public async Task<SaveResult> SaveGroupAsync(GroupForm form, bool isNew, SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return Denied();
        }

        var existing = RepositoryGroups().FirstOrDefault(g => g.Id.Equals(form.Id.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existing is { Editable: false })
        {
            return SaveResult.Failed($"Group {existing.Id} cannot be changed here.");
        }

        if (isNew && existing is not null)
        {
            return SaveResult.Failed($"There is already a group called {existing.Id}.");
        }

        var errors = CheckGroup(form, Sources());
        if (errors.Count > 0)
        {
            return new SaveResult(false, errors, [], false);
        }

        var restart = WriteGroup(form, existing, access.Actor);
        source.Provider.Refresh();
        return new SaveResult(true, [], [restart ? "Group saved. Restart Loom to apply it, then run a scan." : "Group saved. Run a scan to pick up the change."], restart);
    }

    public async Task<SaveResult> DeleteGroupAsync(string id, SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return Denied();
        }

        var existing = RepositoryGroups().FirstOrDefault(g => g.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (existing is not { Removable: true })
        {
            return SaveResult.Failed($"Group {id} cannot be removed here.");
        }

        Remove($"{Groups}:{existing.Id}");
        database.Audit(access.Actor, $"{Groups}:{existing.Id}", "group removed");
        source.Provider.Refresh();
        settings.RequireRestart();
        return new SaveResult(true, [], [$"Group removed. Restart Loom to apply it. Its catalogue file, groups/{existing.Id}.db, is left on disk."], true);
    }

    /// <summary>The profile as JSON, without tokens.</summary>
    public async Task<string?> ExportAsync(SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return null;
        }

        var document = new ProfileDocument
        {
            DefaultGroup = Blank(DefaultGroup),
            Sources = Sources().ToDictionary(s => s.Name, s => new SourceDocument
            {
                Type = s.Type,
                Owner = Blank(s.Owner),
                Organization = Blank(s.Organization),
                Projects = s.Projects.Length == 0 ? null : [.. Lines(s.Projects)],
                Root = Blank(s.Root),
                ApiUrl = Blank(s.ApiUrl),
            }),
            // Groups written the older way, with their sources spelled out in place, have no form here.
            Groups = RepositoryGroups().Where(g => g.Entries.Count > 0).ToDictionary(g => g.Id, g => new GroupDocument
            {
                DisplayName = Blank(g.DisplayName),
                Untrusted = g.Untrusted,
                UseLocalBranches = g.UseLocalBranches,
                ServicePrefixes = Blank(g.ServicePrefixes),
                Sources = g.Entries.ToDictionary(e => e.Source, e => new EntryDocument { Repositories = e.All ? null : e.Repositories }),
            }),
        };
        return JsonSerializer.Serialize(document, Json);
    }

    /// <summary>
    /// Adds and replaces the sources and groups named in <paramref name="json"/>; others are left alone. Nothing is written
    /// unless all of it can be.
    /// </summary>
    public async Task<SaveResult> ImportAsync(string json, SettingsAccess access)
    {
        if (await access.EvaluateAsync() != AccessState.Granted)
        {
            return Denied();
        }

        ProfileDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ProfileDocument>(json, Json);
        }
        catch (JsonException ex)
        {
            return SaveResult.Failed($"That is not a source profile: {ex.Message}");
        }

        if (document is null || (document.Sources is not { Count: > 0 } && document.Groups is not { Count: > 0 }))
        {
            return SaveResult.Failed("There are no sources or groups in that JSON.");
        }

        var errors = new List<string>();
        var sources = Sources();
        var newSources = new List<(ConnectionForm Form, ConnectionForm? Existing)>();
        foreach (var (name, s) in document.Sources ?? [])
        {
            var existing = Find(sources, name);
            var form = new ConnectionForm
            {
                Name = name,
                Type = s?.Type ?? string.Empty,
                Owner = s?.Owner ?? string.Empty,
                Organization = s?.Organization ?? string.Empty,
                Projects = string.Join('\n', s?.Projects ?? []),
                Root = s?.Root ?? string.Empty,
                ApiUrl = s?.ApiUrl ?? string.Empty,
            };
            if (existing is { Editable: false })
            {
                errors.Add($"Source {existing.Name} is declared in configuration and cannot be imported over.");
            }

            errors.AddRange(CheckSource(form));
            newSources.Add((form, existing));
        }

        var known = newSources.Select(s => s.Form).Concat(sources.Where(s => !newSources.Any(n => n.Form.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase)))).ToList();
        var groups = RepositoryGroups();
        var newGroups = new List<(GroupForm Form, GroupForm? Existing)>();
        foreach (var (id, g) in document.Groups ?? [])
        {
            var existing = groups.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            var form = new GroupForm
            {
                Id = id,
                DisplayName = g?.DisplayName ?? string.Empty,
                Untrusted = g?.Untrusted ?? false,
                UseLocalBranches = g?.UseLocalBranches ?? false,
                ServicePrefixes = g?.ServicePrefixes ?? string.Empty,
                Entries = [.. (g?.Sources ?? []).Select(e => new GroupEntryForm
                {
                    Source = e.Key,
                    All = e.Value?.Repositories is not { Count: > 0 },
                    Repositories = e.Value?.Repositories ?? [],
                })],
            };
            if (existing is { Editable: false })
            {
                errors.Add($"Group {existing.Id} cannot be imported over.");
            }

            errors.AddRange(CheckGroup(form, known));
            newGroups.Add((form, existing));
        }

        var chosen = document.DefaultGroup;
        if (chosen is not null)
        {
            chosen = newGroups.Select(g => g.Form.Id).Concat(groups.Select(g => g.Id)).Append(CatalogueGroups.DefaultId)
                .FirstOrDefault(g => g.Equals(document.DefaultGroup, StringComparison.OrdinalIgnoreCase));
            if (chosen is null)
            {
                errors.Add($"Default group: there is no group called {document.DefaultGroup}.");
            }
        }

        if (errors.Count > 0)
        {
            return new SaveResult(false, errors, [], false);
        }

        if (chosen is not null)
        {
            database.Upsert(DefaultGroupKey, chosen, false, access.Actor);
            database.Audit(access.Actor, DefaultGroupKey, "set");
        }

        foreach (var (form, existing) in newSources)
        {
            WriteSource(form, existing, access.Actor);
        }

        var restart = false;
        foreach (var (form, existing) in newGroups)
        {
            restart |= WriteGroup(form, existing, access.Actor);
        }

        source.Provider.Refresh();
        var note = $"Imported {newSources.Count} sources and {newGroups.Count} groups. Tokens are not in the file: add any that are needed.";
        return new SaveResult(true, [], restart ? [note, "Restart Loom to apply the groups."] : [note], restart);
    }

    private static SaveResult Denied() => SaveResult.Failed("You are not allowed to change settings.");

    private static ConnectionForm? Find(IReadOnlyList<ConnectionForm> sources, string name) =>
        sources.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static List<string> CheckSource(ConnectionForm form)
    {
        var errors = new List<string>();
        var name = form.Name.Trim();
        if (!NameRegex().IsMatch(name))
        {
            errors.Add($"Source name \"{name}\": use letters and digits.");
        }

        switch (form.Type)
        {
            case "GitHub" when !OwnerRegex().IsMatch(form.Owner.Trim()):
                errors.Add($"Source {name}: give the GitHub organisation or user.");
                break;
            case "AzureDevOps" when form.Organization.Trim().Length == 0:
                errors.Add($"Source {name}: give the Azure DevOps organisation.");
                break;
            case "AzureDevOps" when Lines(form.Projects).Count == 0:
                errors.Add($"Source {name}: give at least one project.");
                break;
            case "AzureDevOps" when Lines(form.Projects).Any(p => p.Contains('/', StringComparison.Ordinal) || p.Contains('@', StringComparison.Ordinal)):
                errors.Add($"Source {name}: a project name may not contain / or @.");
                break;
            case "Local" when form.Root.Trim().Length == 0:
                errors.Add($"Source {name}: give the folder that holds the clones.");
                break;
            case "GitHub" or "AzureDevOps" or "Local":
                break;
            default:
                errors.Add($"Source {name}: the type is GitHub, AzureDevOps or Local.");
                break;
        }

        var api = form.ApiUrl.Trim();
        if (api.Length > 0 && !(Uri.TryCreate(api, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps))
        {
            errors.Add($"Source {name}: the API address must start with https://.");
        }

        return errors;
    }

    // Checked here because a bad group would stop the server from starting.
    private static List<string> CheckGroup(GroupForm form, IReadOnlyList<ConnectionForm> sources)
    {
        var errors = new List<string>();
        var id = form.Id.Trim();
        if (!NameRegex().IsMatch(id) || id.ToUpperInvariant() is CatalogueGroups.DefaultIdUpper or "SSE" or "MESSAGE")
        {
            errors.Add($"Group \"{id}\": an id is letters and digits only, and may not be default, sse or message.");
        }

        if (form.Entries.Count == 0)
        {
            errors.Add($"Group {id}: add at least one source.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in form.Entries)
        {
            if (Find(sources, entry.Source) is null)
            {
                errors.Add(entry.Source.Length == 0 ? $"Group {id}: choose a source." : $"Group {id}: there is no source called {entry.Source}.");
            }
            else if (!seen.Add(entry.Source))
            {
                errors.Add($"Group {id}: {entry.Source} is there twice.");
            }
            else if (!entry.All && !entry.Repositories.Any(r => !string.IsNullOrWhiteSpace(r)))
            {
                errors.Add($"Group {id}: tick at least one repository from {entry.Source}, or take all of them.");
            }
        }

        return errors;
    }

    // A saved token is only ever sent where it was entered for: changing the type or address drops it.
    private void WriteSource(ConnectionForm form, ConnectionForm? existing, string actor)
    {
        var name = existing?.Name ?? form.Name.Trim();
        var prefix = $"{Connections}:{name}";
        var keepToken = existing is not null && !form.ClearToken && form.NewToken.Trim().Length == 0
            && existing.Type == form.Type && existing.ApiUrl == form.ApiUrl.Trim();
        Remove(prefix, keepToken ? $"{prefix}:Token" : null);

        Set($"{prefix}:Type", form.Type, actor);
        switch (form.Type)
        {
            case "GitHub":
                Set($"{prefix}:Owner", form.Owner, actor);
                Set($"{prefix}:ApiUrl", form.ApiUrl, actor);
                break;
            case "AzureDevOps":
                Set($"{prefix}:Organization", form.Organization, actor);
                SetList($"{prefix}:Projects", Lines(form.Projects), actor);
                break;
            default:
                Set($"{prefix}:Root", form.Root, actor);
                break;
        }

        if (form.Type != "Local" && form.NewToken.Trim().Length > 0 && !form.ClearToken)
        {
            database.Upsert($"{prefix}:Token", protector.Protect(form.NewToken.Trim()), true, actor);
        }

        database.Audit(actor, prefix, existing is null ? "source added" : "source changed");
    }

    // Returns true when the change waits for a restart: the sources are read at each scan, the rest at startup.
    private bool WriteGroup(GroupForm form, GroupForm? existing, string actor)
    {
        var id = existing?.Id ?? form.Id.Trim();
        var prefix = $"{Groups}:{id}";
        Remove(prefix);
        Set($"{prefix}:DisplayName", form.DisplayName, actor);
        Set($"{prefix}:ServicePrefixes", form.ServicePrefixes, actor);
        Set($"{prefix}:Untrusted", form.Untrusted ? "true" : "false", actor);
        Set($"{prefix}:UseLocalBranches", form.UseLocalBranches ? "true" : "false", actor);
        foreach (var entry in form.Entries)
        {
            var name = Sources().FirstOrDefault(s => s.Name.Equals(entry.Source, StringComparison.OrdinalIgnoreCase))?.Name ?? entry.Source;
            Set($"{prefix}:Sources:{name}:Connection", name, actor);
            if (!entry.All)
            {
                SetList($"{prefix}:Sources:{name}:Repositories", entry.Repositories, actor);
            }
        }

        database.Audit(actor, prefix, existing is null ? "group added" : "group changed");
        var restart = existing is null
            || existing.Untrusted != form.Untrusted
            || existing.DisplayName != form.DisplayName.Trim()
            || existing.ServicePrefixes != form.ServicePrefixes.Trim();
        if (restart)
        {
            settings.RequireRestart();
        }

        return restart;
    }

    private void Set(string key, string value, string actor)
    {
        if (value.Trim().Length > 0)
        {
            database.Upsert(key, value.Trim(), false, actor);
        }
    }

    private void SetList(string key, IEnumerable<string> values, string actor)
    {
        var i = 0;
        foreach (var value in values.Select(v => v.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Set($"{key}:{i++}", value, actor);
        }
    }

    private void Remove(string section, string? except = null)
    {
        var prefix = section + ":";
        foreach (var row in database.ReadAll().Where(r => r.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (!row.Key.Equals(except, StringComparison.OrdinalIgnoreCase))
            {
                database.Delete(row.Key);
            }
        }
    }

    // Names that anything other than the settings page declares.
    private HashSet<string> DeclaredElsewhere(string section)
    {
        var providers = configuration is IConfigurationRoot root ? root.Providers : [];
        return providers
            .Where(p => !ReferenceEquals(p, source.Provider))
            .SelectMany(p => p.GetChildKeys([], section))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static GroupForm ReadGroup(IConfigurationSection group, bool savedHere)
    {
        var sources = group.GetSection("Sources").GetChildren().ToList();
        var entries = sources
            .Where(s => !string.IsNullOrEmpty(s["Connection"]))
            .Select(s =>
            {
                var picks = List(s, "Repositories");
                return new GroupEntryForm { Source = s["Connection"]!, All = picks.Count == 0, Repositories = picks };
            })
            .ToList();
        return new GroupForm
        {
            Id = group.Key,
            DisplayName = group["DisplayName"] ?? string.Empty,
            Untrusted = bool.TryParse(group["Untrusted"], out var untrusted) && untrusted,
            UseLocalBranches = bool.TryParse(group["UseLocalBranches"], out var local) && local,
            ServicePrefixes = group["ServicePrefixes"] ?? string.Empty,
            Entries = entries,
            // Saving would lose a source spelled out in place, so such a group is not edited here.
            Editable = savedHere && entries.Count == sources.Count,
            Removable = savedHere,
        };
    }

    private static List<string> List(IConfigurationSection section, string name) =>
        [.. section.GetSection(name).GetChildren().OrderBy(c => int.TryParse(c.Key, out var i) ? i : int.MaxValue).Select(c => c.Value ?? string.Empty)];

    private static List<string> Lines(string text) =>
        [.. text.Split(['\n', '\r', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static string? Blank(string value) => value.Length == 0 ? null : value;

    [GeneratedRegex("^[A-Za-z0-9]+$")]
    private static partial Regex NameRegex();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex OwnerRegex();

    private sealed class ProfileDocument
    {
        public string? DefaultGroup { get; set; }

        public Dictionary<string, SourceDocument>? Sources { get; set; }

        public Dictionary<string, GroupDocument>? Groups { get; set; }
    }

    private sealed class SourceDocument
    {
        public string? Type { get; set; }

        public string? Owner { get; set; }

        public string? Organization { get; set; }

        public List<string>? Projects { get; set; }

        public string? Root { get; set; }

        public string? ApiUrl { get; set; }
    }

    private sealed class GroupDocument
    {
        public string? DisplayName { get; set; }

        public bool Untrusted { get; set; }

        public bool UseLocalBranches { get; set; }

        public string? ServicePrefixes { get; set; }

        public Dictionary<string, EntryDocument>? Sources { get; set; }
    }

    private sealed class EntryDocument
    {
        /// <summary>Left out to take every repo the source has.</summary>
        public List<string>? Repositories { get; set; }
    }
}
