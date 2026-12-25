using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class ApiEndpointExtractorTests
{
    private static RepoFacts Run(string path, string code)
    {
        var facts = new RepoFacts { Name = "goals-api" };
        new ApiEndpointExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { [path] = code }), facts);
        return facts;
    }

    [Fact]
    public void Combines_class_route_with_action_routes_and_expands_controller_token()
    {
        var facts = Run("Goals.Api/Controllers/GoalsController.cs", """
            [ApiController]
            [Route("api/[controller]")]
            public class GoalsController : ControllerBase
            {
                [HttpGet("{goalId}")]
                public Task<IActionResult> Get(int goalId) => null;

                [HttpPost]
                public Task<IActionResult> Create() => null;

                [HttpPost("delete")]
                public Task<IActionResult> Delete() => null;
            }
            """);

        facts.Endpoints.Select(e => $"{e.Method} {e.Route} {e.Visibility}").Should().BeEquivalentTo(
            "GET /api/goals/{goalId} external",
            "POST /api/goals external",
            "POST /api/goals/delete external");
    }

    [Fact]
    public void Marks_routes_with_internal_in_them_as_internal()
    {
        var facts = Run("Api/Controllers/SyncController.cs", """
            [Route("internal/sync")]
            public class SyncController : ControllerBase
            {
                [HttpPut("run")]
                public Task<IActionResult> Run() => null;
            }
            """);

        facts.Endpoints.Should().ContainSingle(e => e.Route == "/internal/sync/run" && e.Visibility == "internal");
    }

    [Fact]
    public void Finds_minimal_api_and_function_http_triggers()
    {
        var facts = Run("Host/Program.cs", """
            app.MapGet("/health", () => Results.Ok());
            [Function("Hook")]
            public Task Hook([HttpTrigger(AuthorizationLevel.Function, "get", "post", Route = "hooks/in")] HttpRequest req) => null;
            """);

        facts.Endpoints.Select(e => $"{e.Method} {e.Route}").Should().BeEquivalentTo("GET /health", "GET /hooks/in", "POST /hooks/in");
    }

    [Fact]
    public void Ignores_test_projects()
    {
        var facts = Run("Goals.Api.IntegrationTests/GoalsController.cs", "[Route(\"x\")] class GoalsController { [HttpGet] void A() {} }");

        facts.Endpoints.Should().BeEmpty();
    }

    [Fact]
    public void Reads_a_route_on_the_action_the_action_token_and_an_absolute_route_with_line_numbers()
    {
        var facts = new RepoFacts { Name = "x" };
        new ApiEndpointExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string>
        {
            ["Api/GoalsController.cs"] = """
                [Route("api/[controller]")]
                public class GoalsController : ControllerBase
                {
                    [HttpGet]
                    [Route("latest")]
                    public IActionResult Latest() => Ok();

                    [HttpPost("[action]")]
                    public async Task<IActionResult> Import() => Ok();

                    [HttpGet("~/health/goals")]
                    public IActionResult Health() => Ok();
                }
                """,
        }), facts);

        facts.Endpoints.Select(e => (e.Method, e.Route, e.Line)).Should().Equal(
            ("GET", "/api/goals/latest", 4), ("POST", "/api/goals/Import", 8), ("GET", "/health/goals", 11));
    }

    [Fact]
    public void Skips_commented_endpoints_keeps_each_route_with_its_own_action_and_drops_the_async_suffix()
    {
        var facts = Run("Api/AController.cs", """
            [Route("api/a")]
            public class AController : ControllerBase
            {
                // [HttpGet("old")]
                [HttpGet]
                public async Task<(int, int)> One() => default;

                [HttpPost]
                [Route("two")]
                public IActionResult Two() => Ok();

                [HttpGet("[action]")]
                [ProducesResponseType(typeof(int), 200)]
                public Task<IActionResult> ListAsync() => null;
            }
            """);

        facts.Endpoints.Select(e => $"{e.Method} {e.Route}").Should().Equal("GET /api/a", "POST /api/a/two", "GET /api/a/List");
    }
}
