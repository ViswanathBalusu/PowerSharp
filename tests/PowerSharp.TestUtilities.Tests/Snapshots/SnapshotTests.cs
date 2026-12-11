// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Testing.Tests.Snapshots;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-300")]
[Requirement("FR-TST-301")]
[Requirement("FR-TST-302")]
public sealed class SnapshotTests
{
    private static string ReadGolden(string path)
    {
        return Encoding.UTF8.GetString(File.ReadAllBytes(path));
    }

    // ---- Normalize ----

    [TestMethod]
    [DataRow("a\r\nb\r\n", "a\nb\n", DisplayName = "CRLF")]
    [DataRow("a\rb\r", "a\nb\n", DisplayName = "CR")]
    [DataRow("a\nb", "a\nb\n", DisplayName = "no final line end")]
    [DataRow("a\nb\n\n\n", "a\nb\n", DisplayName = "blank lines at the end")]
    [DataRow("a  \n\tb\t \n", "a\n\tb\n", DisplayName = "trailing white space, leading kept")]
    [DataRow("a\n\nb\n", "a\n\nb\n", DisplayName = "inner blank line kept")]
    [DataRow("﻿a\n", "a\n", DisplayName = "byte order mark")]
    [DataRow("", "", DisplayName = "empty")]
    [DataRow("  \r\n\n", "", DisplayName = "only white space")]
    public void Normalize_Text_GivesCanonicalForm(string input, string expected)
    {
        Assert.AreEqual(expected, Snapshot.Normalize(input));
    }

    [TestMethod]
    public void Normalize_NormalizedText_IsUnchanged()
    {
        string once = Snapshot.Normalize("x \r\n y\r\n\r\n");

        Assert.AreEqual(once, Snapshot.Normalize(once));
    }

    // ---- GetGoldenPath ----

    [TestMethod]
    public void GetGoldenPath_RealPath_IsSnapshotsFolderBesideTheTestFile()
    {
        string testFile = Path.Combine(Path.GetTempPath(), "x", "Tests", "WidgetTests.cs");

        string path = Snapshot.GetGoldenPath(testFile, "Render_Default_ShowsTitle");

        Assert.AreEqual(Path.Combine(Path.GetTempPath(), "x", "Tests", "Snapshots", "WidgetTests.Render_Default_ShowsTitle.txt"), path);
    }

    [TestMethod]
    public void GetGoldenPath_NameAndExtension_AreAppended()
    {
        string testFile = Path.Combine(Path.GetTempPath(), "WidgetTests.cs");

        string path = Snapshot.GetGoldenPath(testFile, "Render", "page2", ".json");

        Assert.AreEqual(Path.Combine(Path.GetTempPath(), "Snapshots", "WidgetTests.Render.page2.json"), path);
    }

    [TestMethod]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    [DataRow("..")]
    public void GetGoldenPath_NameThatLeavesTheFolder_Throws(string name)
    {
        string testFile = Path.Combine(Path.GetTempPath(), "WidgetTests.cs");

        ArgumentException ex = Assert.Throws<ArgumentException>(() => Snapshot.GetGoldenPath(testFile, "Render", name));

        StringAssert.Contains(ex.Message, "snapshot");
    }

    [TestMethod]
    [DataRow("txt")]
    [DataRow(".")]
    [DataRow("")]
    public void GetGoldenPath_BadExtension_Throws(string extension)
    {
        string testFile = Path.Combine(Path.GetTempPath(), "WidgetTests.cs");

        _ = Assert.Throws<ArgumentException>(() => Snapshot.GetGoldenPath(testFile, "Render", null, extension));
    }

    [TestMethod]
    public void GetGoldenPath_DeterministicSourcePath_IsFoundBelowTheRepositoryRoot()
    {
        using TestTempDirectory root = new();
        _ = root.WriteAllText("PowerSharp.slnx", "<Solution />");
        string start = root.GetPath("tests", "Some.Tests", "bin", "Release", "net10.0");
        Directory.CreateDirectory(start);

        string path = Snapshot.GetGoldenPath("/_/tests/Some.Tests/WidgetTests.cs", "Render", null, ".txt", start);

        Assert.AreEqual(root.GetPath("tests", "Some.Tests", "Snapshots", "WidgetTests.Render.txt"), path);
    }

