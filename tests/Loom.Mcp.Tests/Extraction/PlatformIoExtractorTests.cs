using Loom.Mcp.Core.Analysis;
using Loom.Mcp.Core.Extraction;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;
using Loom.Mcp.Tests.Support;
using FluentAssertions;

namespace Loom.Mcp.Tests.Extraction;

public class PlatformIoExtractorTests
{
    private const string TankSensor = """
        [platformio]
        default_envs = ttgo-t-beam-0-7

        [common_env_data]
        build_flags = -I ../common -D DEBUG
        lib_deps =
            SPI
            LoRa\
        	ArduinoJson@6.16.1
        	electroniccats/CayenneLPP@~1.4.0

        [env:ttgo-t-beam-1-1]
        platform = espressif32
        board = ttgo-t-beam
        build_flags = ${common_env_data.build_flags}
        framework = arduino
        monitor_speed = 115200 # 19200
        lib_deps =
            ${common_env_data.lib_deps}

        [env:ttgo-t-beam-0-7]
        platform = espressif32
        board = ttgo-t-beam
        build_flags = ${common_env_data.build_flags}
        framework = arduino
        lib_deps =
            ${common_env_data.lib_deps}
        """;

    private const string CubeCell = """
        [env:cubecell_board]
        platform = heltec-cubecell
        board = cubecell_board
        board_build.arduino.lorawan.region = EU868
        framework = arduino ; comment
        lib_deps = ${common_env_data.lib_deps}, adafruit/DHT sensor library@^1.4.4
        [common_env_data]
        lib_deps =
        """;

    private static RepoFacts Run(Dictionary<string, string> files)
    {
        var facts = new RepoFacts { Name = "farm" };
        new PlatformIoExtractor().Extract(new FakeRepoFiles(files), facts);
        return facts;
    }

    [Fact]
    public void Each_project_becomes_a_firmware_unit_named_after_its_folder()
    {
        var facts = Run(new()
        {
            ["src/sensors/TankSensor/platformio.ini"] = TankSensor,
            ["src/sensors/TempSensor/platformio.ini"] = CubeCell,
        });

        facts.Units.Select(u => (u.Name, u.Platform, u.Workload, u.Root)).Should().Equal(
            ("TankSensor", "firmware", "ttgo-t-beam", "src/sensors/TankSensor"),
            ("TempSensor", "firmware", "cubecell_board", "src/sensors/TempSensor"));
        facts.Hosting.Should().Contain(new HostingFact("firmware", "src/sensors/TankSensor/platformio.ini")).And.HaveCount(2);
    }

    [Fact]
    public void Board_framework_region_and_libraries_are_described_with_interpolation_resolved()
    {
        var facts = Run(new() { ["TempSensor/platformio.ini"] = CubeCell });

        facts.Meta.Should().ContainSingle().Which.Should().Be(new RepoMetaFact(
            "firmware",
            "TempSensor: board cubecell_board (heltec-cubecell, arduino), LoRaWAN EU868; libraries: adafruit/DHT sensor library@^1.4.4",
            "TempSensor/platformio.ini"));
    }

    [Fact]
    public void Libraries_shared_by_several_envs_are_listed_once()
    {
        var facts = Run(new() { ["TankSensor/platformio.ini"] = TankSensor });

        facts.Meta.Should().ContainSingle().Which.Value.Should().Be(
            "TankSensor: board ttgo-t-beam (espressif32, arduino); libraries: SPI, LoRa, ArduinoJson@6.16.1, electroniccats/CayenneLPP@~1.4.0");
    }

    [Fact]
    public void Settings_come_from_the_base_env_and_from_extends()
    {
        var facts = Run(new()
        {
            ["node/platformio.ini"] = """
                [env]
                framework = arduino
                [base]
                platform = atmelavr
                [env:tiny]
                extends = base
                board = attiny85
                """,
        });

        facts.Meta.Should().ContainSingle().Which.Value.Should().Be("node: board attiny85 (atmelavr, arduino)");
    }

    [Fact]
    public void Folders_with_the_same_name_are_told_apart_by_their_parent()
    {
        var facts = Run(new()
        {
            ["soil/header/platformio.ini"] = CubeCell,
            ["tank/header/platformio.ini"] = CubeCell,
        });

        facts.Units.Select(u => u.Name).Should().Equal("soil/header", "tank/header");
    }

