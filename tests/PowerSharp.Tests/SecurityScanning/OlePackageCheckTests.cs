// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Charts;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Sanitization;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Tests of the checks of embedded objects (T40.26.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-200")]
[Requirement("FR-ENH-203")]
[Requirement("NFR-ENH-008")]
public sealed class OlePackageCheckTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    [TestMethod]
    [DataRow("4D5A9000", "program")]
    [DataRow("7F454C46", "program")]
    [DataRow("FEEDFACE", "program")]
    [DataRow("CFFAEDFE", "program")]
    [DataRow("CAFEBABE", "program")]
    public void ASignatureOfAProgram_IsFoundUnderAnotherName(string signature, string kind)
    {
        using Presentation deck = ScanDecks.WithFile([.. Convert.FromHexString(signature), .. new byte[100]], "holiday.jpg");

        SecurityFinding finding = deck.Scan(SecurityCheck.EmbeddedObjects).Findings.Single();

        Assert.AreEqual("PSL4031", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Error, finding.Severity);
        Assert.AreEqual(kind, finding.Value("kinds"));
        Assert.AreEqual(SanitizeCategory.OleExecutables, finding.SanitizeCategory);
        Assert.HasCount(1, finding.Refs);
        Assert.DoesNotContain("holiday", finding.Message);
    }

    [TestMethod]
    [DataRow("js")]
    [DataRow("jse")]
    [DataRow("vbs")]
    [DataRow("vbe")]
    [DataRow("wsf")]
    [DataRow("ps1")]
    [DataRow("bat")]
    [DataRow("cmd")]
    [DataRow("hta")]
    [DataRow("lnk")]
    [DataRow("scr")]
    [DataRow("msi")]
    [DataRow("MSI")]
    public void AnExtensionThatRuns_IsFound(string extension)
    {
        using Presentation deck = ScanDecks.WithFile("just text"u8.ToArray(), "readme." + extension);

        deck.AssertRules(SecurityCheck.EmbeddedObjects, "PSL4031");
    }

    [TestMethod]
    [DataRow("%PDF-1.7 content", "report.pdf")]
    [DataRow("MZ is not the start here", "notes.txt.pdf")]
    [DataRow("plain text", "script.txt")]
    public void AnOrdinaryFile_IsNotFlagged(string content, string name)
    {
        // The second case starts with the two letters of a program on purpose: by its bytes it cannot be told from one.
        using Presentation deck = ScanDecks.WithFile(Encoding.ASCII.GetBytes(content), name);

        Assert.AreEqual(content.StartsWith("MZ", StringComparison.Ordinal) ? 1 : 0, deck.Rules(SecurityCheck.EmbeddedObjects).Length);
    }

    [TestMethod]
    public void ALargeProgram_IsFoundWithinTheReadBound()
    {
        using Presentation source = ScanDecks.WithFile([0x4D, 0x5A, .. new byte[3_000_000]], "data.bin");
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Save(source));

        deck.AssertRules(SecurityCheck.EmbeddedObjects, "PSL4031");
    }

    [TestMethod]
    public void APartThatTheModelDoesNotHold_IsExaminedByItsPart()
    {
        using Presentation source = ScanDecks.Create();
        byte[] file = ObjectDecks.Edit(
            ObjectDecks.Save(source),
            static slide => slide,
            ObjectDecks.Relationship("rIdHidden", Odr + "package", "../embeddings/hidden.bin"),
            ("ppt/embeddings/hidden.bin", "application/vnd.openxmlformats-officedocument.oleObject", [0x4D, 0x5A, .. new byte[200_000]]));
        using Presentation deck = ObjectDecks.Load(file);

        SecurityScanReport report = deck.Scan(SecurityCheck.EmbeddedObjects);

        SecurityFinding finding = report.Findings.Single();
        Assert.AreEqual("PSL4031", finding.RuleId);
        Assert.AreEqual("/ppt/embeddings/hidden.bin", finding.PartNames.Single());
        Assert.AreEqual("/ppt/embeddings/hidden.bin", report.Gaps.Single().PartNames.Single());
    }

    [TestMethod]
    public void ARemovedObject_IsNotReportedBeforeTheSave_AndAnUnknownPartStillIs()
    {
        using Presentation source = ScanDecks.WithFile([0x4D, 0x5A, 0, 0], "a.bin");
        byte[] file = ObjectDecks.Edit(
            ObjectDecks.Save(source),
            static slide => slide,
            ObjectDecks.Relationship("rIdHidden", Odr + "package", "../embeddings/hidden.bin"),
            ("ppt/embeddings/hidden.bin", "application/vnd.openxmlformats-officedocument.oleObject", [0x4D, 0x5A, 1]));
        using Presentation deck = ObjectDecks.Load(file);
        Assert.HasCount(2, deck.Scan(SecurityCheck.EmbeddedObjects).Findings);

        _ = deck.Slides[0].Shapes.Shapes.Remove(deck.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single());

        Assert.IsTrue(ObjectDecks.PartNames(ObjectDecks.Save(deck)).Any(static name => name.Contains("hidden", StringComparison.Ordinal)), "The save leaves the unknown part out.");
        Assert.AreEqual("/ppt/embeddings/hidden.bin", deck.Scan(SecurityCheck.EmbeddedObjects).Findings.Single().PartNames.Single());
        _ = deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.OleExecutables] });
        Assert.IsEmpty(deck.Scan(SecurityCheck.EmbeddedObjects).Findings);
        Assert.IsFalse(ObjectDecks.PartNames(ObjectDecks.Save(deck)).Any(static name => name.Contains("embeddings", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void AnObjectOfTheModel_IsReportedOnce_AndAChartWorkbookIsNoRisk()
    {
        using Presentation source = ScanDecks.WithFile("cmd"u8.ToArray(), "run.cmd");
        _ = source.Slides[0].Shapes.Shapes.AddChart(ChartType.ClusteredColumn, ScanDecks.Box, new NewChartData([new("S", [1, 2])]) { Levels = [["a", "b"]] });
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Save(source));

        SecurityScanReport report = deck.Scan(SecurityCheck.EmbeddedObjects);

        Assert.AreEqual("PSL4031", report.Findings.Single().RuleId);
        Assert.IsEmpty(report.Gaps);
    }
}
