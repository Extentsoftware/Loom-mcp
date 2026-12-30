using System.Text.RegularExpressions;
using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Scanning;
using Loom.Mcp.Host.Discovery;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Overview;
using Loom.Mcp.Host.Persistence;
using Loom.Mcp.Host.Readme;
using Loom.Mcp.Host.Scanning;
using Loom.Mcp.Host.Settings;
using Loom.Mcp.Host.Sources;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Host.Groups;

/// <summary>
/// One group for each entry of <c>Catalogue:Groups</c>, kept in <c>groups/{id}.db</c> beside <c>Catalogue:DatabasePath</c>. With
/// no entries, or with <c>Catalogue:Sources</c> listed, there is also a group for the top-level <c>Catalogue</c> settings, kept in
/// that database. The list is fixed at startup; which one is the default can change while running.
/// </summary>
public sealed partial class CatalogueGroups
{
    public const string DefaultId = "default";

    internal const string DefaultIdUpper = "DEFAULT";

    private readonly Dictionary<string, CatalogueGroup> _groups = new(StringComparer.OrdinalIgnoreCase);
    private readonly IOptions<CatalogueOptions> _options;
    private readonly SqliteConnectionFactory _server;
    private readonly IHostApplicationLifetime _lifetime;
    private CancellationTokenSource? _scanAll;

    public CatalogueGroups(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var options = services.GetRequiredService<IOptions<CatalogueOptions>>();
        var declared = options.Value.Groups;

        // These ids name a file and an address. "sse" and "message" are taken by the MCP transport.
        var bad = declared.Keys.FirstOrDefault(id => !GroupIdRegex().IsMatch(id) || id.ToUpperInvariant() is "DEFAULT" or "SSE" or "MESSAGE");
        if (bad is not null)
        {
            throw new InvalidOperationException($"Catalogue:Groups:{bad}: a group id is letters and digits only, and may not be default, sse or message.");
        }

        _options = options;
        _server = services.GetRequiredService<SqliteConnectionFactory>();
        _lifetime = services.GetRequiredService<IHostApplicationLifetime>();
        // Sources listed at the top level were asked for by name, so they stay a group of their own.
        if (declared.Count == 0 || options.Value.Sources.Count > 0)
        {
            Add(services, DefaultId, "Default", false, options, _server, configuration);
        }

        foreach (var (id, group) in declared.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Sources.Count == 0)
            {
                throw new InvalidOperationException($"Catalogue:Groups:{id} has no Sources.");
            }

            var own = new GroupCatalogueOptions(options, id);
            Add(services, id, group.DisplayName.Length > 0 ? group.DisplayName : id, group.Untrusted, own, new SqliteConnectionFactory(own), Overlay(configuration, id));
        }
    }

    public IReadOnlyList<CatalogueGroup> All => [.. _groups.Values];

    public CatalogueGroup Default => Find(_options.Value.DefaultGroup) ?? _groups.Values.First();

    /// <summary>Whether a scan of every group, started by hand, is still going.</summary>
    public bool ScanningAll => Volatile.Read(ref _scanAll) is not null;

    /// <summary>Scans every group in turn in the background. False when that is already happening.</summary>
    public bool TryStartScanAll()
    {
        var run = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.ApplicationStopping);
        if (Interlocked.CompareExchange(ref _scanAll, run, null) is not null)
        {
            run.Dispose();
            return false;
        }

        _ = Task.Run(() => ScanAllAsync(run));
        return true;
    }

    /// <summary>Stops the scan of every group: the one running and those still to come.</summary>
    public void CancelScanAll()
    {
        try
        {
            Volatile.Read(ref _scanAll)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It finished as Cancel was pressed.
        }
    }

    private async Task ScanAllAsync(CancellationTokenSource run)
    {
        try
        {
            foreach (var group in All)
            {
                try
                {
                    await group.Scans.RunAsync(run.Token, "manual");
                }
#pragma warning disable CA1031 // One group's failure must not stop the rest; its monitor holds the error for the UI.
                catch (Exception) when (!run.IsCancellationRequested)
#pragma warning restore CA1031
                {
                }
                catch (Exception) when (run.IsCancellationRequested)
                {
                    break;
                }
            }
        }
        finally
        {
            Volatile.Write(ref _scanAll, null);
            run.Dispose();
        }
    }

    public CatalogueGroup? Find(string? id) => id is null ? null : _groups.GetValueOrDefault(id);

    public async Task InitialiseAsync(CancellationToken cancellationToken)
    {
        // The server's own database holds saved answers and access tokens, whether or not a group scans into it.
        await _server.InitialiseAsync(cancellationToken);
        foreach (var group in _groups.Values.Where(g => g.Connections != _server))
        {
            await group.Connections.InitialiseAsync(cancellationToken);
        }
    }

    // The group's own Discovery keys sit over the server's, which are still read live.
    private static IConfiguration Overlay(IConfiguration configuration, string id)
    {
        var own = configuration.GetSection($"{CatalogueOptions.SectionName}:Groups:{id}:Discovery").AsEnumerable(makePathsRelative: true)
            .Where(x => x.Value is not null)
            .Select(x => KeyValuePair.Create($"Discovery:{x.Key}", x.Value));
        return new ConfigurationBuilder().AddConfiguration(configuration).AddInMemoryCollection(own).Build();
    }

    private void Add(IServiceProvider services, string id, string displayName, bool untrusted, IOptions<CatalogueOptions> options, SqliteConnectionFactory connections, IConfiguration configuration)
    {
        var extractors = services.GetServices<IFactExtractor>().ToList();
        var naming = PlatformNaming.Parse(options.Value.ServicePrefixes);
        // Aliases are read on every call, so a saved change shows without a restart or a scan.
        var server = services.GetRequiredService<IConfiguration>();
        var reader = new SqliteCatalogueReader(connections, naming, () => ContributorAliases.Parse(server[SettingCatalogue.ContributorAliases]));
        var source = new ConfiguredRepoSource(options, services.GetServices<IRepoSourceFactory>());
        var plugins = new DiscoveryPlugins(extractors, configuration);
        var stamp = new DiscoveryStamp(services.GetRequiredService<SettingsDatabase>(), plugins, id == DefaultId ? null : id);
        var briefs = new ReadmeBriefService(
            services.GetRequiredService<IReadmeSummariser>(), new SqliteReadmeBriefStore(connections), services.GetRequiredService<ILogger<ReadmeBriefService>>());
        var overviews = new RepoOverviewService(
            reader, new SqliteReadmeBriefStore(connections), new SqliteRepoPurposeStore(connections),
            services.GetRequiredService<IRepoPurposeWriter>(), services.GetRequiredService<ILogger<RepoOverviewService>>());
        var scans = new CatalogueScanService(
            new RepoScanner(extractors, naming, TicketKeys.ParsePrefixes(options.Value.TicketPrefixes)), source, new SqliteCatalogueWriter(connections), new ScanMonitor(), briefs, overviews, plugins, stamp,
            services.GetRequiredService<IHostApplicationLifetime>(), services.GetRequiredService<ILogger<CatalogueScanService>>(),
            summariseReadmes: !untrusted);
        var pipelines = new ProjectPipelineStatusSource(options, reader, PipelineReaders.From(services));
        _groups[id] = new CatalogueGroup(id, displayName, untrusted, options, connections, reader, source, naming, scans, briefs, overviews, pipelines, stamp, new DiscoveryPreview(plugins, source));
    }

    [GeneratedRegex("^[A-Za-z0-9]+$")]
    private static partial Regex GroupIdRegex();
}
