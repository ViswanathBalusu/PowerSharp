using PowerSharp.Reports;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of the list of changed golden files for pull-request summaries (T36.20.03, FR-TST-303, FR-TST-302).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SnapshotSummaryTests
{
    private static readonly string[] s_nameStatus =
    [
        "M\tsrc/PowerSharp.Text/Layout/Run.cs",
        "A\ttests/PowerSharp.Rendering.Tests/Snapshots/SceneTests.Render_Title.txt",
        "M\ttests/PowerSharp.Rendering.Tests/Text/Snapshots/TextTests.Wrap.json",
        "D\ttests/PowerSharp.Agents.Tests/Snapshots/DeckViewTests.Old.json",
        "R100\ttests/PowerSharp.Agents.Tests/Snapshots/DeckViewTests.A.json\ttests/PowerSharp.Agents.Tests/Snapshots/DeckViewTests.B.json",
        "M\ttests/PowerSharp.Rendering.Tests/Snapshots/SceneTests.Render_Table.txt",
        "M\tdocs/spec/36-testing-conformance.md",
        string.Empty,
    ];

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void Parse_NameStatusOutput_KeepsOnlyGoldenFilesWithTheirChange()
    {
        IReadOnlyList<SnapshotChange> changes = SnapshotSummary.Parse(s_nameStatus);

        Assert.AreEqual("Added tests/PowerSharp.Rendering.Tests/Snapshots/SceneTests.Render_Title.txt|Deleted tests/PowerSharp.Agents.Tests/Snapshots/DeckViewTests.Old.json|Modified tests/PowerSharp.Rendering.Tests/Snapshots/SceneTests.Render_Table.txt|Modified tests/PowerSharp.Rendering.Tests/Text/Snapshots/TextTests.Wrap.json|Renamed tests/PowerSharp.Agents.Tests/Snapshots/DeckViewTests.B.json", string.Join("|", changes.Select(c => c.Kind + " " + c.Path).Order(StringComparer.Ordinal)));
        Assert.AreEqual("tests/PowerSharp.Agents.Tests/Snapshots/DeckViewTests.A.json", changes.Single(c => c.Kind == SnapshotChangeKind.Renamed).OldPath);
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void Parse_NameOnlyOutput_IsListedAsChanged()
    {
        IReadOnlyList<SnapshotChange> changes = SnapshotSummary.Parse(
        [
            "tests/PowerSharp.Rendering.Tests/Snapshots/SceneTests.Render_Title.txt",
            "src/PowerSharp/Deck.cs",
            "tests\\PowerSharp.Text.Tests\\Snapshots\\X.txt",
            "\"tests/PowerSharp.Text.Tests/Snapshots/Quoted.txt\"\r",
        ]);

        Assert.AreEqual(3, changes.Count);
        Assert.IsTrue(changes.All(c => c.Kind == SnapshotChangeKind.Changed));
        Assert.AreEqual("tests/PowerSharp.Rendering.Tests/Snapshots/SceneTests.Render_Title.txt|tests/PowerSharp.Text.Tests/Snapshots/Quoted.txt|tests/PowerSharp.Text.Tests/Snapshots/X.txt", string.Join("|", changes.Select(c => c.Path)));
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void Parse_RenameAndCopyAcrossTheSnapshotFolder_AreAddedOrDeleted()
    {
        IReadOnlyList<SnapshotChange> changes = SnapshotSummary.Parse(
        [
            "R090\tsrc/Old/Data.txt\ttests/T/Snapshots/Moved.txt",
            "R090\ttests/T/Snapshots/Gone.txt\tsrc/Elsewhere/Gone.txt",
            "C075\ttests/T/Snapshots/Original.txt\ttests/T/Snapshots/Copy.txt",
            "R100\tsrc/A.cs\tsrc/B.cs",
        ]);

        Assert.AreEqual("Added tests/T/Snapshots/Copy.txt|Deleted tests/T/Snapshots/Gone.txt|Added tests/T/Snapshots/Moved.txt", string.Join("|", changes.Select(c => c.Kind + " " + c.Path)));
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    [DataRow("tests/T/Snapshots/A.txt", true)]
    [DataRow("tests\\T\\Snapshots\\A.txt", true)]
    [DataRow("./tests/T/Snapshots/Sub/A.txt", true)]
    [DataRow("Snapshots/A.txt", true)]
    [DataRow("tests/T/snapshots/A.txt", false)]
    [DataRow("tests/T/Snapshots", false)]
    [DataRow("tests/T/MySnapshots/A.txt", false)]
    [DataRow("src/Snapshots.cs", false)]
    [DataRow("", false)]
    public void IsSnapshotPath_Path_IsAGoldenFileWhenBelowASnapshotsFolder(string path, bool expected)
    {
        Assert.AreEqual(expected, SnapshotSummary.IsSnapshotPath(path));
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void RenderMarkdown_ChangedFiles_MatchesTheGoldenFile()
    {
        IReadOnlyList<SnapshotChange> changes = SnapshotSummary.Parse(s_nameStatus);

        string markdown = SnapshotSummary.RenderMarkdown(changes, "Changed snapshots", SnapshotSummary.DefaultMaxListed);

        Snapshot.Match(markdown, extension: ".md");
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void RenderMarkdown_NoChanges_SaysSo()
    {
        string markdown = SnapshotSummary.RenderMarkdown([], "Changed snapshots", 10);

        Assert.AreEqual("## Changed snapshots\n\nNo snapshot files changed.\n", markdown);
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void RenderMarkdown_MoreFilesThanTheLimit_ListsTheLimitAndCountsAll()
    {
        IReadOnlyList<SnapshotChange> changes = SnapshotSummary.Parse(Enumerable.Range(1, 5).Select(i => FormattableString.Invariant($"A\ttests/T.Tests/Snapshots/F{i}.txt")));

        string markdown = SnapshotSummary.RenderMarkdown(changes, "S", maxListed: 2);

        StringAssert.Contains(markdown, "5 snapshot files changed in 1 folder (5 added)");
        StringAssert.Contains(markdown, "`tests/T.Tests/Snapshots/F1.txt`");
        StringAssert.Contains(markdown, "`tests/T.Tests/Snapshots/F2.txt`");
        Assert.IsFalse(markdown.Contains("F3.txt", StringComparison.Ordinal));
        StringAssert.Contains(markdown, "3 more changed snapshot files are not listed");
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void RenderMarkdown_LimitZero_ListsNothingButTheCounts()
    {
        IReadOnlyList<SnapshotChange> changes = SnapshotSummary.Parse(["M\ttests/T.Tests/Snapshots/F1.txt"]);

        string markdown = SnapshotSummary.RenderMarkdown(changes, "S", maxListed: 0);

        StringAssert.Contains(markdown, "1 snapshot file changed in 1 folder (1 modified)");
        Assert.IsFalse(markdown.Contains("F1.txt", StringComparison.Ordinal));
        StringAssert.Contains(markdown, "Not listed here");
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void Counts_MixedChanges_ListsEachKindInOrder()
    {
        Assert.AreEqual("1 added, 3 modified, 1 deleted, 1 renamed", SnapshotSummary.Counts(SnapshotSummary.Parse(
        [
            "A\tt/Snapshots/a.txt",
            "M\tt/Snapshots/b.txt",
            "M\tt/Snapshots/c.txt",
            "M\tt/Snapshots/d.txt",
            "D\tt/Snapshots/e.txt",
            "R90\tt/Snapshots/f.txt\tt/Snapshots/g.txt",
        ])));
        Assert.AreEqual("none", SnapshotSummary.Counts([]));
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void RenderMarkdown_Twice_IsByteIdenticalWhateverTheInputOrder()
    {
        string[] reversed = [.. s_nameStatus.Reverse()];

        Assert.AreEqual(
            SnapshotSummary.RenderMarkdown(SnapshotSummary.Parse(s_nameStatus), "S", 200),
            SnapshotSummary.RenderMarkdown(SnapshotSummary.Parse(reversed), "S", 200));
    }
}
