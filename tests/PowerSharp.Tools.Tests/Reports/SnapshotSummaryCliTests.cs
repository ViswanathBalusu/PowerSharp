using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of <c>powersharp-reports snapshot-summary</c> (T36.20.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SnapshotSummaryCliTests
{
    private const string NameStatus = "M\tsrc/PowerSharp/Deck.cs\nA\ttests/PowerSharp.Tests/Snapshots/DeckTests.Render.txt\nM\ttests/PowerSharp.Tests/Snapshots/DeckTests.Json.json\n";

    private static (int Exit, string Output, string Error) Run(string? stdin, params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        using StringReader? input = stdin is null ? null : new StringReader(stdin);
        int exit = ReportsCli.Run(args, output, error, input);
        return (exit, output.ToString(), error.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void SnapshotSummary_ChangesFile_WritesTheMarkdownFile()
    {
        using TestTempDirectory temp = new();
        string changes = temp.WriteAllText("changes.txt", NameStatus);

        (int exit, string output, string error) = Run(null, "snapshot-summary", "--changes", changes, "--markdown", temp.GetPath("out", "snapshots.md"));

        Assert.AreEqual(0, exit, error);
        StringAssert.Contains(output, "snapshot-summary: 2 snapshot files changed (1 added, 1 modified)");
        string markdown = File.ReadAllText(temp.GetPath("out", "snapshots.md"));
        StringAssert.Contains(markdown, "## Changed snapshots");
        StringAssert.Contains(markdown, "`tests/PowerSharp.Tests/Snapshots/DeckTests.Render.txt`");
        Assert.IsFalse(markdown.Contains("Deck.cs", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void SnapshotSummary_StandardInput_WritesTheMarkdownToStandardOutput()
    {
        (int exit, string output, string error) = Run(NameStatus.Replace("\n", "\r\n", StringComparison.Ordinal), "snapshot-summary", "--changes", "-", "--title", "Goldens");

        Assert.AreEqual(0, exit, error);
        StringAssert.StartsWith(output, "## Goldens\n\n2 snapshot files changed in 1 folder (1 added, 1 modified).");
        StringAssert.Contains(output, "snapshot-summary: 2 snapshot files changed");
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void SnapshotSummary_NoSnapshotChanged_IsNotAnError()
    {
        (int exit, string output, _) = Run("M\tsrc/PowerSharp/Deck.cs\n", "snapshot-summary", "--changes", "-");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "No snapshot files changed.");
        StringAssert.Contains(output, "0 snapshot files changed (none)");
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void SnapshotSummary_MaxListed_LimitsTheList()
    {
        (int exit, string output, _) = Run(NameStatus, "snapshot-summary", "--changes", "-", "--max-listed", "1");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "1 more changed snapshot files are not listed");
    }

    [TestMethod]
    [Requirement("FR-TST-303")]
    public void SnapshotSummary_SameInput_GivesByteIdenticalFiles()
    {
        using TestTempDirectory temp = new();
        string changes = temp.WriteAllText("changes.txt", NameStatus);

        _ = Run(null, "snapshot-summary", "--changes", changes, "--markdown", temp.GetPath("a.md"));
        _ = Run(null, "snapshot-summary", "--changes", changes, "--markdown", temp.GetPath("b.md"));

        CollectionAssert.AreEqual(File.ReadAllBytes(temp.GetPath("a.md")), File.ReadAllBytes(temp.GetPath("b.md")));
    }

    [TestMethod]
    public void SnapshotSummary_UsageErrors_ExitWithTwo()
    {
        using TestTempDirectory temp = new();

        Assert.AreEqual(2, Run(null, "snapshot-summary").Exit, "no --changes");
        Assert.AreEqual(2, Run(null, "snapshot-summary", "--changes").Exit, "option without a value");
        Assert.AreEqual(2, Run(null, "snapshot-summary", "--changes", "-").Exit, "standard input is not available");
        Assert.AreEqual(2, Run(null, "snapshot-summary", "--changes", temp.GetPath("missing.txt")).Exit, "missing file");
        Assert.AreEqual(2, Run("", "snapshot-summary", "--changes", "-", "--max-listed", "many").Exit, "bad number");
        Assert.AreEqual(2, Run("", "snapshot-summary", "--changes", "-", "--bogus", "x").Exit, "unknown option");
    }

    [TestMethod]
    public void Help_ListsTheSnapshotSummaryCommand()
    {
        (int exit, string output, _) = Run(null, "help");

        Assert.AreEqual(0, exit);
        StringAssert.Contains(output, "snapshot-summary");
        StringAssert.Contains(output, "--changes <file|->");
    }

    [TestMethod]
    public void UnknownCommand_StillFailsWithTheSameMessage()
    {
        (int exit, _, string error) = Run(null, "frobnicate");

        Assert.AreEqual(2, exit);
        StringAssert.Contains(error, "powersharp-reports: unknown command 'frobnicate'. Run 'powersharp-reports help'.");
    }
}