    [Fact]
    public void A_shared_include_folder_in_the_repo_belongs_to_the_projects_that_use_it()
    {
        var facts = Run(new()
        {
            ["src/TankSensor/platformio.ini"] = TankSensor,
            ["src/common/vesoil.h"] = "enum X {};",
        });

        UnitAttribution.UnitsFor(facts.Units, "src/common/vesoil.h").Should().ContainSingle().Which.Name.Should().Be("TankSensor");
    }

    [Theory]
    [InlineData(".pio/libdeps/cubecell_board/Lib/platformio.ini")]
    [InlineData("lib/Lib/examples/basic/platformio.ini")]
    public void Downloaded_libraries_and_examples_are_not_projects(string path)
    {
        Run(new() { [path] = CubeCell }).Units.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("[platformio]\ndefault_envs = x")]
    [InlineData("not an ini file\n[env:x\n= =")]
    [InlineData("[env:loop]\nboard = ${env:loop.board}\nextends = env:loop")]
    public void Odd_input_does_not_throw(string ini)
    {
        var act = () => Run(new() { ["a/platformio.ini"] = ini });

        act.Should().NotThrow();
    }

    [Fact]
    public void Build_flag_values_are_never_recorded()
    {
        var facts = Run(new() { ["hub/platformio.ini"] = "[env:x]\nboard = b\nbuild_flags = -D ENV_WIFI_PASSWORD=hunter2" });

        facts.Meta.Should().OnlyContain(m => !m.Value.Contains("hunter2", StringComparison.Ordinal));
    }

    [Fact]
    public void Sign_in_details_in_a_library_address_are_never_recorded()
    {
        var facts = Run(new()
        {
            ["hub/platformio.ini"] = """
                [secrets]
                token = SECRET123
                [env:x]
                board = b
                lib_deps =
                    https://${secrets.token}@github.com/acme/a.git
                    git+https://bob:hunter2@github.com/acme/b.git#v1
                    https://github.com/acme/c.git?access_token=abc123
                """,
        });

        facts.Meta.Should().ContainSingle().Which.Value.Should().Be(
            "hub: board b; libraries: https://github.com/acme/a.git, git+https://github.com/acme/b.git#v1, https://github.com/acme/c.git");
    }

    [Fact]
    public void Build_flags_cannot_be_pulled_into_a_recorded_setting()
    {
        var facts = Run(new() { ["hub/platformio.ini"] = "[env:x]\nboard = ${env:x.build_flags}\nbuild_flags = -D KEY=hunter2" });

        facts.Meta.Should().OnlyContain(m => !m.Value.Contains("hunter2", StringComparison.Ordinal));
        facts.Units.Should().OnlyContain(u => !u.Workload.Contains("hunter2", StringComparison.Ordinal));
    }

    [Fact]
    public void A_value_that_repeats_itself_does_not_grow_without_end()
    {
        var repeated = string.Concat(Enumerable.Repeat("${env:x.board}", 60));

        var facts = Run(new() { ["hub/platformio.ini"] = $"[env:x]\nboard = {repeated}" });

        facts.Units.Should().ContainSingle().Which.Workload.Length.Should().BeLessThan(100_000);
    }

    [Fact]
    public void A_folder_that_already_has_a_unit_keeps_it_and_is_still_marked_as_firmware()
    {
        var facts = new RepoFacts { Name = "farm" };
        facts.Units.Add(new DeploymentUnitFact("sim", "container", "container", "sim", "sim/Dockerfile", ["sim"]));

        new PlatformIoExtractor().Extract(new FakeRepoFiles(new Dictionary<string, string> { ["sim/platformio.ini"] = CubeCell }), facts);

        facts.Units.Should().ContainSingle().Which.Platform.Should().Be("container");
        facts.Hosting.Should().ContainSingle().Which.Kind.Should().Be("firmware");
        facts.Meta.Should().ContainSingle();
    }

    [Fact]
    public void The_pio_folder_is_ignored_everywhere() => RepoPathFilter.IsIgnored(".pio/libdeps/x/a.cpp").Should().BeTrue();
}
