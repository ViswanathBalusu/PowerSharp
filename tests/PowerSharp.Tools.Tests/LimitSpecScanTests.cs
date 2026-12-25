// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.CodeGen;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the spec scan of tools/CodeGen/Limits.cs (T05.02.08, FR-DIA-139): fixture chapters with a missing limit, a duplicate and a
/// different default, the reading of limit tables, the baseline of known gaps, and a run over the real spec folder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LimitSpecScanTests
{
    private const string Catalog = """
        {"version": 1, "limits": [
          {"name": "MaxTotalUncompressedBytes", "type": "long", "unit": "bytes", "description": "The most bytes of all entries.", "untrusted": "1 GiB", "server": "8 GiB", "trustedDesktop": "64 GiB", "actions": ["Fail"], "defaultAction": "Fail", "owner": 5, "enforcedIn": [6]},
          {"name": "MaxEntryUncompressedBytes", "type": "long", "unit": "bytes", "description": "The most bytes of one entry.", "untrusted": "256 MiB", "server": "2 GiB", "trustedDesktop": "8 GiB", "actions": ["Fail"], "defaultAction": "Fail", "owner": 5, "enforcedIn": [6]},
          {"name": "MaxXmlPartBytes", "type": "long", "unit": "bytes", "description": "The largest XML part.", "untrusted": "64 MiB", "server": "512 MiB", "trustedDesktop": "2 GiB", "actions": ["Fail"], "defaultAction": "Fail", "owner": 5, "enforcedIn": [6]},
          {"name": "MaxSlides", "type": "long", "unit": "slides", "description": "The most slides.", "untrusted": 2000, "server": 10000, "trustedDesktop": 100000, "actions": ["Fail"], "defaultAction": "Fail", "owner": 5, "enforcedIn": [7]},
          {"name": "MaxDuration", "type": "duration", "unit": "wall time per operation", "description": "The longest time.", "untrusted": "60 s", "server": null, "trustedDesktop": null, "actions": ["Fail"], "defaultAction": "Fail", "owner": 5, "enforcedIn": [5]},
          {"name": "MaxCompressionRatio", "type": "double", "unit": "ratio", "description": "The largest ratio.", "untrusted": 100, "server": 1000, "trustedDesktop": 10000, "actions": ["Fail"], "defaultAction": "Fail", "owner": 5, "enforcedIn": [6]},
          {"name": "MaxMasters", "type": "int", "unit": "masters", "description": "The most masters.", "untrusted": 100, "server": 1000, "trustedDesktop": 10000, "actions": ["Fail"], "defaultAction": "Fail", "owner": 7, "enforcedIn": [7]},
          {"name": "MaxCustomXmlPartBytes", "type": "long", "unit": "bytes", "description": "The most bytes.", "untrusted": "4 MiB", "server": "16 MiB", "trustedDesktop": "128 MiB", "actions": ["Fail"], "defaultAction": "Fail", "owner": 7, "enforcedIn": [7]},
          {"name": "MaxPerSlideOutputs", "type": "long", "unit": "outputs", "description": "The most outputs.", "derivedFrom": "MaxSlides", "actions": ["Fail"], "defaultAction": "Fail", "owner": 34, "enforcedIn": [34]}
        ]}
        """;

    private static readonly LimitCatalog s_catalog = LimitCatalog.Parse(Catalog);

    private static readonly string[] s_unlimitedAndDerived = ["MaxDuration", "MaxPerSlideOutputs"];

    private static readonly string[] s_readRows = ["MaxOne=1,000", "MaxTwo=8", "MaxThree=16 per page", "MaxFour=4", "Text.MaxFive=5 s", "MaxSix=6 | 7"];

    private static readonly string[] s_chapterPaths = ["docs/spec/05-a.md", "docs/spec/12-b.md"];

    private static readonly int[] s_chapterNumbers = [5, 12];

    // A chapter 07 table that agrees with the catalog.
    private const string Chapter07 = """
        # 7 Document model

        | Limit | Default |
        |---|---|
        | `MaxSlides` | 10000 |
        | `MaxMasters` | 1,000 |
        | `MaxCustomXmlPartBytes` | 16 MiB |
        """;

    // A chapter 05 table that agrees with the catalog: bare names, the Server column, a derived and an unlimited value.
    private const string Chapter05 = """
        | Limit | Unit | Untrusted | Server (default) | TrustedDesktop | Action | Enforced in |
        |---|---|---|---|---|---|---|
        | MaxCompressionRatio | ratio | 100 | 1,000 | 10,000 | Fail | 06 |
        | MaxDuration | wall time per operation | 60 s | none | none | Fail | 05 |

        | Limit | Unit | Untrusted | Server (owner's default) | TrustedDesktop | Action | Owner |
        |---|---|---|---|---|---|---|
        | MaxSlides | slides | 2,000 | 10,000 | 100,000 | Fail | 07 |
        | MaxPerSlideOutputs | outputs | equals MaxSlides | equals MaxSlides | equals MaxSlides | Fail | 34 |
        """;

    private const string Chapter34 = """
        | Limit | Default |
        |---|---|
        | `MaxPerSlideOutputs` | `MaxSlides` (chapter 05) |
        """;

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_ChaptersThatAgreeWithTheCatalog_HaveNoFinding()
    {
        LimitFinding[] findings = [.. LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, Chapter07), (34, Chapter34)))];

        Assert.IsEmpty(findings, string.Join("\n", findings.Select(f => f.Message)));
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_LimitMissingFromTheCatalog_IsFound()
    {
        string chapter = Chapter07 + "\n| `MaxLayoutsPerMaster` | 1000 |\n";

        LimitFinding finding = Single(LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, chapter), (34, Chapter34))));

        Assert.AreEqual(LimitFindingKind.Missing, finding.Kind);
        Assert.AreEqual(7, finding.Chapter);
        Assert.AreEqual("MaxLayoutsPerMaster", finding.Limit);
        Assert.AreEqual("docs/spec/07-ch.md", finding.Path);
        Assert.AreEqual(8, finding.Line);
        StringAssert.Contains(finding.Message, "docs/spec/07-ch.md:8");
        StringAssert.Contains(finding.Message, "not in eng/limits/limits.json");
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_LimitRegisteredByTwoChapters_IsFoundAtTheSecond()
    {
        const string Again = """
            | Limit | Default |
            |---|---|
            | `MaxMasters` | 1000 |
            """;

        LimitFinding finding = Single(LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, Chapter07), (9, Again), (34, Chapter34))));

        Assert.AreEqual(LimitFindingKind.Duplicate, finding.Kind);
        Assert.AreEqual(9, finding.Chapter);
        Assert.AreEqual("MaxMasters", finding.Limit);
        StringAssert.Contains(finding.Message, "docs/spec/07-ch.md:6");
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_LimitTwiceInOneTable_IsADuplicate()
    {
        string chapter = Chapter07 + "\n| `MaxMasters` | 1000 |\n";

        LimitFinding finding = Single(LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, chapter), (34, Chapter34))));

        Assert.AreEqual(LimitFindingKind.Duplicate, finding.Kind);
        Assert.AreEqual(7, finding.Chapter);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_ChapterFiveAndTheOwnerBothListingALimit_IsNotADuplicate()
    {
        // MaxSlides is in the chapter 05 index and in chapter 07: the index is the catalog, not a registration.
        LimitFinding[] findings = [.. LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, Chapter07), (34, Chapter34)))];

        Assert.IsFalse(findings.Any(f => f.Kind == LimitFindingKind.Duplicate));
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_LimitListedTwiceInChapterFive_IsADuplicate()
    {
        string chapter = Chapter05 + "\n| MaxCompressionRatio | ratio | 100 | 1,000 | 10,000 | Fail | 06 |\n";

        LimitFinding finding = Single(LimitSpecScan.Check(s_catalog, Chapters((5, chapter), (7, Chapter07), (34, Chapter34))));

        Assert.AreEqual(LimitFindingKind.Duplicate, finding.Kind);
        Assert.AreEqual(5, finding.Chapter);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_DefaultThatDiffersFromTheServerValue_IsFound()
    {
        string chapter = Chapter07.Replace("| `MaxMasters` | 1,000 |", "| `MaxMasters` | 2,000 |", StringComparison.Ordinal);

        LimitFinding finding = Single(LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, chapter), (34, Chapter34))));

        Assert.AreEqual(LimitFindingKind.DifferentDefault, finding.Kind);
        Assert.AreEqual("MaxMasters", finding.Limit);
        StringAssert.Contains(finding.Message, "'2,000'");
        StringAssert.Contains(finding.Message, "Server value in eng/limits/limits.json is 1,000");
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    [DataRow("| `MaxCustomXmlPartBytes` | 16 MiB |", "| `MaxCustomXmlPartBytes` | 16,777,216 |", false, DisplayName = "Bytes and MiB are the same value")]
    [DataRow("| `MaxCustomXmlPartBytes` | 16 MiB |", "| `MaxCustomXmlPartBytes` | 16 MB |", true, DisplayName = "Unknown unit reads as 16")]
    [DataRow("| `MaxCustomXmlPartBytes` | 16 MiB |", "| `MaxCustomXmlPartBytes` | 32 MiB |", true, DisplayName = "Other size")]
    [DataRow("| `MaxCustomXmlPartBytes` | 16 MiB |", "| `MaxCustomXmlPartBytes` | 16 MiB per part |", false, DisplayName = "Words after the value are ignored")]
    [DataRow("| `MaxCustomXmlPartBytes` | 16 MiB |", "| `MaxCustomXmlPartBytes` | blob-store limits |", true, DisplayName = "No number")]
    [DataRow("| `MaxCustomXmlPartBytes` | 16 MiB |", "| `MaxCustomXmlPartBytes` | none |", true, DisplayName = "None for a limit with a value")]
    [DataRow("| `MaxSlides` | 10000 |", "| `MaxSlides` | none |", true, DisplayName = "None for MaxSlides")]
    public void Check_DefaultSpellings(string find, string replace, bool differs)
    {
        string chapter = Chapter07.Replace(find, replace, StringComparison.Ordinal);
        Assert.AreNotEqual(Chapter07, chapter, "The fixture does not contain: " + find);

        LimitFinding[] findings = [.. LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, chapter), (34, Chapter34)))];

        Assert.AreEqual(differs ? 1 : 0, findings.Length, string.Join("\n", findings.Select(f => f.Message)));
        if (differs)
        {
            Assert.AreEqual(LimitFindingKind.DifferentDefault, findings[0].Kind);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_UnlimitedLimit_NeedsNoneAndADerivedLimitNeedsItsSource()
    {
        string chapter05 = Chapter05.Replace("| MaxDuration | wall time per operation | 60 s | none | none | Fail | 05 |", "| MaxDuration | wall time per operation | 60 s | 10 min | none | Fail | 05 |", StringComparison.Ordinal);
        string chapter34 = Chapter34.Replace("`MaxSlides` (chapter 05)", "5000", StringComparison.Ordinal);

        LimitFinding[] findings = [.. LimitSpecScan.Check(s_catalog, Chapters((5, chapter05), (7, Chapter07), (34, chapter34)))];

        CollectionAssert.AreEquivalent(s_unlimitedAndDerived, findings.Select(f => f.Limit).ToArray());
        Assert.IsTrue(findings.All(f => f.Kind == LimitFindingKind.DifferentDefault));
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Check_RegisteredLimitThatItsOwnerDoesNotList_IsFound()
    {
        string chapter = Chapter07.Replace("| `MaxMasters` | 1,000 |\n", string.Empty, StringComparison.Ordinal);

        LimitFinding finding = Single(LimitSpecScan.Check(s_catalog, Chapters((5, Chapter05), (7, chapter), (34, Chapter34))));

        Assert.AreEqual(LimitFindingKind.NotListedByOwner, finding.Kind);
        Assert.AreEqual(7, finding.Chapter);
        Assert.AreEqual("MaxMasters", finding.Limit);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void ReadRows_ReadsOnlyTablesWhoseFirstHeaderCellIsLimit()
    {
        const string Text = """
            | Name | Default |
            |---|---|
            | `MaxIgnored` | 1 |

            | Limit | Unit | Default | On excess |
            |---|---|---|---|
            | `MaxOne` | things | 1,000 | throws |
            | Pages per export | | 100,000 | not a name |
            | `MaxTwo` / `MaxThree` | | 8 / 16 per page | throws |
            | `MaxFour` (`/Prev` chain) | | 4 | throws |
            | `Text.MaxFive` | | 5 s | throws |
            | `MaxSix` | | 6 \| 7 | escaped pipe |

            ```text
            | Limit | Default |
            |---|---|
            | `MaxFenced` | 1 |
            ```

            | Limit | Unit |
            |---|---|
            | `MaxNoDefault` | none |
            """;

        SpecLimitRow[] rows = [.. LimitSpecScan.ReadRows(Chapters((12, Text)))];

        string[] actual = [.. rows.Select(r => r.Name + "=" + r.DefaultText)];
        CollectionAssert.AreEqual(s_readRows, actual);
        Assert.AreEqual(7, rows[0].Line);
        Assert.AreEqual(12, rows[0].Chapter);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void ReadChapters_ReadsOnlyNumberedChaptersOfTheSpecFolder()
    {
        using var tree = TempTree.Create();
        tree.Write("docs/spec/05-a.md", "x");
        tree.Write("docs/spec/12-b.md", "y\r\nz");
        tree.Write("docs/spec/README.md", "no");
        tree.Write("docs/spec/adr/0001-x.md", "no");
        tree.Write("docs/spec/7-c.md", "no");

        SpecChapter[] chapters = [.. LimitSpecScan.ReadChapters(tree.Root)];

        CollectionAssert.AreEqual(s_chapterPaths, chapters.Select(c => c.Path).ToArray());
        CollectionAssert.AreEqual(s_chapterNumbers, chapters.Select(c => c.Number).ToArray());
        Assert.AreEqual("y\nz", chapters[1].Text);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Scan_BaselinedFindingsAreKnown_AndOthersFail()
    {
        string chapter = Chapter07 + "\n| `MaxLayoutsPerMaster` | 1000 |\n| `MaxFonts` | 1 |\n";
        var baseline = LimitScanBaseline.Parse("""{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "MaxLayoutsPerMaster", "reason": "Pending."}]}""");

        LimitScanResult result = LimitSpecScan.Scan(s_catalog, Chapters((5, Chapter05), (7, chapter), (34, Chapter34)), baseline);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual("MaxFonts", Single(result.Unexpected).Limit);
        Assert.AreEqual("MaxLayoutsPerMaster", Single(result.Known.Select(k => k.Gap)).Limit);
        Assert.IsEmpty(result.Stale);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Scan_WildcardEntryCoversEveryMissingLimitOfTheChapter()
    {
        string chapter = Chapter07 + "\n| `MaxLayoutsPerMaster` | 1000 |\n| `MaxFonts` | 1 |\n";
        var baseline = LimitScanBaseline.Parse("""{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "*", "reason": "Pending."}]}""");

        LimitScanResult result = LimitSpecScan.Scan(s_catalog, Chapters((5, Chapter05), (7, chapter), (34, Chapter34)), baseline);

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(2, result.Known[0].Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Scan_BaselineEntryThatMatchesNothing_Fails()
    {
        var baseline = LimitScanBaseline.Parse("""{"version": 1, "known": [{"chapter": 7, "kind": "DifferentDefault", "limit": "MaxMasters", "reason": "Fixed since."}]}""");

        LimitScanResult result = LimitSpecScan.Scan(s_catalog, Chapters((5, Chapter05), (7, Chapter07), (34, Chapter34)), baseline);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual("MaxMasters", Single(result.Stale).Limit);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    [DataRow("{", "not valid JSON")]
    [DataRow("[]", "must be a JSON object")]
    [DataRow("""{"version": 2, "known": []}""", "\"version\": 1")]
    [DataRow("""{"version": 1}""", "needs a \"known\" array")]
    [DataRow("""{"version": 1, "known": [], "extra": 1}""", "unknown key 'extra'")]
    [DataRow("""{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "MaxA", "reason": "r", "extra": 1}]}""", "unknown key 'extra'")]
    [DataRow("""{"version": 1, "known": [{"chapter": 700, "kind": "Missing", "limit": "MaxA", "reason": "r"}]}""", "chapter number")]
    [DataRow("""{"version": 1, "known": [{"chapter": 7, "kind": "Gone", "limit": "MaxA", "reason": "r"}]}""", "kind must be")]
    [DataRow("""{"version": 1, "known": [{"chapter": 7, "kind": "Duplicate", "limit": "*", "reason": "r"}]}""", "limit must be a limit name")]
    [DataRow("""{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "maxA", "reason": "r"}]}""", "limit must be a limit name")]
    [DataRow("""{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "MaxA", "reason": " "}]}""", "reason must not be empty")]
    [DataRow("""{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "MaxA"}]}""", "'reason' must be a string")]
    [DataRow("""{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "MaxA", "reason": "a"}, {"chapter": 7, "kind": "Missing", "limit": "MaxA", "reason": "b"}]}""", "listed twice")]
    public void Baseline_Invalid_IsRejected(string text, string expected)
    {
        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => LimitScanBaseline.Parse(text));

        StringAssert.Contains(exception.Message, expected);
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Run_FixtureSpecFolder_FailsWithTheFindingsAndPassesWithTheBaseline()
    {
        using var tree = TempTree.Create();
        tree.Write("docs/spec/05-x.md", Chapter05);
        tree.Write("docs/spec/07-x.md", Chapter07 + "\n| `MaxLayoutsPerMaster` | 1000 |\n");
        tree.Write("docs/spec/34-x.md", Chapter34);

        (int exitCode, string output, string error) = Run(tree.Root);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, "error: docs/spec/07-x.md:8: the limit MaxLayoutsPerMaster is not in eng/limits/limits.json");
        StringAssert.Contains(output, "1 new finding(s)");

        tree.Write(LimitSpecScan.BaselinePath, """{"version": 1, "known": [{"chapter": 7, "kind": "Missing", "limit": "*", "reason": "Pending the owner of chapter 07."}]}""");
        (exitCode, output, error) = Run(tree.Root);

        Assert.AreEqual(0, exitCode, error);
        StringAssert.Contains(output, "warning: known gap, chapter 07, Missing, 1 finding(s): MaxLayoutsPerMaster. Pending the owner of chapter 07.");
        StringAssert.Contains(output, "0 new finding(s), 1 known gap finding(s)");

        tree.Write("docs/spec/07-x.md", Chapter07);
        (exitCode, _, error) = Run(tree.Root);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, "matches no finding; remove it");
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Run_BrokenBaseline_Fails()
    {
        using var tree = TempTree.Create();
        tree.Write("docs/spec/05-x.md", Chapter05);
        tree.Write(LimitSpecScan.BaselinePath, "{");

        (int exitCode, _, string error) = Run(tree.Root);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, "spec-scan-baseline.json: The baseline is not valid JSON");
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void Run_WithoutASpecFolder_SkipsTheScan()
    {
        using var tree = TempTree.Create();

        (int exitCode, string output, _) = Run(tree.Root);

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output, "the spec scan was skipped");
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void CommittedBaseline_IsValid_AndEveryEntryHasAReason()
    {
        var baseline = LimitScanBaseline.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "eng", "limits", "spec-scan-baseline.json")));

        Assert.IsNotEmpty(baseline.Entries);
        Assert.IsTrue(baseline.Entries.All(e => e.Reason.Length > 20));
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void RealSpecFolder_HasNoFindingBeyondTheBaseline()
    {
        string root = RepositoryRoot();
        var catalog = LimitCatalog.Parse(File.ReadAllText(Path.Combine(root, "eng", "limits", "limits.json")));
        var baseline = LimitScanBaseline.Parse(File.ReadAllText(Path.Combine(root, "eng", "limits", "spec-scan-baseline.json")));

        LimitScanResult result = LimitSpecScan.Scan(catalog, LimitSpecScan.ReadChapters(root), baseline);

        Assert.IsEmpty(result.Unexpected, string.Join("\n", result.Unexpected.Select(f => f.Message)));
        Assert.IsEmpty(result.Stale, string.Join("\n", result.Stale.Select(g => $"chapter {g.Chapter} {g.Kind} {g.Limit}")));
        Assert.IsGreaterThan(40, result.Chapters, "The spec folder lists chapters 00 to 41.");
        Assert.IsGreaterThan(150, result.Rows, "The limit tables of the spec chapters list about 195 limits.");
    }

    [TestMethod]
    [Requirement("FR-DIA-139")]
    public void RealSpecFolder_EveryChapterListsTheCatalogLimitsItOwns()
    {
        // A rule that no baseline entry excuses: a limit that the catalog assigns to a chapter is in that chapter's limit table.
        string root = RepositoryRoot();
        var catalog = LimitCatalog.Parse(File.ReadAllText(Path.Combine(root, "eng", "limits", "limits.json")));

        LimitFinding[] findings = [.. LimitSpecScan.Check(catalog, LimitSpecScan.ReadChapters(root)).Where(f => f.Kind == LimitFindingKind.NotListedByOwner)];

        Assert.IsEmpty(findings, string.Join("\n", findings.Select(f => f.Message)));
    }

    private static (int ExitCode, string Output, string Error) Run(string root)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = LimitSpecScan.Run(root, s_catalog, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static SpecChapter[] Chapters(params (int Number, string Text)[] chapters)
    {
        return [.. chapters.Select(c => new SpecChapter(c.Number, $"docs/spec/{c.Number.ToString("00", CultureInfo.InvariantCulture)}-ch.md", c.Text.ReplaceLineEndings("\n")))];
    }

    private static T Single<T>(IEnumerable<T> items)
    {
        T[] array = [.. items];
        Assert.HasCount(1, array, string.Join("\n", array));
        return array[0];
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    private sealed class TempTree : IDisposable
    {
        private TempTree(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public static TempTree Create()
        {
            string root = Path.Combine(Path.GetTempPath(), "powersharp-limitscan-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return new TempTree(root);
        }

        public void Write(string relative, string content)
        {
            string path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort: a locked temp folder must not fail the test.
            }
        }
    }
}
