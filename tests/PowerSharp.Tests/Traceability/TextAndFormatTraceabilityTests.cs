// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Tests.Traceability;

/// <summary>
/// Requirement traceability of chapters 04, 06, 11 and 21 (T11.23.05): a requirement row whose tasks are all <c>done</c> is cited by a
/// <c>[Requirement]</c> attribute of a test, or, when a benchmark verifies it, named by a benchmark. Rows that are verified by hand only (<c>M</c>) are exempt.
/// The rows that no other test covered are checked here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPTX-001")]
[Requirement("TR-CORE-001")]
[Requirement("TR-PKG-001")]
[Requirement("TR-TXT-001")]
public sealed partial class TextAndFormatTraceabilityTests
{
    private static readonly string[] s_chapters = ["04", "06", "11", "21"];

    [GeneratedRegex(@"^\| (?<id>[A-Z]+-[A-Z0-9]+-\d{3}) \|(?<rest>.*)\|\s*$")]
    private static partial Regex Row();

    [GeneratedRegex(@"(?<area>[A-Z]+-[A-Z0-9]+)-(?<from>\d{3})(\.\.(?:[A-Z]+-[A-Z0-9]+-)?(?<to>\d{3}))?")]
    private static partial Regex Ids();

    [GeneratedRegex("Requirement\\(\"(?<id>[^\"]+)\"")]
    private static partial Regex Citation();

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void EveryRequirementRowWhoseTasksAreDone_IsCited()
    {
        string root = CorpusApi.Default.RepositoryRoot;
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string chapter in s_chapters)
        {
            foreach (string line in File.ReadLines(Directory.GetFiles(Path.Combine(root, "docs", "spec"), chapter + "-*.md").Single()))
            {
                Match row = Row().Match(line);
                if (row.Success)
                {
                    rows[row.Groups["id"].Value] = row.Groups["rest"].Value.Split('|')[^1].Trim();
                }
            }
        }

