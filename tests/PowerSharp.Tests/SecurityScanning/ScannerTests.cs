// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Sanitization;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Tests of the scan API and its report (T40.26.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-200")]
[Requirement("FR-ENH-201")]
public sealed class ScannerTests
{
    [TestMethod]
    public void OnlyTheSelectedChecks_Run()
    {
        using Presentation deck = ScanDecks.WithLink("Click", "javascript:alert(1)");
        deck.EnsureVbaProject().Modules.AddStandardModule("Startup").SourceCode = "Sub Auto_Open()\r\nEnd Sub";

        SecurityScanReport all = deck.ScanSecurity();
        SecurityScanReport links = deck.ScanSecurity(new ScanOptions { Checks = [SecurityCheck.Hyperlinks, SecurityCheck.Hyperlinks] });

        CollectionAssert.AreEqual(ScanOptions.AllChecks.ToArray(), all.Checks.ToArray());
        Assert.AreEqual("PSL4030 PSL4033", string.Join(' ', all.Findings.Select(static finding => finding.RuleId)));
        Assert.AreEqual(SecurityCheck.Hyperlinks, links.Checks.Single());
        Assert.AreEqual("PSL4033", links.Findings.Single().RuleId);
    }

    [TestMethod]
    public void AnEmptyDeck_HasNoFindings_AndTheReportStillSaysThatItIsNoVerdict()
    {
        using Presentation deck = ScanDecks.Create();

        SecurityScanReport report = deck.ScanSecurity();

        Assert.IsEmpty(report.Findings);
        Assert.IsEmpty(report.Gaps);
        Assert.IsFalse(report.IsTruncated);
        StringAssert.Contains(report.Notice, "do not prove that it is safe", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ManyFindings_AreCutToTheMostSevere()
    {
        using Presentation deck = ScanDecks.WithLink("Click", "javascript:alert(1)");
        for (int i = 0; i < 5; i++)
        {
            _ = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "x");
            deck.Slides[0].Shapes.Shapes[^1].ClickAction = Hyperlink.ToUrl("http://example.com/" + i);
        }

        SecurityScanReport report = deck.ScanSecurity(new ScanOptions { MaxFindings = 1 });

        Assert.IsTrue(report.IsTruncated);
        Assert.AreEqual(6, report.TotalFindings);
        Assert.AreEqual("PSL4033", report.Findings.Single().RuleId);
    }

    [TestMethod]
    public void InvalidOptions_AreRefused()
    {
        using Presentation deck = ScanDecks.Create();

        Assert.ThrowsExactly<ArgumentException>(() => deck.ScanSecurity(new ScanOptions { Checks = [] }));
        Assert.ThrowsExactly<ArgumentException>(() => deck.ScanSecurity(new ScanOptions { Checks = [(SecurityCheck)99] }));
        Assert.ThrowsExactly<ArgumentException>(() => deck.ScanSecurity(new ScanOptions { MaxFindings = 0 }));
        Assert.ThrowsExactly<ArgumentException>(() => deck.ScanSecurity(new ScanOptions { MaxPartBytes = -1 }));
        Assert.ThrowsExactly<OperationCanceledException>(() => deck.ScanSecurity(cancellationToken: new CancellationToken(canceled: true)));
    }

    [TestMethod]
    public void TheScanOfALoadedDeck_ChangesNeitherTheDeckNorTheSavedFile()
    {
        byte[] file = SeededDeckBuilder.Build();
        using Presentation plain = ObjectDecks.Load(file);
        using Presentation scanned = ObjectDecks.Load(file);
        long version = scanned.Version;

        SecurityScanReport report = scanned.ScanSecurity();

        Assert.IsNotEmpty(report.Findings);
        Assert.AreEqual(version, scanned.Version);
        Assert.IsTrue(scanned.IsVbaProjectUntouched, "The scan must not open the project of the presentation.");
        CollectionAssert.AreEqual(Save(plain), Save(scanned));
    }

    [TestMethod]
    public void Findings_HoldNothingThatTheDeckKeepsSecret_AndAreTheSameTwice()
    {
        using Presentation deck = ObjectDecks.Load(SeededDeckBuilder.Build());

        SecurityScanReport report = deck.ScanSecurity();

        string text = Describe(report);
        Assert.DoesNotContain(SeededDeckBuilder.Secret, text);
        Assert.AreEqual(text, Describe(deck.ScanSecurity()));
    }

    [TestMethod]
    [Requirement("FR-ENH-202")]
    public void Adapter_KeepsRuleLevelPlaceAndSanitizeCategory()
    {
        using Presentation deck = ScanDecks.Create();
        deck.EnsureVbaProject().Modules.AddStandardModule("Startup").SourceCode = "Sub Auto_Open()\r\nEnd Sub";
        SecurityFinding source = deck.ScanSecurity().Findings.Single();

        Finding finding = deck.ScanSecurity().ToFindings().Single();

        Assert.AreEqual("PSL4030", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Error, finding.Level);
        Assert.AreEqual(source.Message, finding.Message);
        CollectionAssert.AreEqual(source.Refs.ToArray(), finding.Refs.ToArray());
        Assert.AreEqual(SanitizeCategory.Macros, source.SanitizeCategory);
        Assert.AreEqual("macros", finding.Properties.Single(static value => value.Name == "sanitizeCategory").Text);
        Assert.AreEqual("VBAR001", finding.Properties.Single(static value => value.Name == "sourceRule").Text);
    }

    private static string Describe(SecurityScanReport report)
    {
        return string.Join('\n', report.Findings.Select(static finding => finding + " " + finding.Message + " " + string.Join(';', finding.Values) + string.Join(';', finding.PartNames))
            .Concat(report.Gaps.Select(static gap => gap.Check + " " + gap.Reason + string.Join(';', gap.PartNames))));
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptm);
        return output.ToArray();
    }
}
