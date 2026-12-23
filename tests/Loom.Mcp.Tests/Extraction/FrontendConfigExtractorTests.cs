using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class FrontendConfigExtractorTests
{
    private const string AppConfig = """
        var appConfig = {
          appEnvironment: "${acme_environment}",
          baseUrl: "https://${customDomain}/findsuppliers",
          adminApi: "https://${acmeApimHost}/acme-admin-api/api",
          searchEngineApiEndpoint: "https://${acmeApimHost}/acme-suppliersearch-api",
          local: "http://localhost:9000/x"
        };
        """;

    private const string ConfigMap = """
        data:
          appConfig: |
            var appConfig = {
              "adminApi": "https://{{ .Values.acme.acmeApimHost }}/acme-admin-api/api/",
              "complianceStatementApi": "https://{{ .Values.acme.acmeApimHost }}/acme-compliance-statement-api/api",
              "companySearchApiUrl":
                "https://{{ .Values.acme.acmeApimHost }}/acme-companysearch-api/api",
            };
        """;

    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "suppliersourcingappui" };
        new FrontendConfigExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    [Fact]
    public void Reads_gateway_urls_from_app_config_and_skips_localhost()
    {
        var facts = Run(new Dictionary<string, string> { ["config/appConfig.js"] = AppConfig });

        facts.ServiceLinks.Select(s => s.ConfigKey).Should().Contain(["adminApi", "searchEngineApiEndpoint", "baseUrl"]);
        facts.ServiceLinks.Should().NotContain(s => s.Url.Contains("localhost", StringComparison.Ordinal));
    }

    [Fact]
    public void Reads_a_helm_config_map_including_values_on_the_next_line()
    {
        var facts = Run(new Dictionary<string, string> { ["charts/ui/templates/configMap.yaml"] = ConfigMap });

        facts.ServiceLinks.Select(s => s.ConfigKey).Should().Contain(["adminApi", "complianceStatementApi", "companySearchApiUrl"]);
    }

    [Fact]
    public void The_same_url_in_several_files_is_recorded_once()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["config/appConfig.js"] = AppConfig,
            ["scripts/appConfig.template.js"] = AppConfig,
        });

        facts.ServiceLinks.Count(s => s.ConfigKey == "adminApi").Should().Be(1);
    }

    [Fact]
    public void Build_output_and_specs_are_ignored()
    {
        var facts = Run(new Dictionary<string, string>
        {
            ["build/appConfig.js"] = AppConfig,
            ["src/single-spa/AppConfig.spec.ts"] = AppConfig,
        });

        facts.ServiceLinks.Should().BeEmpty();
    }
}