    [TestMethod]
    public void GetGoldenPath_DeterministicSourcePathWithoutRepository_Throws()
    {
        using TestTempDirectory root = new();

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => Snapshot.GetGoldenPath("/_/tests/WidgetTests.cs", "Render", null, ".txt", root.Path));

        StringAssert.Contains(ex.Message, "PowerSharp.slnx");
    }

    // ---- IsUpdateRequested ----

    [TestMethod]
    [DataRow("1", true)]
    [DataRow("0", false)]
    [DataRow("true", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void IsUpdateRequested_Value_IsTrueOnlyForOne(string? value, bool expected)
    {
        Assert.AreEqual(expected, Snapshot.IsUpdateRequested(value));
    }

    [TestMethod]
    public void UpdateEnvironmentVariable_Name_IsTheDocumentedOne()
    {
        Assert.AreEqual("POWERSHARP_UPDATE_SNAPSHOTS", Snapshot.UpdateEnvironmentVariable);
    }

    // ---- Verify: match, mismatch, missing, update ----

    [TestMethod]
    public void Verify_SameContent_Matches()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", "one\ntwo\n");

        Assert.AreEqual(Snapshot.Outcome.Matched, Snapshot.Verify("one\ntwo\n", golden, update: false));
    }

    [TestMethod]
    public void Verify_GoldenAndOutputDifferOnlyInLineEndsAndTrailingWhiteSpace_Matches()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", "one  \r\ntwo\r\n\r\n");

        Assert.AreEqual(Snapshot.Outcome.Matched, Snapshot.Verify("one\ntwo", golden, update: false));
    }

    [TestMethod]
    public void Verify_DifferentContent_FailsWithUnifiedDiff()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", "one\ntwo\nthree\n");

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => Snapshot.Verify("one\nTWO\nthree\n", golden, update: false));

        StringAssert.Contains(ex.Message, "@@ -1,3 +1,3 @@");
        StringAssert.Contains(ex.Message, "\n-two\n+TWO\n");
        StringAssert.Contains(ex.Message, "--- " + golden);
        StringAssert.Contains(ex.Message, "+++ actual");
        StringAssert.Contains(ex.Message, Snapshot.UpdateEnvironmentVariable + "=1");
    }

    [TestMethod]
    public void Verify_DifferentContent_LeavesTheGoldenFileAlone()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", "old\n");

        _ = Assert.Throws<AssertFailedException>(() => Snapshot.Verify("new\n", golden, update: false));

        Assert.AreEqual("old\n", ReadGolden(golden));
    }

    [TestMethod]
    public void Verify_MissingGolden_FailsAndDoesNotCreateIt()
    {
        using TestTempDirectory dir = new();
        string golden = dir.GetPath("Snapshots", "g.txt");

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => Snapshot.Verify("content\n", golden, update: false));

        StringAssert.Contains(ex.Message, "does not exist");
        StringAssert.Contains(ex.Message, "+content");
        StringAssert.Contains(ex.Message, Snapshot.UpdateEnvironmentVariable + "=1");
        Assert.IsFalse(File.Exists(golden), "A missing golden file must not be created without the update variable.");
        Assert.IsFalse(Directory.Exists(dir.GetPath("Snapshots")));
    }

    [TestMethod]
    public void Verify_MissingGoldenInUpdateMode_CreatesItAndCreatesTheFolder()
    {
        using TestTempDirectory dir = new();
        string golden = dir.GetPath("Snapshots", "g.txt");

        Snapshot.Outcome outcome = Snapshot.Verify("a\r\nb  \r\n", golden, update: true);

        Assert.AreEqual(Snapshot.Outcome.Created, outcome);
        Assert.AreEqual("a\nb\n", ReadGolden(golden));
    }

    [TestMethod]
    public void Verify_DifferentContentInUpdateMode_RewritesTheGolden()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", "old\n");

        Snapshot.Outcome outcome = Snapshot.Verify("new\n", golden, update: true);

        Assert.AreEqual(Snapshot.Outcome.Updated, outcome);
        Assert.AreEqual("new\n", ReadGolden(golden));
    }

    [TestMethod]
    public void Verify_SameContentInUpdateMode_DoesNotRewriteTheGolden()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", "same  \r\n");
        byte[] before = File.ReadAllBytes(golden);

        Snapshot.Outcome outcome = Snapshot.Verify("same\n", golden, update: true);

        Assert.AreEqual(Snapshot.Outcome.Matched, outcome);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(golden), "A matching golden file keeps its bytes, so reviews show no change.");
    }

    [TestMethod]
    public void Verify_UpdatedGolden_IsUtf8WithoutByteOrderMark()
    {
        using TestTempDirectory dir = new();
        string golden = dir.GetPath("g.txt");

        _ = Snapshot.Verify("﻿ä€\n", golden, update: true);

        byte[] bytes = File.ReadAllBytes(golden);
        CollectionAssert.AreEqual(new byte[] { 0xC3, 0xA4, 0xE2, 0x82, 0xAC, 0x0A }, bytes);
    }

    [TestMethod]
    public void Verify_EmptyOutputAgainstEmptyGolden_Matches()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", string.Empty);

        Assert.AreEqual(Snapshot.Outcome.Matched, Snapshot.Verify(string.Empty, golden, update: false));
    }

    [TestMethod]
    public void Verify_VeryLongDiff_IsTruncatedInTheMessage()
    {
        using TestTempDirectory dir = new();
        string golden = dir.WriteAllText("g.txt", "x\n");
        StringBuilder big = new();
        for (int i = 0; i < 2000; i++)
        {
            big.Append("line ").Append(i).Append('\n');
        }

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => Snapshot.Verify(big.ToString(), golden, update: false));

        StringAssert.Contains(ex.Message, "(diff truncated)");
        Assert.IsLessThan(60_000, ex.Message.Length);
    }

    // ---- Match: the public entry point, with the compiler-supplied caller information ----

    [TestMethod]
    public void Match_CommittedGolden_Passes()
    {
        // The golden file is committed: Snapshots/Snapshots/SnapshotTests.Match_CommittedGolden_Passes.txt
        // (the test file lives in the folder "Snapshots" of the test project, so its own folder is "Snapshots/Snapshots").
        Snapshot.Match("first line\r\nsecond line  \r\n");
    }

    [TestMethod]
    public void Match_NamedGolden_UsesTheNameInTheFile()
    {
        Snapshot.Match("{\n  \"a\": 1\n}", "page", ".json");
    }

    [TestMethod]
    public void Match_NoGoldenFile_FailsNamingTheExpectedFile()
    {
        if (Snapshot.IsUpdateRequested(Environment.GetEnvironmentVariable(Snapshot.UpdateEnvironmentVariable)))
        {
            Assert.Inconclusive(Snapshot.UpdateEnvironmentVariable + "=1 is set; the call would create a golden file in the repository.");
        }

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => Snapshot.Match("x", "does-not-exist"));

        StringAssert.Contains(ex.Message, "SnapshotTests.Match_NoGoldenFile_FailsNamingTheExpectedFile.does-not-exist.txt");
        StringAssert.Contains(ex.Message, Path.Combine("Snapshots", "Snapshots"));
    }

    [TestMethod]
    public void Match_ChangedOutput_FailsWithDiffAgainstTheCommittedGolden()
    {
        if (Snapshot.IsUpdateRequested(Environment.GetEnvironmentVariable(Snapshot.UpdateEnvironmentVariable)))
        {
            Assert.Inconclusive(Snapshot.UpdateEnvironmentVariable + "=1 is set; the call would rewrite a golden file in the repository.");
        }

        AssertFailedException ex = Assert.Throws<AssertFailedException>(() => Snapshot.Match("first line\nSECOND\n", callerMemberName: "Match_CommittedGolden_Passes"));

        StringAssert.Contains(ex.Message, "-second line");
        StringAssert.Contains(ex.Message, "+SECOND");
    }
}
