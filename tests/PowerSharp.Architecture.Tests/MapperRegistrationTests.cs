// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Every mapper of <c>src/PowerSharp/Formats/Pptx</c> is in use (T21.22.03, FR-PPTX-021): the code of the loader, of the saver or of the registration tables <c>PageShapeReaders</c> and
/// <c>PageShapeWriters</c> leads to it, or the list below names the task that will register it. A mapper that is finished but connected to nothing would otherwise lose or freeze its part of a deck
/// without a failing test, because unread content is preserved as it is.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-021")]
public sealed partial class MapperRegistrationTests
{
    private const string Folder = "src/PowerSharp/Formats/Pptx";

    /// <summary>The files where the use of a mapper starts; the saver is T21.22.02 and counts once it exists.</summary>
    private static readonly string[] s_roots = ["PptxPresentationLoader.cs", "PptxPresentationSaver.cs", "PptxFormat.cs", "PageShapeReaders.cs", "PageShapeWriters.cs"];

    /// <summary>The mappers that nothing registers yet, each with the task that will.</summary>
    private static readonly Dictionary<string, string> s_pending = new(StringComparer.Ordinal)
    {
        ["ImagePartWriter"] = "T21.22.02",
        ["PptxWriter"] = "T21.22.02",
        ["PresentationPartWriter"] = "T21.22.02",
        ["RelationshipPartWriter"] = "T21.22.02",
        ["VbaPartWriter"] = "T21.22.02",
        ["PicLocksReader"] = "T16.15.01",
    };

    [GeneratedRegex(@"^(?:public|internal) (?:(?:static|sealed|abstract|partial|readonly) )*(?:class|struct|record|record struct) (?<name>\w+)", RegexOptions.CultureInvariant | RegexOptions.Multiline, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TypeDeclaration();

    [GeneratedRegex(@"(?:Reader|Writer|Mapping|Mapper|Wiring|ReadersA|ReadersB)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex MapperName();

    [GeneratedRegex(@"\w+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Word();

    [GeneratedRegex(@"""(?:\\.|[^""\\\n])*""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex StringLiteral();

    [TestMethod]
    public void Mappers_AreRegisteredOrListedWithTheTaskThatWillRegisterThem()
    {
        Dictionary<string, HashSet<string>> words = ReadCode(out Dictionary<string, string> types);
        HashSet<string> used = FindUsedTypes(words, types);

        string[] mappers = [.. types.Keys.Where(static type => MapperName().IsMatch(type)).Order(StringComparer.Ordinal)];
        string[] unregistered = [.. mappers.Where(mapper => !used.Contains(mapper) && !s_pending.ContainsKey(mapper))];

        Assert.IsGreaterThan(50, mappers.Length, "The scan found too few mappers.");
        Assert.AreEqual(
            string.Empty,
            string.Join(", ", unregistered),
            "Register these mappers in PageShapeReaders and PageShapeWriters, or in the loader and saver, or list them here with the task that will.");
    }

    [TestMethod]
    public void PendingMappers_ExistAndTheirTasksAreOpen()
    {
        Dictionary<string, HashSet<string>> words = ReadCode(out Dictionary<string, string> types);
        HashSet<string> used = FindUsedTypes(words, types);
        string backlog = string.Concat(Directory.EnumerateFiles(Path.Combine(RepositoryReader.Root, "docs", "backlog"), "E*.md").Order(StringComparer.Ordinal).Select(File.ReadAllText)).Replace("\r\n", "\n", StringComparison.Ordinal);

        foreach ((string mapper, string task) in s_pending)
        {
            Assert.IsTrue(types.ContainsKey(mapper), mapper + " does not exist; remove it from the list.");
            int heading = backlog.IndexOf("\n#### " + task + " ", StringComparison.Ordinal);
            Assert.IsGreaterThanOrEqualTo(0, heading, task + " is not in the backlog.");
            int status = backlog.IndexOf("- Status: ", heading, StringComparison.Ordinal);
            bool done = backlog.AsSpan(status).StartsWith("- Status: done", StringComparison.Ordinal);
            Assert.IsTrue(!done || used.Contains(mapper), task + " is done, but nothing uses " + mapper + ".");
        }
    }

    // The words of the code of each file, without comments and strings, and the file of each type.
    private static Dictionary<string, HashSet<string>> ReadCode(out Dictionary<string, string> types)
    {
        string root = Path.Combine(RepositoryReader.Root, Folder);
        var words = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(root, file).Replace('\\', '/');
            string code = StringLiteral().Replace(string.Join('\n', File.ReadLines(file).Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))), "\"\"");
            words.Add(name, [.. Word().Matches(code).Select(static match => match.Value)]);
            foreach (Match match in TypeDeclaration().Matches(code))
            {
                _ = types.TryAdd(match.Groups["name"].Value, name);
            }
        }

        return words;
    }

    // The types that the code of a root names, and those that their files name, and so on; the file that declares a type does not count as a use of it.
    private static HashSet<string> FindUsedTypes(Dictionary<string, HashSet<string>> words, Dictionary<string, string> types)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var files = new HashSet<string>(s_roots.Where(words.ContainsKey), StringComparer.Ordinal);
        var queue = new Queue<string>(files);
        while (queue.TryDequeue(out string? file))
        {
            foreach ((string type, string declaredIn) in types)
            {
                if (!string.Equals(declaredIn, file, StringComparison.Ordinal) && words[file].Contains(type))
                {
                    _ = used.Add(type);
                    if (files.Add(declaredIn))
                    {
                        queue.Enqueue(declaredIn);
                    }
                }
            }
        }

        return used;
    }
}
