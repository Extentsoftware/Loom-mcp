using Loom.Mcp.Core.Sources;
using Loom.Mcp.Host.Options;
using Loom.Mcp.Host.Sources;
using Loom.Mcp.Tests.Support;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Loom.Mcp.Tests.Sources;

public class ConfiguredRepoSourceTests
{
    [Fact]
    public async Task Follows_the_source_setting_on_every_call_without_a_restart()
    {
        var local = Path.Combine(Path.GetTempPath(), "loom-local-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(local, "repo-a", ".git"));
        try
        {
            var current = new CatalogueOptions { Source = "Local", LocalRoot = local };
            var live = new LiveOptions<CatalogueOptions>(new StaticOptionsMonitor<CatalogueOptions>(current));
            var services = new ServiceCollection()
                .AddSingleton<IOptions<CatalogueOptions>>(live)
                .AddHttpClient()
                .BuildServiceProvider();
            var source = new ConfiguredRepoSource(live,
            [
                new LocalFolderRepoSourceFactory(),
                new GitHubRepoSourceFactory(services.GetRequiredService<IHttpClientFactory>()),
            ]);

            (await source.ListAsync(TestContext.Current.CancellationToken)).Should().ContainSingle().Which.Name.Should().Be("repo-a");

            current.Source = "GitHub";
            var act = () => source.ListAsync(TestContext.Current.CancellationToken);
            (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Owner");
        }
        finally
        {
            Directory.Delete(local, recursive: true);
        }
    }
}
