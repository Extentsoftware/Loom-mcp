using FluentAssertions;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;

namespace Loom.Mcp.Tests.Extraction;

public sealed class NpmAndPythonPackageExtractorTests
{
    private static List<PackageFact> Run(IFactExtractor extractor, Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "acme-web" };
        extractor.Extract(new FakeRepoFiles(files), facts);
        return facts.Packages;
    }

    [Fact]
    public void A_react_app_uses_its_dependencies_and_publishes_nothing()
    {
        var packages = Run(new NpmPackageExtractor(), new()
        {
            ["package.json"] = """{ "name": "web", "private": true, "dependencies": { "react": "^18.2.0", "@acme/ui": "workspace:*" }, "devDependencies": { "vite": "5.0.1", }, }""",
            ["node_modules/react/package.json"] = """{ "name": "react", "dependencies": { "loose-envify": "1.0.0" } }""",
        });

        packages.Select(p => (p.Direction, p.Name, p.Version, p.Ecosystem)).Should().BeEquivalentTo(
        [
            ("uses", "react", "^18.2.0", "npm"),
            ("uses", "@acme/ui", (string?)null, "npm"),
            ("uses", "vite", "5.0.1", "npm"),
        ]);
    }

    [Fact]
    public void A_package_with_publish_config_is_published()
    {
        var packages = Run(new NpmPackageExtractor(), new() { ["package.json"] = """{ "name": "@acme/ui", "publishConfig": { "registry": "https://pkgs.acme.test" } }""" });

        packages.Should().ContainSingle().Which.Direction.Should().Be("publishes");
    }

    [Fact]
    public void Requirements_lines_are_read_and_options_and_links_are_not()
    {
        var packages = Run(new PythonPackageExtractor(), new()
        {
            ["requirements.txt"] = "# web\n-r base.txt\nDjango==4.2.1  # pinned\nuvicorn[standard]>=0.29,<1\nazure_identity ; python_version >= '3.9'\nhttps://acme.test/x.whl\n",
        });

        packages.Select(p => (p.Name, p.Version)).Should().Equal(("django", "4.2.1"), ("uvicorn", ">=0.29,<1"), ("azure-identity", (string?)null));
    }

    [Fact]
    public void A_pyproject_is_read_in_both_the_standard_and_poetry_forms()
    {
        var packages = Run(new PythonPackageExtractor(), new()
        {
            ["pyproject.toml"] = "[project]\nname = \"acme-tool\"\ndependencies = [\n  \"httpx>=0.27\",\n  \"rich[jupyter]~=13.0\",\n]\n\n[tool.poetry.dependencies]\npython = \"^3.11\"\npydantic = { version = \"^2.5\", extras = [\"email\"] }\n",
        });

        packages.Select(p => (p.Direction, p.Name, p.Version)).Should().Equal(("uses", "httpx", ">=0.27"), ("uses", "rich", "~=13.0"), ("uses", "pydantic", "^2.5"));
    }
}
