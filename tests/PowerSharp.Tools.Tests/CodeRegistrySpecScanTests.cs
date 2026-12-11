// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.CodeRegistry;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the spec-wide code completeness scan of <c>CodeRegistry validate</c> (T05.01.08, FR-DIA-090, FR-DIA-086): fixture chapters
/// with a missing code, a duplicate registration, a code in another chapter's block and placeholders that must be ignored, and a run
/// over the real spec folder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CodeRegistrySpecScanTests
{
    private static readonly SpecScanEntry[] s_registry =
    [
        new("PS0101", 1, true),
        new("PS0301", 3, true),
        new("PS0501", 5, true),
        new("PS0502", 5, true),
        new("PS0503", 5, false),
        new("PSA3801", 38, true),
        new("PSA3802", 38, true),
        new("PSL3801", 38, true),
        new("PS4201", 5, true),
    ];

    private static readonly Dictionary<string, int?> s_owners = new(StringComparer.Ordinal)
    {
        ["42"] = 5,
        ["43"] = null,
    };

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Scan_EveryConstruct_FindsRegisteredCodes()
    {
        using TempSpec directory = Spec(("01-architecture.md", """
            | Code | Name |
            |---|---|
            | PS0101 | ConcurrentMutation |

            Prose: see PS0301, `PS0501`, **PS0502** and (PSA3801).

            - A list item names PSL3801.

            ```text
            PS4201 inside a fence
            ```
            """));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        Assert.IsEmpty(result.Findings, string.Join("\n", result.Findings.Select(static f => f.Message)));
        Assert.AreEqual("PS0101,PS0301,PS0501,PS0502,PS4201,PSA3801,PSL3801", string.Join(',', result.Mentioned));
        Assert.AreEqual("PSA3802", string.Join(',', result.Unmentioned), "PSA3802 is active and unmentioned; PS0503 is retired.");
        Assert.IsTrue(result.Notes.Any(static n => n.Contains("1 spec files scanned", StringComparison.Ordinal)));
        Assert.IsTrue(result.Notes.Any(static n => n.Contains("PSA3802", StringComparison.Ordinal) && n.Contains("not a finding", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    [Requirement("FR-DIA-086")]
    public void Scan_CodeMissingFromTheRegistry_FailsWithEveryPlace()
    {
        using TempSpec directory = Spec(
            ("05-diagnostics.md", "# Five\n\nA new code PS0999 is raised.\n\n| PSL0599 | A lint rule row | |\n"),
            ("07-model.md", "Again PS0999 here, and PSA0777 too.\n"));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        Assert.AreEqual(3, result.Findings.Count);
        Assert.IsTrue(result.Findings.All(static f => f.Rule == SpecScan.MissingFromRegistry));
        ValidationFinding missing = result.Findings.Single(static f => f.Message.StartsWith("PS0999", StringComparison.Ordinal));
        StringAssert.Contains(missing.Message, "docs/spec/05-diagnostics.md:3, docs/spec/07-model.md:1");
        StringAssert.Contains(missing.Message, "is not in the registry (FR-DIA-090)");
        StringAssert.Contains(result.Findings.Single(static f => f.Message.StartsWith("PSL0599", StringComparison.Ordinal)).Message, "docs/spec/05-diagnostics.md:5");
        Assert.IsTrue(result.Findings.Any(static f => f.Message.StartsWith("PSA0777", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    [Requirement("FR-DIA-086")]
    public void Scan_CodeRegisteredTwice_Fails()
    {
        using TempSpec directory = Spec(("05-diagnostics.md", "The cap is PS0501.\n"));
        SpecScanEntry[] registry = [.. s_registry, new SpecScanEntry("PS0501", 5, true), new SpecScanEntry("PS0501", 5, false)];

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), registry, s_owners);

        ValidationFinding finding = result.Findings.Single();
        Assert.AreEqual(SpecScan.RegisteredTwice, finding.Rule);
        StringAssert.Contains(finding.Message, "PS0501 is mentioned in docs/spec/05-diagnostics.md:1 and is registered 3 times");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Scan_DuplicateOfACodeThatNoChapterMentions_IsLeftToTheRegistryRules()
    {
        using TempSpec directory = Spec(("05-diagnostics.md", "Nothing here.\n"));
        SpecScanEntry[] registry = [new("PS0501", 5, true), new("PS0501", 5, true)];

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), registry, s_owners);

        Assert.IsEmpty(result.Findings, "CodeRegistry validate reports the duplicate as duplicate-code.");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    [Requirement("FR-DIA-081")]
    public void Scan_CodeRegisteredForAnotherChapterThanTheOwnerOfItsBlock_Fails()
    {
        using TempSpec directory = Spec(("05-diagnostics.md", "Raised: PS0601, PS4202 and PS4301, and the fine PS4201.\n"));
        SpecScanEntry[] registry =
        [
            new("PS0601", 5, true),
            new("PS4201", 5, true),
            new("PS4202", 6, true),
            new("PS4301", 9, true),
        ];

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), registry, s_owners);

        Assert.AreEqual(2, result.Findings.Count, string.Join("\n", result.Findings.Select(static f => f.Message)));
        Assert.IsTrue(result.Findings.All(static f => f.Rule == SpecScan.ChapterMismatch));
        StringAssert.Contains(result.Findings[0].Message, "PS0601 is mentioned in docs/spec/05-diagnostics.md:1 and is registered for chapter 5, but it lies in block 06, which chapter 6 owns");
        StringAssert.Contains(result.Findings[1].Message, "PS4202 is mentioned in docs/spec/05-diagnostics.md:1 and is registered for chapter 6, but it lies in block 42, which chapter 5 owns");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Scan_PlaceholdersAndLongerNumbers_AreNotCodes()
    {
        using TempSpec directory = Spec(("04-primitives.md", """
            Ranges such as PS04xx, PSA04xx and PSL06xx, or PS04XX and PS12nn, are placeholders.
            Not codes either: OPS0101, PS01011, PSA380, PSX3801, ps0999, PS0999_Suffix and PS-0999.
            """));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        Assert.IsEmpty(result.Findings, string.Join("\n", result.Findings.Select(static f => f.Message)));
        Assert.IsEmpty(result.Mentioned);
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    [DataRow("Diagnostics of this chapter use codes `PS0301`–`PS0399`.")]
    [DataRow("Codes PS0301-PS0399 belong here.")]
    [DataRow("Codes PS0301..PS0399 belong here.")]
    [DataRow("Codes PS0301 to PS0399 belong here.")]
    [DataRow("Codes PS0301 through PS0399 belong here.")]
    [DataRow("Codes PS0301 – PS0399 belong here.")]
    public void Scan_RangeOfOneBlock_AllowsUnregisteredBoundsAndMentionsTheRegisteredOnes(string line)
    {
        using TempSpec directory = Spec(("03-display-list.md", line + "\n"));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        Assert.IsEmpty(result.Findings, string.Join("\n", result.Findings.Select(static f => f.Message)));
        Assert.AreEqual("PS0301", string.Join(',', result.Mentioned));
        Assert.IsTrue(result.Notes.Any(static n => n.Contains("1 range bounds", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Scan_RangeCountsTheRegisteredCodesBetweenItsBoundsAsMentioned()
    {
        using TempSpec directory = Spec(("38-agent.md", "The operation errors PSA3801–PSA3899 and the lint rules PSL3801 to PSL3899.\n"));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        Assert.IsEmpty(result.Findings);
        Assert.AreEqual("PSA3801,PSA3802,PSL3801", string.Join(',', result.Mentioned));
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    [DataRow("Codes PS0301–PS0499 belong here.", "PS0499")] // two blocks
    [DataRow("Codes PS0399–PS0301 belong here.", "PS0399")] // downward
    [DataRow("Codes PS0301–PSA0399 belong here.", "PSA0399")] // two prefixes
    [DataRow("Codes PS0399–PS0399 belong here.", "PS0399")] // empty
    public void Scan_NotARange_ChecksBothEndsLikeAnyOtherCode(string line, string expectedMissing)
    {
        using TempSpec directory = Spec(("03-display-list.md", line + "\n"));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        Assert.AreEqual(expectedMissing, result.Findings.Single().Message.Split(' ')[0]);
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Scan_ReservedCodes_AreAllowedInProseButNotAsATableRow()
    {
        using TempSpec directory = Spec(("16-charts.md", """
            Codes PS1619, PS1621 and PS1625–PS1699 are reserved for this chapter.

            | Code | Meaning |
            |---|---|
            | PS1701 | Reserved for the chart renderer |
            | Meaning | The reserved PS1702 |
            """));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        ValidationFinding finding = result.Findings.Single();
        StringAssert.StartsWith(finding.Message, "PS1701 is mentioned in docs/spec/16-charts.md:5", "A code that starts a table row defines itself, so it must be registered.");
        StringAssert.Contains(result.Notes[0], "2 range bounds and 3 reserved codes", "PS1619, PS1621 and PS1702 are reservations; PS1625 and PS1699 are range bounds.");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Scan_ManyPlaces_AreAbbreviated()
    {
        using TempSpec directory = Spec(("05-diagnostics.md", string.Concat(Enumerable.Repeat("See PS0999.\n", 7))));

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        string message = result.Findings.Single().Message;
        StringAssert.Contains(message, "docs/spec/05-diagnostics.md:1, docs/spec/05-diagnostics.md:2, docs/spec/05-diagnostics.md:3, docs/spec/05-diagnostics.md:4, docs/spec/05-diagnostics.md:5 and 2 more places");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    public void Scan_ReadsTopLevelMarkdownOnly_WithAnyLineEndingAndByteOrderMark()
    {
        using TempSpec directory = Spec(("README.md", "Index with PS0999.\r\n"), ("20-animation.md", "﻿First line.\r\nSecond PSA0888 line.\n"));
        directory.WriteAllText("docs/spec/adr/0001.md", "An ADR mentions PS0777.\n");
        directory.WriteAllText("docs/spec/notes.txt", "PS0666\n");

        SpecScanResult result = SpecScan.Scan(directory.GetPath("docs", "spec"), s_registry, s_owners);

        Assert.AreEqual("PS0999,PSA0888", string.Join(',', result.Findings.Select(static f => f.Message.Split(' ')[0]).Order(StringComparer.Ordinal)));
        StringAssert.Contains(result.Findings.Single(static f => f.Message.StartsWith("PSA0888", StringComparison.Ordinal)).Message, "docs/spec/20-animation.md:2");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    [Requirement("FR-DIA-086")]
    public void Validate_RunsTheScan_AndListsItsFindings()
    {
        using TempSpec directory = Spec(("05-diagnostics.md", "| Code | Name |\n|---|---|\n| PS0501 | PerCodeCapReached |\n\nProse names PS0999.\n"));
        directory.WriteAllText("PowerSharp.slnx", "<Solution />\n");
        directory.WriteAllText("eng/Version.props", "<Project>\n  <PropertyGroup>\n    <VersionPrefix>1.2.3</VersionPrefix>\n  </PropertyGroup>\n</Project>\n");
        directory.WriteAllText("eng/Packaging.props", "<Project>\n  <PropertyGroup>\n    <PowerSharpRepositoryUrl Condition=\"'$(PowerSharpRepositoryUrl)' == ''\">https://example.test/PowerSharp</PowerSharpRepositoryUrl>\n  </PropertyGroup>\n</Project>\n");
        directory.WriteAllText("eng/diagnostics/registry.json", """
            {
              "schemaVersion": 1,
              "blocks": { "05": {"chapter": 5, "assemblies": ["PowerSharp.Primitives"]} },
              "codes": [
                {"code": "PS0501", "name": "PerCodeCapReached", "kind": "diagnostic", "chapter": 5, "severity": "warning", "category": "Limits", "message": "Left out.", "remediation": "Raise MaxPerCode.", "status": "active", "since": "1.0.0", "requirements": []}
              ]
            }
            """);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = CodeRegistryTool.Run(["validate", "--root", directory.Path], output, error, directory.Path);

        Assert.AreEqual(1, exitCode, output + error.ToString());
        StringAssert.Contains(error.ToString(), "[spec-scan-missing] PS0999 is mentioned in docs/spec/05-diagnostics.md:5 and is not in the registry");
        StringAssert.Contains(output.ToString(), "spec files scanned for codes");
    }

    [TestMethod]
    [Requirement("FR-DIA-090")]
    [Requirement("FR-DIA-086")]
    public void Scan_RealSpecFolder_FindsEveryCodeRegisteredOnceForTheOwnerOfItsBlock()
    {
        string root = RepositoryRoot();
        using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "eng", "diagnostics", "registry.json")));
        var entries = new List<SpecScanEntry>();
        foreach (JsonElement code in registry.RootElement.GetProperty("codes").EnumerateArray())
        {
            entries.Add(new SpecScanEntry(
                code.GetProperty("code").GetString()!,
                code.TryGetProperty("chapter", out JsonElement chapter) && chapter.ValueKind == JsonValueKind.Number ? chapter.GetInt32() : null,
                code.GetProperty("status").GetString() != "retired"));
        }

        var owners = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (JsonProperty block in registry.RootElement.GetProperty("blocks").EnumerateObject())
        {
            owners[block.Name] = block.Value.TryGetProperty("chapter", out JsonElement chapter) && chapter.ValueKind == JsonValueKind.Number ? chapter.GetInt32() : null;
        }

        SpecScanResult result = SpecScan.Scan(Path.Combine(root, "docs", "spec"), entries, owners);

        Assert.IsEmpty(result.Findings, string.Join("\n", result.Findings.Select(static f => f.Message)));
        Assert.IsGreaterThan(1000, result.Mentioned.Count, "The scan found the codes of the chapters; an empty scan would pass vacuously.");

        // Registered codes that no chapter mentions: a gap in the spec, not a finding. This list may only shrink; when a chapter
        // defines one of these codes, remove it here.
        string[] knownGaps = ["PS4001", "PS4021", "PS4022", "PS4023", "PS4024"];
        string[] newGaps = [.. result.Unmentioned.Except(knownGaps, StringComparer.Ordinal)];
        Assert.IsEmpty(newGaps, "Registered codes that docs/spec does not mention: " + string.Join(", ", newGaps));
    }

    private static TempSpec Spec(params (string Name, string Text)[] chapters)
    {
        var directory = new TempSpec();
        foreach ((string name, string text) in chapters)
        {
            directory.WriteAllText("docs/spec/" + name, text);
        }

        return directory;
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

    /// <summary>A temporary repository folder that holds spec chapters.</summary>
    private sealed class TempSpec : IDisposable
    {
        private readonly TestTempDirectory _directory = new();

        public string Path => _directory.Path;

        public string GetPath(params string[] segments)
        {
            return _directory.GetPath(segments);
        }

        public void WriteAllText(string relativePath, string content)
        {
            _directory.WriteAllText(relativePath, content);
        }

        public void Dispose()
        {
            _directory.Dispose();
        }
    }
}
