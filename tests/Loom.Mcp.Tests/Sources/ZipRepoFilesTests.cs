using System.IO.Compression;
using Loom.Mcp.Host.Sources;
using FluentAssertions;

namespace Loom.Mcp.Tests.Sources;

public class ZipRepoFilesTests
{
    [Fact]
    public void Paths_that_differ_only_by_case_do_not_break_the_reader()
    {
        using var stream = new MemoryStream();
        using (var writer = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(writer, "Data/Standing.json", "first");
            Add(writer, "data/standing.json", "second");
            Add(writer, "bin/ignored.txt", "x");
        }

        stream.Position = 0;
        var files = new ZipRepoFiles(new ZipArchive(stream, ZipArchiveMode.Read));

        files.Paths.Should().ContainSingle().Which.Should().Be("Data/Standing.json");
        files.ReadText("Data/Standing.json").Should().Be("first");
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(content);
    }
}
