using System.IO.Compression;
using Loom.Mcp.Host.Sources;
using FluentAssertions;

namespace Loom.Mcp.Tests.Sources;

public class ZipRootStrippingTests
{
    private static ZipArchive Archive(params string[] names)
    {
        var stream = new MemoryStream();
        using (var writer = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                using var entry = new StreamWriter(writer.CreateEntry(name).Open());
                entry.Write("x");
            }
        }

        stream.Position = 0;
        return new ZipArchive(stream, ZipArchiveMode.Read);
    }

    [Fact]
    public void A_single_wrapping_folder_is_dropped_only_when_asked()
    {
        new ZipRepoFiles(Archive("o-r-1/a.txt", "o-r-1/b/c.txt"), stripSingleRoot: true).Paths.Should().BeEquivalentTo(["a.txt", "b/c.txt"]);
        new ZipRepoFiles(Archive("o-r-1/a.txt")).Paths.Should().BeEquivalentTo(["o-r-1/a.txt"]);
    }

    [Fact]
    public void Several_top_level_folders_are_left_alone()
    {
        new ZipRepoFiles(Archive("src/a.txt", "docs/b.txt"), stripSingleRoot: true).Paths.Should().BeEquivalentTo(["src/a.txt", "docs/b.txt"]);
    }
}
