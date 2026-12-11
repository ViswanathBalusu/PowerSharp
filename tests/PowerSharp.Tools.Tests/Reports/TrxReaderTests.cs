using PowerSharp.Reports;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Reports;

/// <summary>Tests of the TRX reader shared by powersharp-reports and powersharp-flaky (T36.18.01, T36.12.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TrxReaderTests
{
    private static string Fixture(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", "Trx", .. parts]);
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void ReadFile_PlatformTrx_ReadsClassNamesOutcomesDurationsAndMessages()
    {
        IReadOnlyList<TrxResult> results = TrxReader.ReadFile(Fixture("attempt1", "PowerSharp.Alpha.Tests_net10.0_x64.trx"));

        Assert.HasCount(9, results);
        TrxResult slow = results.Single(r => r.Name == "Parses_Slowly");
        Assert.AreEqual("PowerSharp.Alpha.Tests", slow.Suite);
        Assert.AreEqual("PowerSharp.Alpha.Tests.Parsing.ReaderTests", slow.ClassName);
        Assert.AreEqual(TestOutcome.Passed, slow.Outcome);
        Assert.AreEqual(TimeSpan.FromSeconds(12.5), slow.Duration);
        Assert.IsNull(slow.Message);

        TrxResult failing = results.Single(r => r.Name == "AlwaysFails");
        Assert.AreEqual(TestOutcome.Failed, failing.Outcome);
        StringAssert.StartsWith(failing.Message, "Assert.Fail failed.");
        Assert.IsFalse(failing.Message!.Contains('\r', StringComparison.Ordinal));
        StringAssert.Contains(failing.StackTrace, "ReaderTests.cs:line 42");

        Assert.AreEqual(TestOutcome.Skipped, results.Single(r => r.Name == "Skipped_Test").Outcome);
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void ReadFile_DataRows_KeepTheMethodNameAndTheDisplayNameApart()
    {
        IReadOnlyList<TrxResult> results = TrxReader.ReadFile(Fixture("attempt1", "PowerSharp.Alpha.Tests_net10.0_x64.trx"));

        TrxResult[] rows = [.. results.Where(r => r.MethodName == "Writes_Rows")];
        Assert.HasCount(3, rows);
        Assert.AreEqual(
            "Writes_Rows (1,\"a\")|Writes_Rows (2,\"b\")|Writes_Rows (3,\"a<b\")",
            string.Join('|', rows.Select(r => r.Name).Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow("PowerSharp.Eng.Tests_net10.0_x64.trx", "PowerSharp.Eng.Tests")]
    [DataRow("A_B.Tests_net10.0_arm64.trx", "A_B.Tests")]
    [DataRow("Tests_net11.0-windows_x86.trx", "Tests")]
    [DataRow("custom-name.trx", "custom-name")]
    [Requirement("FR-TST-480")]
    public void SuiteName_StripsTargetFrameworkAndArchitecture(string file, string expected)
    {
        Assert.AreEqual(expected, TrxReader.SuiteName(Path.Combine("results", file)));
    }

    [TestMethod]
    [DataRow("Passed", "Passed")]
    [DataRow("PassedButRunAborted", "Passed")]
    [DataRow("NotExecuted", "Skipped")]
    [DataRow("Inconclusive", "Skipped")]
    [DataRow("Failed", "Failed")]
    [DataRow("Timeout", "Failed")]
    [DataRow("Aborted", "Failed")]
    [DataRow("SomethingNew", "Failed")]
    [DataRow(null, "Failed")]
    [Requirement("FR-TST-463")]
    public void MapOutcome_UnknownWordsCountAsFailed(string? word, string expected)
    {
        Assert.AreEqual(Enum.Parse<TestOutcome>(expected), TrxReader.MapOutcome(word));
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void ReadFile_MalformedXml_ThrowsTrxFormatException()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("Broken_net10.0_x64.trx", "<TestRun><Results>");

        TrxFormatException ex = Assert.Throws<TrxFormatException>(() => TrxReader.ReadFile(file));

        StringAssert.Contains(ex.Message, "Broken_net10.0_x64.trx");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void ReadFile_XmlWithoutTestRun_ThrowsTrxFormatException()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText("Other_net10.0_x64.trx", "<Something />");

        Assert.Throws<TrxFormatException>(() => TrxReader.ReadFile(file));
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void ReadFile_DocumentTypeDeclaration_IsRefused()
    {
        using TestTempDirectory temp = new();
        string file = temp.WriteAllText(
            "Evil_net10.0_x64.trx",
            "<!DOCTYPE TestRun [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><TestRun>&x;</TestRun>");

        Assert.Throws<TrxFormatException>(() => TrxReader.ReadFile(file));
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void FindFiles_SolutionRun_IgnoresTheMergedCopy()
    {
        using TestTempDirectory temp = new();
        string a = TrxFiles.Write(temp.Path, "A.Tests", FakeTest.Pass("One"));
        string b = TrxFiles.Write(temp.Path, "B.Tests", FakeTest.Pass("Two"));
        string mergedDirectory = temp.GetPath("merged");
        string merged = TrxFiles.Write(mergedDirectory, "merged-0123abcd");
        File.Move(merged, Path.Combine(mergedDirectory, "merged-0123abcd.trx"));

        IReadOnlyList<string> files = TrxReader.FindFiles(temp.Path);

        CollectionAssert.AreEqual(new[] { a, b }, files.ToArray());
        Assert.HasCount(1, TrxReader.FindFiles(mergedDirectory), "a directory that holds only the merged copy still reads it");
    }

    [TestMethod]
    [Requirement("FR-TST-480")]
    public void FindFiles_MissingPath_ThrowsTrxFormatException()
    {
        Assert.Throws<TrxFormatException>(() => TrxReader.FindFiles(Path.Combine(AppContext.BaseDirectory, "does-not-exist")));
    }
}
