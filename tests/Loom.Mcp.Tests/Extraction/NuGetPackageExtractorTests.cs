using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class NuGetPackageExtractorTests
{
    private const string Library = "<Project Sdk=\"Microsoft.NET.Sdk\"/>";

    private static List<PackageFact> Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "acme-shared" };
        new NuGetPackageExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts.Packages;
    }

    [Theory]
    [InlineData("<PackageId>Acme.Core</PackageId>", "Acme.Core")]
    [InlineData("<IsPackable>true</IsPackable>", "Core")]
    [InlineData("<GeneratePackageOnBuild>True</GeneratePackageOnBuild><AssemblyName>Acme.Kit</AssemblyName>", "Acme.Kit")]
    [InlineData("<PackageId>Acme.$(MSBuildProjectName)</PackageId>", "Acme.Core")]
    public void A_project_that_declares_a_package_publishes_it(string property, string expected)
    {
        var packages = Run(new() { ["src/Core/Core.csproj"] = $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>{property}</PropertyGroup></Project>" });

        packages.Should().ContainSingle().Which.Should().Be(new PackageFact("publishes", expected, null, "src/Core/Core.csproj"));
    }

    [Fact]
    public void A_nuspec_publishes_its_id()
    {
        var packages = Run(new() { ["Legacy/Legacy.nuspec"] = "<package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata><id>Acme.Legacy</id></metadata></package>" });

        packages.Should().ContainSingle().Which.Name.Should().Be("Acme.Legacy");
    }

    [Fact]
    public void A_library_is_only_a_probable_package_when_a_pipeline_packs()
    {
        var files = new Dictionary<string, string>
        {
            ["Acme.Core/Acme.Core.csproj"] = Library,
            ["Acme.Api/Acme.Api.csproj"] = "<Project Sdk=\"Microsoft.NET.Sdk.Web\"/>",
            ["Acme.Tool/Acme.Tool.csproj"] = "<Project><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup></Project>",
            ["Acme.Internal/Acme.Internal.csproj"] = "<Project><PropertyGroup><IsPackable>false</IsPackable></PropertyGroup></Project>",
        };

        Run(files).Should().BeEmpty();

        files["azure-pipelines.yml"] = "- task: DotNetCoreCLI@2\n  inputs:\n    command: 'pack'\n";
        Run(files).Should().ContainSingle().Which.Should().Be(new PackageFact("probably publishes", "Acme.Core", null, "Acme.Core/Acme.Core.csproj"));
    }

    [Fact]
    public void Packing_declared_in_a_directory_build_props_applies_to_the_projects_below()
    {
        var packages = Run(new()
        {
            ["libs/Directory.Build.props"] = "<Project><PropertyGroup><GeneratePackageOnBuild>true</GeneratePackageOnBuild></PropertyGroup></Project>",
            ["libs/Acme.Bus/Acme.Bus.csproj"] = Library,
            ["app/App.csproj"] = Library,
        });

        packages.Should().ContainSingle().Which.Name.Should().Be("Acme.Bus");
    }

    [Fact]
    public void Referenced_packages_are_uses_with_central_versions_resolved()
    {
        var packages = Run(new()
        {
            ["Directory.Packages.props"] = "<Project><ItemGroup><PackageVersion Include=\"Acme.Core\" Version=\"2.1.0\"/></ItemGroup></Project>",
            ["Api/Api.csproj"] = "<Project><ItemGroup><PackageReference Include=\"Acme.Core\"/><PackageReference Include=\"Dapper\" Version=\"2.0\"/></ItemGroup></Project>",
            ["Old/packages.config"] = "<packages><package id=\"Acme.Legacy\" version=\"1.0.0\"/></packages>",
        });

        packages.Select(p => (p.Direction, p.Name, p.Version)).Should().BeEquivalentTo(new[]
        {
            ("uses", "Acme.Core", (string?)"2.1.0"),
            ("uses", "Dapper", "2.0"),
            ("uses", "Acme.Legacy", "1.0.0"),
        });
    }

    [Fact]
    public void Test_projects_and_broken_files_are_ignored()
    {
        var packages = Run(new()
        {
            ["Api.Tests/Api.Tests.csproj"] = "<Project><ItemGroup><PackageReference Include=\"xunit\" Version=\"3\"/></ItemGroup></Project>",
            ["Broken/Broken.csproj"] = "<Project><ItemGroup>",
        });

        packages.Should().BeEmpty();
    }
}
