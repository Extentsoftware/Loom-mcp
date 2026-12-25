using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class HttpClientCallExtractorTests
{
    private const string Setup = """
        public static class Setup
        {
            public static IServiceCollection AddSupplierClient(this IServiceCollection services, IConfiguration configuration)
            {
                var supplierConfiguration = new SupplierApiConfiguration();
                configuration.GetSection(nameof(SupplierApiConfiguration)).Bind(supplierConfiguration);

                services.AddHttpClient<ISupplierClient, SupplierClient>(client =>
                {
                    client.BaseAddress = new Uri(string.Format(supplierConfiguration.BaseUrl, "dev"));
                });
                return services;
            }

            public static IServiceCollection AddGoalsClient(this IServiceCollection services)
            {
                services.AddHttpClient<GoalsClient>((provider, client) =>
                    client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<GoalsApiOptions>>().Value.BaseUrl));
                return services;
            }
        }
        """;

    private static List<ClientCallFact> Run(string client, string setup = Setup)
    {
        var facts = new RepoFacts { Name = "seeder" };
        new HttpClientCallExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["Src/Client.cs"] = client, ["Src/Setup.cs"] = setup }), facts);
        return facts.ClientCalls;
    }

    private static string Client(string body, string name = "SupplierClient") => $$"""
        public class {{name}}
        {
            private const string Root = "api/internal";
            private readonly HttpClient _httpClient;

            public async Task Call(long id, CancellationToken ct)
            {
                {{body}}
            }
        }
        """;

    [Fact]
    public void Reads_a_formatted_path_held_in_a_local_with_its_section_and_line()
    {
        var calls = Run(Client("""
            var requestUri = string.Format(
                        CultureInfo.InvariantCulture,
                        "api/Internal/organisations/{0}/public-profile",
                        id);
                    using var response = await _httpClient.GetAsync(requestUri, ct);
            """));

        calls.Should().ContainSingle().Which.Should().Be(new ClientCallFact(
            "SupplierClient", "GET", "api/Internal/organisations/{}/public-profile", "SupplierApiConfiguration", "Src/Client.cs", 12));
    }

    [Theory]
    [InlineData("await _httpClient.GetAsync(\"api/goals\", ct);", "GET", "api/goals")]
    [InlineData("await _httpClient.GetFromJsonAsync<List<Goal>>($\"{Root}/goals/{id}?page=1\", ct);", "GET", "api/internal/goals/{}")]
    [InlineData("await _httpClient.PostAsJsonAsync(Root + \"/goals\", new Goal(), ct);", "POST", "api/internal/goals")]
    [InlineData("await _httpClient.DeleteAsync(new Uri($\"api/goals/{id}\", UriKind.Relative), ct);", "DELETE", "api/goals/{}")]
    [InlineData("var request = new HttpRequestMessage(HttpMethod.Put, $\"api/goals/{id}\");", "PUT", "api/goals/{}")]
    [InlineData("var uri = \"api/goals\"; uri += \"?all=true\"; await _httpClient.GetAsync(uri, ct);", "GET", "api/goals")]
    public void Reads_the_common_ways_of_writing_a_call(string code, string method, string route) =>
        Run(Client(code)).Should().ContainSingle().Which.Should().Match<ClientCallFact>(c => c.Method == method && c.Route == route && c.Problem == null);

    [Theory]
    [InlineData("await _httpClient.GetAsync(BuildPath(id), ct);")]
    [InlineData("await _httpClient.GetAsync($\"{_baseUrl}/goals\", ct);")]
    [InlineData("await _httpClient.GetAsync($\"api/goals{suffix}\", ct);")]
    [InlineData("var uri = \"api/goals\"; uri += \"/all\"; await _httpClient.GetAsync(uri, ct);")]
    [InlineData("await _httpClient.GetAsync(\"https://other.example.com/goals\", ct);")]
    public void Keeps_a_call_whose_path_it_cannot_read_and_says_why(string code) =>
        Run(Client(code)).Should().ContainSingle().Which.Should().Match<ClientCallFact>(c => c.Route == null && c.Problem != null);

    [Fact]
    public void Takes_the_section_from_an_options_type_and_only_from_its_own_registration()
    {
        Run(Client("await _httpClient.GetAsync(\"api/goals\", ct);", "GoalsClient"))
            .Should().ContainSingle().Which.ConfigSection.Should().Be("GoalsApiOptions");
    }

    [Fact]
    public void Ignores_commented_out_calls_and_other_objects_with_the_same_method_names() =>
        Run(Client("// await _httpClient.GetAsync(\"api/old\", ct);\n await _cache.GetAsync(\"key\");")).Should().BeEmpty();

    [Theory]
    [InlineData("await _httpClient.GetAsync(url, ct);")]
    [InlineData("await _httpClient.GetAsync(_options.Root, ct);")]
    [InlineData("await _httpClient.GetAsync(Elsewhere, ct);")]
    public void Never_borrows_a_constant_from_somewhere_else(string code) =>
        Run(Client(code) + "\npublic static class Other { public const string url = \"api/x\"; public const string Elsewhere = \"api/y\"; }")
            .Should().ContainSingle().Which.Route.Should().BeNull();

    [Fact]
    public void Reads_a_constant_named_through_its_type() =>
        Run(Client("await _httpClient.GetAsync(Paths.Goals, ct);") + "\npublic static class Paths { public const string Goals = \"api/goals\"; }")
            .Should().ContainSingle().Which.Route.Should().Be("api/goals");

    [Fact]
    public void Reads_only_the_configuration_the_registration_uses()
    {
        const string setup = """
            public static class Setup
            {
                public static void Add(IServiceCollection services, IConfiguration configuration)
                {
                    var other = configuration.GetSection("Elsewhere").Get<Options>();
                    services.AddHttpClient<SupplierClient>(c => c.BaseAddress = new Uri(configuration.GetSection("Services").GetSection("Vendor")["Url"]));
                }
            }
            """;

        Run(Client("await _httpClient.GetAsync(\"api/goals\", ct);"), setup).Should().ContainSingle().Which.ConfigSection.Should().Be("Services:Vendor");
    }

    [Fact]
    public void Gives_no_section_when_one_name_is_registered_two_ways_or_the_factory_made_the_client()
    {
        const string setup = """
            services.AddHttpClient<SupplierClient>(c => Configure(c, configuration["Billing:Url"]));
            services.AddHttpClient<SupplierClient>(c => Configure(c, configuration["Vendor:Url"]));
            """;

        Run(Client("await _httpClient.GetAsync(\"api/goals\", ct);"), setup)
            .Should().ContainSingle().Which.Should().Match<ClientCallFact>(c => c.ConfigSection == null && c.Problem != null);
        Run(Client("var other = _factory.CreateClient(\"vendor\"); await other.GetAsync(\"api/goals\", ct);"))
            .Should().ContainSingle().Which.ConfigSection.Should().BeNull();
    }

    [Fact]
    public void A_nested_class_or_a_generic_constraint_does_not_hide_calls()
    {
        const string client = """
            public class SupplierClient<T> where T : class where U : new()
            {
                private readonly HttpClient _httpClient;
                private sealed class Dto { }
                public Task Call() => _httpClient.GetAsync("api/goals");
            }
            """;

        Run(client).Should().ContainSingle().Which.Route.Should().Be("api/goals");
    }
}
