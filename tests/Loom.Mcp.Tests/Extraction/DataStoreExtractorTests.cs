using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class DataStoreExtractorTests
{
    private const string ElasticSettings = """
        {
          "LocationElasticSearchConfiguration": {
            "ElasticInstanceNameFormat": "acme-{0}-elastic",
            "ElasticSearchUrlFormat": "https://acme-{0}-elastic.es.francecentral.azure.elastic-cloud.com",
            "LocationIndex": "location-index",
            "PolygonIndex": "location-poly-index"
          }
        }
        """;

    private const string CosmosSettings = """
        {
          "CosmosDbConfiguration": {
            "Endpoint": "https://acct.documents.azure.com:443/",
            "DatabaseName": "shopfront-search",
            "ContainerName": "suppliers"
          }
        }
        """;

    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "location-api" };
        new DataStoreExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    [Fact]
    public void Reads_the_elasticsearch_cluster_and_indexes_from_settings()
    {
        var facts = Run(new Dictionary<string, string> { ["Api/appsettings.json"] = ElasticSettings });

        facts.DbAccess.Should().Contain(d => d.ObjectType == "elasticsearch" && d.ObjectName == "acme-{0}-elastic");
        facts.DbAccess.Where(d => d.ObjectType == "elasticsearch").Select(d => d.ObjectName).Should().Equal("acme-{0}-elastic");
        facts.DbAccess.Where(d => d.ObjectType == "index").Select(d => d.ObjectName).Should().BeEquivalentTo("location-index", "location-poly-index");
    }

    [Fact]
    public void Reads_index_literals_from_code_that_uses_an_elastic_client()
    {
        var code = "var r = await _client.SearchAsync<Loc>(s => s.Index(\"location-index-v2\"));\nIElasticClient _client;";

        var facts = Run(new Dictionary<string, string> { ["Svc/Search.cs"] = code });

        facts.DbAccess.Should().ContainSingle(d => d.ObjectType == "index" && d.ObjectName == "location-index-v2");
    }

    [Fact]
    public void An_elastic_client_with_no_readable_index_is_recorded_as_unnamed()
    {
        var facts = Run(new Dictionary<string, string> { ["Svc/Search.cs"] = "IElasticClient client; client.Search<X>(s => s.Index(name));" });

        facts.DbAccess.Should().ContainSingle(d => d.ObjectType == "elasticsearch" && d.ObjectName.StartsWith('('));
    }

    [Fact]
    public void Code_without_an_elastic_client_is_not_mined_for_index_names()
    {
        var facts = Run(new Dictionary<string, string> { ["Svc/Other.cs"] = "var x = \"table-index\";" });

        facts.DbAccess.Should().BeEmpty();
    }

    [Fact]
    public void Reads_cosmos_account_database_and_container_from_settings_and_code()
    {
        var code = "var c = client.GetContainer(\"search\", \"docs\");\nCosmosClient client;";
        var facts = Run(new Dictionary<string, string>
        {
            ["Api/appsettings.json"] = CosmosSettings,
            ["Data/Repo.cs"] = code,
        });

        facts.DbAccess.Should().Contain(d => d.ObjectType == "cosmosdb" && d.ObjectName == "acct.documents.azure.com");
        facts.DbAccess.Should().Contain(d => d.ObjectType == "cosmos-database" && d.ObjectName == "shopfront-search");
        facts.DbAccess.Should().Contain(d => d.ObjectType == "cosmos-container" && d.ObjectName == "suppliers");
        facts.DbAccess.Should().Contain(d => d.ObjectType == "cosmos-database" && d.ObjectName == "search");
        facts.DbAccess.Should().Contain(d => d.ObjectType == "cosmos-container" && d.ObjectName == "docs");
    }

    [Fact]
    public void Packages_prove_the_store_even_when_no_name_is_readable()
    {
        var project = "<Project><ItemGroup><PackageReference Include=\"Microsoft.Azure.Cosmos\" /><PackageReference Include=\"NEST\" /><PackageReference Include=\"StackExchange.Redis\" /></ItemGroup></Project>";

        var facts = Run(new Dictionary<string, string> { ["Data/Data.csproj"] = project });

        facts.DbAccess.Select(d => d.ObjectType).Should().BeEquivalentTo("cosmosdb", "elasticsearch", "redis");
    }

    [Fact]
    public void A_database_name_under_a_cosmos_section_is_not_reported_as_a_sql_database()
    {
        var facts = new RepoFacts { Name = "x" };
        new AppSettingsExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["Api/appsettings.json"] = CosmosSettings }), facts);

        facts.DbAccess.Should().BeEmpty();
    }

    [Fact]
    public void Reads_index_names_from_an_index_configuration_section_without_elastic_in_its_name()
    {
        var settings = """{ "IndexConfiguration": { "SupplierIndexName": "supplier-index", "SupplyChainIndexName": "supplychain-index", "PrettyJson": false } }""";

        var facts = Run(new Dictionary<string, string> { ["Api/appsettings.json"] = settings });

        facts.DbAccess.Where(d => d.ObjectType == "index").Select(d => d.ObjectName).Should().BeEquivalentTo("supplier-index", "supplychain-index");
    }

    [Fact]
    public void An_elastic_cloud_url_is_a_data_store_not_a_link_to_another_repo()
    {
        var facts = new RepoFacts { Name = "supplier-search" };
        new AppSettingsExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["Api/appsettings.json"] = ElasticSettings }), facts);

        facts.ServiceLinks.Should().BeEmpty();
    }
}