        var cited = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Sources(root, "tests").Concat(Sources(root, "fuzz")))
        {
            cited.UnionWith(Citation().Matches(File.ReadAllText(file)).Select(static match => match.Groups["id"].Value));
        }

        foreach (string file in Sources(root, "benchmarks"))
        {
            cited.UnionWith(Ids().Matches(File.ReadAllText(file)).SelectMany(Expand));
        }

        IEnumerable<string> backlog = Directory.GetFiles(Path.Combine(root, "docs", "backlog"), "E*.md").SelectMany(File.ReadLines);
        Assert.IsGreaterThan(500, rows.Count);
        Assert.AreEqual(string.Empty, string.Join(' ', Uncited(rows, backlog, cited)));
    }

    // The negative fixture: an uncited row of a done task is reported; a row of an open task, a manual row and a cited row are not.
    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void Uncited_ReportsOnlyTheRowsOfDoneTasksThatNoTestCites()
    {
        var rows = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FR-X-001"] = "U",
            ["FR-X-002"] = "U",
            ["FR-X-003"] = "U",
            ["FR-X-004"] = "M",
            ["FR-X-005"] = "U",
        };
        string[] backlog =
        [
            "#### T1", "- Status: done", "- Spec: FR-X-001..004",
            "#### T2", "- Status: todo", "- Spec: FR-X-003, FR-X-005",
        ];

        IReadOnlyList<string> uncited = Uncited(rows, backlog, new HashSet<string>(StringComparer.Ordinal) { "FR-X-002" });

        Assert.AreEqual("FR-X-001", string.Join(' ', uncited));
    }

    [TestMethod]
    [Requirement("IR-CORE-004")]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void InvariantFormat_IsHiddenFromTheDefaultEditorList()
    {
        Assert.AreEqual(EditorBrowsableState.Advanced, typeof(PowerSharp.Primitives.Values.InvariantFormat).GetCustomAttribute<EditorBrowsableAttribute>()?.State);
    }

    // The types of the list are ZIP and MCE types that do not carry the attribute yet, a gap reported with T11.23.05; a new one fails here.
    [TestMethod]
    [Requirement("IR-PKG-002")]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void ZipCfbMceAndXmlFactoryTypes_AreHiddenFromTheDefaultEditorList_ExceptTheKnownOnes()
    {
        string[] visible =
        [
            .. typeof(PowerSharp.Packaging.Zip.Zip64Mode).Assembly.GetExportedTypes()
                .Where(static type => Regex.IsMatch(type.Name, "Zip|Cfb|Mce|SafeXml", RegexOptions.CultureInvariant) && type.DeclaringType is null
                    && !typeof(Exception).IsAssignableFrom(type) && type.GetCustomAttribute<EditorBrowsableAttribute>()?.State != EditorBrowsableState.Advanced)
                .Select(static type => type.Name)
                .Order(StringComparer.Ordinal),
        ];

        Assert.AreEqual(
            "DeterministicZipWriter IMcePreservationSink MceOptions McePartContext MceScope MceWriter MceXmlReader Zip64Mode ZipPatcher ZipWriteMode ZipWriteOptions",
            string.Join(' ', visible));
    }

    [TestMethod]
    [Requirement("IR-TXT-004")]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void EffectiveValueRecords_HaveNoSetterAndNoModelNode()
    {
        Type[] types = [typeof(EffectiveRunProperties), typeof(EffectiveParagraphProperties), typeof(EffectiveTextBodyProperties), typeof(EffectiveBullet)];
        foreach (PropertyInfo property in types.SelectMany(static type => type.GetProperties()))
        {
            MethodInfo? setter = property.SetMethod;
            Assert.IsTrue(
                setter is null || !setter.IsPublic || setter.ReturnParameter.GetRequiredCustomModifiers().Any(static modifier => modifier.Name == "IsExternalInit"),
                property.DeclaringType!.Name + "." + property.Name + " can be set.");
            Assert.IsFalse(typeof(ModelNode).IsAssignableFrom(property.PropertyType), property.Name);
        }
    }

    [TestMethod]
    [Requirement("IR-TXT-006")]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void TextOptionTypes_AreSealedRecordsOfTheCoreAssembly()
    {
        Type[] types = [typeof(TextSearchOptions), typeof(PlainTextOptions), typeof(RunNormalizationOptions), typeof(TextOptions), typeof(MarkdownTextOptions)];
        foreach (Type type in types)
        {
            Assert.IsTrue(type.IsSealed && type.GetMethod("<Clone>$") is not null, type.Name + " is not a sealed record.");
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-343")]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void EveryCodeOfChapter04_IsRegisteredWithSeverityCategoryAndRemediation()
    {
        string root = CorpusApi.Default.RepositoryRoot;
        string chapter = File.ReadAllText(Directory.GetFiles(Path.Combine(root, "docs", "spec"), "04-*.md").Single());
        using var registry = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "eng", "diagnostics", "registry.json")));
        var codes = registry.RootElement.GetProperty("codes").EnumerateArray()
            .ToDictionary(static code => code.GetProperty("code").GetString()!, StringComparer.Ordinal);
        string[] owned = [.. Regex.Matches(chapter, @"(?m)^\| (PS04\d\d) \|", RegexOptions.CultureInvariant).Select(static match => match.Groups[1].Value).Distinct()];

        Assert.IsNotEmpty(owned);
        foreach (string code in owned)
        {
            foreach (string property in new[] { "severity", "category", "remediation" })
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(codes[code].GetProperty(property).GetString()), code + " " + property);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-051")]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void ASavedPackage_StartsWithTheContentTypesEntry()
    {
        using var presentation = Presentation.Create();
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        using var archive = new ZipArchive(output, ZipArchiveMode.Read);

        Assert.AreEqual("[Content_Types].xml", archive.Entries[0].FullName);
    }

    [TestMethod]
    [Requirement("NFR-TXT-008")]
    [Requirement("NFR-PPTX-006")]
    public void TheCoreAssembly_IsMarkedTrimmable()
    {
        Assert.Contains(
            static attribute => attribute is { Key: "IsTrimmable", Value: "True" },
            typeof(Presentation).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>());
    }

    private static IReadOnlyList<string> Uncited(Dictionary<string, string> rows, IEnumerable<string> backlog, HashSet<string> cited)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        var open = new HashSet<string>(StringComparer.Ordinal);
        string? status = null;
        bool task = false;
        foreach (string line in backlog)
        {
            if (line.StartsWith('#'))
            {
                task = line.StartsWith("#### T", StringComparison.Ordinal);
                status = null;
            }
            else if (task && line.StartsWith("- Status: ", StringComparison.Ordinal))
            {
                status = line["- Status: ".Length..];
            }
            else if (task && line.StartsWith("- Spec: ", StringComparison.Ordinal))
            {
                (status == "done" ? done : open).UnionWith(Ids().Matches(line).SelectMany(Expand));
            }
        }

        return [.. done.Where(id => !open.Contains(id) && !cited.Contains(id) && rows.TryGetValue(id, out string? verification) && verification != "M").Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<string> Expand(Match match)
    {
        int from = int.Parse(match.Groups["from"].Value, CultureInfo.InvariantCulture);
        int to = match.Groups["to"].Success ? int.Parse(match.Groups["to"].Value, CultureInfo.InvariantCulture) : from;
        for (int number = from; number <= to; number++)
        {
            yield return match.Groups["area"].Value + "-" + number.ToString("D3", CultureInfo.InvariantCulture);
        }
    }

    private static IEnumerable<string> Sources(string root, string folder)
    {
        string path = Path.Combine(root, folder);
        return Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories).Where(static file =>
                !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            : [];
    }
}
