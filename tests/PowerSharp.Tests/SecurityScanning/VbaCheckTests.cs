// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Tests of the macro checks of the scan (T40.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-200")]
[Requirement("FR-ENH-203")]
[Requirement("FR-ENH-912")]
public sealed class VbaCheckTests
{
    private static Presentation WithModule(string source)
    {
        Presentation deck = ScanDecks.Create();
        deck.EnsureVbaProject().Modules.AddStandardModule("Helpers").SourceCode = source;
        return deck;
    }

    [TestMethod]
    [DataRow("Sub Auto_Open()\r\nEnd Sub")]
    [DataRow("Public Sub Auto_Exec()\r\nEnd Sub")]
    [DataRow("Sub auto_close()\r\nEnd Sub")]
    [DataRow("Public Sub AutoExec()\r\nEnd Sub")]
    public void AnEntryPointThatRunsOnItsOwn_IsPsl4030(string source)
    {
        using Presentation deck = WithModule(source);

        SecurityFinding finding = deck.Scan(SecurityCheck.Macros).Findings.Single();

        Assert.AreEqual("PSL4030", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Error, finding.Severity);
        StringAssert.StartsWith(finding.SourceCode, "VBAR", StringComparison.Ordinal);
        Assert.AreEqual("Helpers", finding.Value("module"));
        Assert.AreEqual("1", finding.Value("line"));
    }

    [TestMethod]
    [DataRow("Shell \"payload.exe\"", "VBAR004")]
    [DataRow("Set o = CreateObject(\"WScript.Shell\")", "VBAR005")]
    [DataRow("URLDownloadToFile 0, \"payload\", \"payload\", 0, 0", null)]
    [DataRow("x = Environ(\"payload\")", "VBAR020")]
    public void ARiskyPattern_IsListedWithModuleAndLine_WithoutTheSource(string statement, string? rule)
    {
        using Presentation deck = WithModule("Sub Work()\r\n" + statement + "\r\nEnd Sub");

        IReadOnlyList<SecurityFinding> findings = deck.Scan(SecurityCheck.Macros).Findings;

        Assert.IsNotEmpty(findings);
        Assert.IsFalse(findings.Any(static finding => finding.RuleId == "PSL4030"));
        Assert.IsTrue(rule is null || findings.Any(finding => finding.RuleId == rule), string.Join(", ", findings));
        foreach (SecurityFinding finding in findings)
        {
            Assert.AreEqual("2", finding.Value("line"));
            Assert.DoesNotContain("payload", finding.Message);
            Assert.DoesNotContain("payload", string.Concat(finding.Values));
        }
    }

    [TestMethod]
    public void ADeclareStatement_IsListed()
    {
        using Presentation deck = WithModule("Private Declare PtrSafe Function Sleep Lib \"kernel32\" (ByVal ms As Long) As Long");

        deck.AssertRules(SecurityCheck.Macros, "VBAR030");
    }

    [TestMethod]
    public void AnOrdinaryMacro_AndADeckWithoutMacros_GiveNothing()
    {
        using Presentation deck = WithModule("Sub Format()\r\n    ActiveWindow.View.GotoSlide 1\r\nEnd Sub");
        using Presentation none = ScanDecks.Create();

        Assert.IsEmpty(deck.Rules(SecurityCheck.Macros));
        Assert.IsEmpty(none.Rules(SecurityCheck.Macros));
    }

    [TestMethod]
    public void ALoadedProject_IsReadWithItsPart()
    {
        using Presentation source = WithModule("Sub Auto_Open()\r\nEnd Sub");
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Pptm);
        using Presentation deck = ObjectDecks.Load(file.ToArray());

        SecurityFinding finding = deck.Scan(SecurityCheck.Macros).Findings.Single();

        Assert.AreEqual("PSL4030", finding.RuleId);
        Assert.AreEqual("/ppt/vbaProject.bin", finding.PartNames.Single());
        Assert.IsTrue(deck.IsVbaProjectUntouched);
    }

    [TestMethod]
    public void ADamagedProject_IsReported_AndAMacroFreeSaveStillWorks()
    {
        using Presentation source = WithModule("Sub Auto_Open()\r\nEnd Sub");
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Pptm);
        using (var zip = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry("ppt/vbaProject.bin")!.Delete();
            using Stream entry = zip.CreateEntry("ppt/vbaProject.bin").Open();
            entry.Write("this is no compound file, whatever its name says"u8);
        }

        using Presentation deck = ObjectDecks.Load(file.ToArray());
        SecurityScanReport report = deck.Scan(SecurityCheck.Macros);

        SecurityFinding finding = report.Findings.Single();
        Assert.AreEqual("security.unreadableMacros", finding.RuleId);
        Assert.AreEqual("PS0671", finding.SourceCode);
        Assert.HasCount(1, report.Gaps);
        Assert.IsNotEmpty(ObjectDecks.Save(deck));
    }
}
