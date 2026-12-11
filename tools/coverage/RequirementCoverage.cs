using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.SpecTool;

namespace PowerSharp.Coverage;

/// <summary>A test that names a requirement.</summary>
/// <param name="Assembly">The test assembly.</param>
/// <param name="Name">The test, <c>Namespace.Type.Method</c>.</param>
internal sealed record TestRef(string Assembly, string Name);

/// <summary>A requirement row of the spec and the tests that name it.</summary>
/// <param name="Requirement">The row, parsed by the spec tool.</param>
/// <param name="Tests">The tests, sorted by assembly and name.</param>
internal sealed record RequirementEntry(Requirement Requirement, IReadOnlyList<TestRef> Tests);

/// <summary>A requirement ID that tests name but the spec does not define (usually a typo or a renumbered requirement).</summary>
/// <param name="Id">The ID.</param>
/// <param name="Tests">The tests that name it.</param>
internal sealed record UnknownRequirement(string Id, IReadOnlyList<TestRef> Tests);

/// <summary>The requirement coverage of a test run (FR-TST-443).</summary>
/// <param name="Entries">Every requirement row of the spec in document order.</param>
/// <param name="Unknown">IDs that tests name and the spec lacks, sorted.</param>
/// <param name="AssembliesScanned">The number of test assemblies read.</param>
/// <param name="TestsScanned">The number of test methods in them.</param>
/// <param name="TestsWithRequirements">The number of tests (or annotated methods) that name at least one requirement.</param>
internal sealed record RequirementCoverageReport(
    IReadOnlyList<RequirementEntry> Entries,
    IReadOnlyList<UnknownRequirement> Unknown,
    int AssembliesScanned,
    int TestsScanned,
    int TestsWithRequirements)
{
    /// <summary>Gets the number of requirements that have at least one test.</summary>
    public int Covered => Entries.Count(e => e.Tests.Count > 0);

    /// <summary>Gets the P0 requirements without tests.</summary>
    /// <param name="dueBy">When given, only requirements whose first milestone is this one or earlier (a requirement without a milestone counts).</param>
    /// <returns>The entries in document order.</returns>
    public IReadOnlyList<RequirementEntry> P0WithoutTests(int? dueBy = null)
    {
        return [.. Entries.Where(e => e.Requirement.Priority == "P0" && e.Tests.Count == 0 && IsDue(e.Requirement, dueBy))];
    }

    private static bool IsDue(Requirement requirement, int? dueBy)
    {
        return dueBy is null || Milestones.Start(requirement.Milestone) is not { } start || start <= dueBy;
    }
}

/// <summary>
/// The requirement coverage report (T36.11.03, FR-TST-443, FR-TST-012): each requirement ID of the spec with the tests that
/// carry <c>[Requirement]</c> for it, counts per chapter and priority, and the P0 requirements without tests for the nightly
/// report. The output is deterministic: it holds no time and no machine data, and the same assemblies and spec give identical files.
/// </summary>
internal static class RequirementCoverage
{
    /// <summary>The value of the <c>schema</c> property of the JSON report.</summary>
    public const string Schema = "powersharp-requirement-coverage/1";

    /// <summary>The default for <c>--max-listed</c>: P0 requirements listed in the Markdown report.</summary>
    public const int DefaultMaxListed = 500;

    private static readonly string[] s_priorities = ["P0", "P1", "P2", "P3"];

    /// <summary>Matches the scanned tests with the requirements of the spec.</summary>
    /// <param name="requirements">The well-formed requirement rows of the spec.</param>
    /// <param name="tests">The scanned tests of all assemblies.</param>
    /// <param name="assembliesScanned">The number of assemblies the tests come from.</param>
    /// <param name="testsScanned">The number of test methods in those assemblies.</param>
    /// <returns>The report.</returns>
    public static RequirementCoverageReport Build(IReadOnlyList<Requirement> requirements, IEnumerable<ScannedTest> tests, int assembliesScanned, int testsScanned)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(tests);
        Dictionary<string, SortedSet<TestRef>> byId = new(StringComparer.Ordinal);
        HashSet<TestRef> annotatedTests = [];
        foreach (ScannedTest test in tests)
        {
            TestRef reference = new(test.Assembly, test.Name);
            annotatedTests.Add(reference);

            foreach (string id in test.Ids)
            {
                if (!byId.TryGetValue(id, out SortedSet<TestRef>? set))
                {
                    set = new SortedSet<TestRef>(TestRefComparer.Instance);
                    byId.Add(id, set);
                }

                set.Add(reference);
            }
        }

