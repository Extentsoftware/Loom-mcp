using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Loom.Mcp.Core.Model;
using Loom.Mcp.Core.Sources;

namespace Loom.Mcp.Core.Extraction;

/// <summary>
/// Finds embedded firmware. Each <c>platformio.ini</c> is a project that is flashed to a board, so it becomes a deployment
/// unit whose platform is "firmware" and whose workload is its board. Build flags are read only for include folders:
/// their values can hold secrets and are never recorded, and URLs lose any sign-in details. Runs after <see cref="DeploymentUnitExtractor"/>.
/// </summary>
public sealed partial class PlatformIoExtractor : IDiscoveryPlugin
{
    private const string Firmware = "firmware";
    private const string BuildFlags = "build_flags";
    private const int ExpansionLimit = 4096;

    private static readonly ExtractorInfo Description = new(
        "platformio",
        "PlatformIO firmware",
        "Reads platformio.ini files so each embedded project is listed with its board, framework and libraries.",
        []);

    public ExtractorInfo Info => Description;

    public void Extract(IRepoFiles files, RepoFacts facts)
    {
        var projects = files.Paths
            .Where(p => RepoPathFilter.FileName(p).Equals("platformio.ini", StringComparison.OrdinalIgnoreCase))
            .Where(p => !RepoPathFilter.IsIgnored(p) && !RepoPathFilter.IsTestPath(p) && !IsExample(p))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(p => (Path: p, Root: Dir(p), Sections: Parse(files.ReadText(p) ?? string.Empty)))
            .Where(p => p.Sections.Keys.Any(IsEnv))
            .ToList();

        var taken = facts.Units.Select(u => u.Root).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sharedNames = projects.Select(p => FolderName(p.Root))
            .Concat(facts.Units.Select(u => u.Name))
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, root, sections) in projects)
        {
            var name = UnitName(root, facts.Name, sharedNames);
            var envs = sections.Keys.Where(IsEnv).Select(s => Settings(sections, s)).ToList();
            var boards = Distinct(envs.Select(e => Value(sections, e, "board")));

            facts.Hosting.Add(new HostingFact(Firmware, path));
            // A folder that already deploys something (a Dockerfile to build with, say) keeps that unit but still builds firmware.
            if (!taken.Contains(root))
            {
                facts.Units.Add(new DeploymentUnitFact(name, Firmware, boards.Count > 0 ? string.Join(", ", boards) : "unknown board", root, path, SourceRoots(files, root, sections, envs)));
            }

            facts.Meta.Add(new RepoMetaFact(Firmware, Describe(name, sections, envs, boards), path));
        }
    }

    // The folder name, with its parent when two units would share it; a project at the repo root takes the repo's name.
    private static string UnitName(string root, string repoName, HashSet<string> sharedNames)
    {
        if (root.Length == 0)
        {
            return repoName;
        }

        var folder = FolderName(root);
        return sharedNames.Contains(folder) ? $"{FolderName(Dir(root))}/{folder}".TrimStart('/') : folder;
    }

    private static string Describe(string name, Ini sections, List<Dictionary<string, string>> envs, List<string> boards)
    {
        var toolchain = Distinct(envs.SelectMany(e => new[] { Value(sections, e, "platform"), Value(sections, e, "framework") }));
        var regions = Distinct(envs.Select(e => Value(sections, e, "board_build.arduino.lorawan.region")));
        var libraries = Distinct(envs.SelectMany(e => Items(Value(sections, e, "lib_deps"))));

        var text = $"{name}: board {(boards.Count > 0 ? string.Join(", ", boards) : "not named")}";
        if (toolchain.Count > 0)
        {
            text += $" ({string.Join(", ", toolchain)})";
        }

        if (regions.Count > 0)
        {
            text += $", LoRaWAN {string.Join(", ", regions)}";
        }

        return libraries.Count > 0 ? $"{text}; libraries: {string.Join(", ", libraries)}" : text;
    }

    // The project folder, plus any folder of the repo it adds to the include path: that is where shared headers live.
    private static List<string> SourceRoots(IRepoFiles files, string root, Ini sections, List<Dictionary<string, string>> envs)
    {
        var folders = envs
            .SelectMany(e => IncludeRegex().Matches(Value(sections, e, "build_flags")).Select(m => m.Groups[1].Value)
                .Concat(Items(Value(sections, e, "lib_extra_dirs"))))
            .Select(relative => Resolve(root, relative))
            .OfType<string>()
            .Where(folder => folder.Length > 0 && files.Paths.Any(p => p.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)));
        return [.. new[] { root }.Concat(folders).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static Ini Parse(string text)
    {
        var sections = new Ini(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? section = null;
        string? key = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = CommentRegex().Replace(raw.TrimEnd(), string.Empty);
            if (line.Trim().Length == 0)
            {
                continue;
            }

            if (SectionRegex().Match(line) is { Success: true } header)
            {
                var name = header.Groups[1].Value.Trim();
                if (!sections.TryGetValue(name, out section))
                {
                    sections[name] = section = new(StringComparer.OrdinalIgnoreCase);
                }

                key = null;
            }
            else if (section is not null && char.IsWhiteSpace(line[0]) && key is not null)
            {
                section[key] += "\n" + line.Trim();
            }
            else if (section is not null && line.IndexOf('=', StringComparison.Ordinal) is var equals and > 0)
            {
                key = line[..equals].Trim();
                section[key] = line[(equals + 1)..].Trim();
            }
        }

        return sections;
    }

    // [env] applies to every env, then whatever it extends, then the env itself.
    private static Dictionary<string, string> Settings(Ini sections, string env)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Apply(sections, "env", result, []);
        Apply(sections, env, result, []);
        return result;
    }

    private static void Apply(Ini sections, string name, Dictionary<string, string> result, HashSet<string> seen)
    {
        if (!seen.Add(name) || !sections.TryGetValue(name, out var section))
        {
            return;
        }

        if (section.TryGetValue("extends", out var parents))
        {
            foreach (var parent in Items(parents))
            {
                Apply(sections, parent, result, seen);
            }
        }

        foreach (var (key, value) in section)
        {
            result[key] = value;
        }
    }

    private static string Value(Ini sections, Dictionary<string, string> env, string key)
    {
        if (!env.TryGetValue(key, out var value))
        {
            return string.Empty;
        }

        var expanded = Expand(sections, value, key.Equals(BuildFlags, StringComparison.OrdinalIgnoreCase), 0, new StrongBox<int>(ExpansionLimit));
        return UrlQueryRegex().Replace(UrlUserRegex().Replace(expanded, "$1"), "$1");
    }

    // Replaces ${section.key}. ${sysenv.X} and anything else unknown stays as written; the depth limit stops cycles and
    // the budget stops a value that repeats itself from growing without end. Only build_flags may pull in build_flags.
    private static string Expand(Ini sections, string value, bool flags, int depth, StrongBox<int> budget) =>
        depth >= 5 ? value : ReferenceRegex().Replace(value, m =>
        {
            if ((!flags && m.Groups[2].Value.Equals(BuildFlags, StringComparison.OrdinalIgnoreCase))
                || !sections.TryGetValue(m.Groups[1].Value, out var section)
                || !section.TryGetValue(m.Groups[2].Value, out var target)
                || target.Length > budget.Value)
            {
                return m.Value;
            }

            budget.Value -= target.Length;
            return Expand(sections, target, flags, depth + 1, budget);
        });

    private static IEnumerable<string> Items(string value) =>
        value.Split(['\n', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.TrimEnd('\\').Trim())
            .Where(v => v.Length > 0 && !v.StartsWith("${", StringComparison.Ordinal));

    private static List<string> Distinct(IEnumerable<string> values) =>
        [.. values.Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static bool IsEnv(string section) => section.StartsWith("env:", StringComparison.OrdinalIgnoreCase);

    private static bool IsExample(string path) =>
        path.Split('/').Any(s => s.Equals("examples", StringComparison.OrdinalIgnoreCase) || s.Equals("samples", StringComparison.OrdinalIgnoreCase));

    private static string? Resolve(string directory, string relative)
    {
        var segments = new List<string>(directory.Length == 0 ? [] : directory.Split('/'));
        foreach (var part in relative.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
            }
            else if (part != ".")
            {
                segments.Add(part);
            }
        }

        return string.Join('/', segments);
    }

    private static string Dir(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    private static string FolderName(string root) => root[(root.LastIndexOf('/') + 1)..];

    private sealed class Ini(StringComparer comparer) : Dictionary<string, Dictionary<string, string>>(comparer);

    [GeneratedRegex(@"(^|\s+)[;#].*$")]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"^\[([^\]]+)\]\s*$")]
    private static partial Regex SectionRegex();

    [GeneratedRegex(@"\$\{([^}]+)\.([^}.]+)\}")]
    private static partial Regex ReferenceRegex();

    // https://token@host/repo and ?access_token=... in a library or platform address.
    [GeneratedRegex(@"([A-Za-z][A-Za-z0-9+.-]*://)[^/\s,]*@")]
    private static partial Regex UrlUserRegex();

    [GeneratedRegex(@"(://[^\s,?#]+)\?[^\s,#]*")]
    private static partial Regex UrlQueryRegex();

    [GeneratedRegex(@"(?:^|\s)-I\s*([^\s""']+)")]
    private static partial Regex IncludeRegex();
}