        HashSet<string> defined = new(requirements.Select(r => r.Id), StringComparer.Ordinal);
        List<RequirementEntry> entries =
        [
            .. requirements.Select(r => new RequirementEntry(r, byId.TryGetValue(r.Id, out SortedSet<TestRef>? set) ? [.. set] : [])),
        ];
        List<UnknownRequirement> unknown =
        [
            .. byId.Where(pair => !defined.Contains(pair.Key))
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new UnknownRequirement(pair.Key, [.. pair.Value])),
        ];
        return new RequirementCoverageReport(entries, unknown, assembliesScanned, testsScanned, annotatedTests.Count);
    }

    /// <summary>Renders the Markdown report.</summary>
    /// <param name="report">The report.</param>
    /// <param name="title">The heading text.</param>
    /// <param name="dueBy">Milestone number that restricts the P0 gap list, or <see langword="null"/> for all.</param>
    /// <param name="maxListed">The most P0 requirements listed; the counts always cover all.</param>
    /// <param name="detail">Whether to list the tests of every requirement that has some.</param>
    /// <returns>The Markdown text.</returns>
    public static string RenderMarkdown(RequirementCoverageReport report, string title, int? dueBy, int maxListed, bool detail)
    {
        ArgumentNullException.ThrowIfNull(report);
        StringBuilder md = new();
        md.Append("## ").Append(title).Append("\n\n");
        md.Append(Number(report.Covered)).Append(" of ").Append(Number(report.Entries.Count)).Append(" requirements have tests (")
            .Append(Percent(report.Covered, report.Entries.Count)).Append("). ")
            .Append(Number(report.TestsWithRequirements)).Append(" of ").Append(Number(report.TestsScanned)).Append(" tests in ")
            .Append(Number(report.AssembliesScanned)).Append(report.AssembliesScanned == 1 ? " assembly name" : " assemblies name").Append(" a requirement.\n\n");

        md.Append("### Per chapter\n\n");
        md.Append("Requirements with tests / requirements, by priority.\n\n");
        md.Append("| Chapter | P0 | P1 | P2 | P3 | Total |\n|---|---:|---:|---:|---:|---:|\n");
        foreach (IGrouping<string, RequirementEntry> chapter in ByChapter(report))
        {
            md.Append("| ").Append(chapter.Key);
            foreach (string priority in s_priorities)
            {
                md.Append(" | ").Append(Ratio(chapter.Where(e => e.Requirement.Priority == priority)));
            }

            md.Append(" | ").Append(Ratio(chapter)).Append(" |\n");
        }

        md.Append("| **All** ");
        foreach (string priority in s_priorities)
        {
            md.Append("| ").Append(Ratio(report.Entries.Where(e => e.Requirement.Priority == priority))).Append(' ');
        }

        md.Append("| ").Append(Ratio(report.Entries)).Append(" |\n");

        IReadOnlyList<RequirementEntry> gaps = report.P0WithoutTests(dueBy);
        md.Append("\n### P0 requirements without tests\n\n");
        md.Append(Number(gaps.Count)).Append(" P0 requirements").Append(dueBy is null ? string.Empty : " due by M" + Number(dueBy.Value))
            .Append(" have no test that names them with [Requirement].\n");
        int listed = 0;
        string? chapterName = null;
        foreach (RequirementEntry entry in gaps)
        {
            if (listed >= maxListed)
            {
                break;
            }

            string chapter = ChapterLabel(entry.Requirement);
            if (!string.Equals(chapter, chapterName, StringComparison.Ordinal))
            {
                md.Append("\n**").Append(chapter).Append("**\n\n");
                chapterName = chapter;
            }

            md.Append("- `").Append(entry.Requirement.Id).Append("` (").Append(entry.Requirement.Milestone.Length == 0 ? "no milestone" : entry.Requirement.Milestone)
                .Append(", verify ").Append(entry.Requirement.Verify.Length == 0 ? "?" : entry.Requirement.Verify).Append(")\n");
            listed++;
        }

        if (listed < gaps.Count)
        {
            md.Append('\n').Append(Number(gaps.Count - listed)).Append(" more are in the JSON report.\n");
        }

        if (report.Unknown.Count > 0)
        {
            md.Append("\n### Requirement IDs that the spec does not define\n\n");
            foreach (UnknownRequirement unknown in report.Unknown)
            {
                md.Append("- `").Append(unknown.Id).Append("`: ").Append(string.Join(", ", unknown.Tests.Take(3).Select(t => t.Name)));
                if (unknown.Tests.Count > 3)
                {
                    md.Append(" and ").Append(Number(unknown.Tests.Count - 3)).Append(" more");
                }

                md.Append('\n');
            }
        }

        if (detail)
        {
            md.Append("\n### Tests per requirement\n");
            string? current = null;
            foreach (RequirementEntry entry in report.Entries.Where(e => e.Tests.Count > 0))
            {
                string chapter = ChapterLabel(entry.Requirement);
                if (!string.Equals(chapter, current, StringComparison.Ordinal))
                {
                    md.Append("\n**").Append(chapter).Append("**\n\n");
                    current = chapter;
                }

                md.Append("- `").Append(entry.Requirement.Id).Append("`: ").Append(string.Join(", ", entry.Tests.Select(t => t.Name))).Append('\n');
            }
        }

        return md.ToString();
    }

    /// <summary>Renders the JSON report with all requirements, their tests and the P0 requirements without tests.</summary>
    /// <param name="report">The report.</param>
    /// <param name="dueBy">Milestone number that restricts <c>p0WithoutTests</c>, or <see langword="null"/> for all.</param>
    /// <returns>The JSON text with <c>\n</c> line ends and a final line end.</returns>
    public static string RenderJson(RequirementCoverageReport report, int? dueBy)
    {
        ArgumentNullException.ThrowIfNull(report);
        using MemoryStream stream = new();
        JsonWriterOptions options = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (Utf8JsonWriter json = new(stream, options))
        {
            json.WriteStartObject();
            json.WriteString("schema", Schema);
            json.WriteStartObject("summary");
            json.WriteNumber("requirements", report.Entries.Count);
            json.WriteNumber("withTests", report.Covered);
            json.WriteNumber("assemblies", report.AssembliesScanned);
            json.WriteNumber("tests", report.TestsScanned);
            json.WriteNumber("testsWithRequirements", report.TestsWithRequirements);
            json.WriteNumber("unknownIds", report.Unknown.Count);
            if (dueBy is not null)
            {
                json.WriteNumber("p0DueBy", dueBy.Value);
            }

            json.WriteEndObject();

            json.WriteStartArray("chapters");
            foreach (IGrouping<string, RequirementEntry> chapter in ByChapter(report))
            {
                json.WriteStartObject();
                json.WriteString("chapter", chapter.Key);
                WriteCounts(json, "all", chapter);
                foreach (string priority in s_priorities)
                {
                    WriteCounts(json, priority, chapter.Where(e => e.Requirement.Priority == priority));
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();

            json.WriteStartArray("requirements");
            foreach (RequirementEntry entry in report.Entries)
            {
                json.WriteStartObject();
                json.WriteString("id", entry.Requirement.Id);
                json.WriteString("chapter", entry.Requirement.Chapter.FileName);
                json.WriteString("priority", entry.Requirement.Priority);
                json.WriteString("milestone", entry.Requirement.Milestone);
                json.WriteString("verify", entry.Requirement.Verify);
                json.WriteStartArray("tests");
                foreach (TestRef test in entry.Tests)
                {
                    json.WriteStartObject();
                    json.WriteString("assembly", test.Assembly);
                    json.WriteString("name", test.Name);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();

            json.WriteStartArray("p0WithoutTests");
            foreach (RequirementEntry entry in report.P0WithoutTests(dueBy))
            {
                json.WriteStringValue(entry.Requirement.Id);
            }

            json.WriteEndArray();

            json.WriteStartArray("unknown");
            foreach (UnknownRequirement unknown in report.Unknown)
            {
                json.WriteStartObject();
                json.WriteString("id", unknown.Id);
                json.WriteStartArray("tests");
                foreach (TestRef test in unknown.Tests)
                {
                    json.WriteStartObject();
                    json.WriteString("assembly", test.Assembly);
                    json.WriteString("name", test.Name);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static IEnumerable<IGrouping<string, RequirementEntry>> ByChapter(RequirementCoverageReport report)
    {
        return report.Entries.GroupBy(e => ChapterLabel(e.Requirement), StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal);
    }

    private static string ChapterLabel(Requirement requirement)
    {
        string name = requirement.Chapter.FileName;
        return name.EndsWith(".md", StringComparison.Ordinal) ? name[..^".md".Length] : name;
    }

    private static void WriteCounts(Utf8JsonWriter json, string name, IEnumerable<RequirementEntry> entries)
    {
        int total = 0;
        int withTests = 0;
        foreach (RequirementEntry entry in entries)
        {
            total++;
            if (entry.Tests.Count > 0)
            {
                withTests++;
            }
        }

        json.WriteStartObject(name);
        json.WriteNumber("total", total);
        json.WriteNumber("withTests", withTests);
        json.WriteEndObject();
    }

    private static string Ratio(IEnumerable<RequirementEntry> entries)
    {
        int total = 0;
        int withTests = 0;
        foreach (RequirementEntry entry in entries)
        {
            total++;
            if (entry.Tests.Count > 0)
            {
                withTests++;
            }
        }

        return total == 0 ? "-" : Number(withTests) + " / " + Number(total);
    }

    private static string Percent(int part, int whole)
    {
        return whole == 0 ? "0.0%" : (100.0 * part / whole).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private sealed class TestRefComparer : IComparer<TestRef>
    {
        public static readonly TestRefComparer Instance = new();

        public int Compare(TestRef? x, TestRef? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return -1;
            }

            if (y is null)
            {
                return 1;
            }

            int byAssembly = string.CompareOrdinal(x.Assembly, y.Assembly);
            return byAssembly != 0 ? byAssembly : string.CompareOrdinal(x.Name, y.Name);
        }
    }
}
