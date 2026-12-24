// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Inspection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Tests.Reporting;

/// <summary>Tests of the common finding and its adapters (T40.25.01, FR-ENH-180).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-180")]
public sealed class FindingAdapterTests
{
    private static readonly string s_reversed = "a" + (char)0x202E + "b\n";

    [TestMethod]
    public void Lint_KeepsRuleSeverityRefValuesThresholdsAndOperations()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        _ = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(3, 200, 200, 50), "a");
        LintReport report = new DeckLinter().Lint(presentation, new LintOptions { BrandKit = presentation.DeriveBrandKit() with { GridSpacing = Primitives.Length.FromPoints(8) } });
        LintFinding source = report.Findings.First(static finding => finding.RuleId == "PSL4004");
        Assert.IsTrue(report.Findings.Any(static finding => finding.SuggestedOps.Count > 0));

        IReadOnlyList<Finding> findings = report.ToFindings();
        Finding finding = findings.First(static finding => finding.RuleId == "PSL4004");

        Assert.AreEqual(report.Findings.Count, findings.Count);
        Assert.AreEqual(DiagnosticSeverity.Info, finding.Level);
        Assert.AreEqual(source.Message, finding.Message);
        Assert.AreEqual(source.Ref, finding.Refs.Single());
        Assert.IsEmpty(finding.PartNames);
        CollectionAssert.AreEqual(source.Values.Concat(source.Thresholds).ToArray(), finding.Properties.ToArray());
        for (int i = 0; i < findings.Count; i++)
        {
            CollectionAssert.AreEqual(report.Findings[i].SuggestedOps.ToArray(), findings[i].SuggestedOps.ToArray());
        }
    }

    [TestMethod]
    public void Inspection_WithACode_HasTheCodeItsSeverityAndTheSanitizeCategory()
    {
        var slide = ElementRef.Parse("slide:257");
        var source = new InspectionFinding(InspectionCategory.PersonalDocumentProperties, 2, [slide], ["/docProps/core.xml"], 512, "2 of 4 personal properties set");

        var finding = source.ToFinding();

        Assert.AreEqual("PSL4042", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Level);
        Assert.AreEqual("Personal information in document properties. 2 of 4 personal properties set.", finding.Message);
        Assert.AreEqual(slide, finding.Refs.Single());
        Assert.AreEqual("/docProps/core.xml", finding.PartNames.Single());
        Assert.AreEqual("category=personalDocumentProperties;count=2;bytes=512;sanitizeCategory=personalDocumentProperties", Text(finding));
    }

    [TestMethod]
    public void Inspection_EveryCategoryHasARuleThatIsInTheCatalogOrNamesTheCategory()
    {
        foreach (InspectionCategory category in InspectionOptions.AllCategories)
        {
            var finding = new InspectionFinding(category, 3).ToFinding();

            if (FindingAdapters.CodeOf(category) is { } code)
            {
                Assert.AreEqual(code, finding.RuleId);
                Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(code), out CodeInfo? info), code);
                Assert.AreEqual(info.Severity, finding.Level);
            }
            else
            {
                Assert.AreEqual("inspection." + System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(category.ToString()), finding.RuleId);
                Assert.AreEqual(DiagnosticSeverity.Info, finding.Level);
            }

            Assert.Contains("Items: 3", finding.Message);
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-203")]
    [Requirement("FR-ENH-912")]
    public void Macros_AutoRunIsPsl4030AndNoSourceIsShown()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Startup").SourceCode = "Sub Auto_Open()\r\n    Shell \"secret-program.exe\"\r\nEnd Sub";
        var report = MacroRiskReport.Analyze(project);

        IReadOnlyList<Finding> findings = report.ToFindings("/ppt/vbaProject.bin");

        Assert.AreEqual(report.Findings.Count, findings.Count);
        Finding autoRun = findings.First(static finding => finding.RuleId == "PSL4030");
        Assert.AreEqual(DiagnosticSeverity.Error, autoRun.Level);
        Assert.AreEqual("/ppt/vbaProject.bin", autoRun.PartNames.Single());
        Assert.IsTrue(findings.Any(static finding => finding.RuleId != "PSL4030"));
        for (int i = 0; i < findings.Count; i++)
        {
            Assert.AreEqual(report.Findings[i].RuleId, findings[i].Properties.Single(static p => p.Name == "sourceRule").Text);
            Assert.AreEqual(report.Findings[i].Line, findings[i].Properties.Single(static p => p.Name == "line").Number);
            Assert.DoesNotContain("secret-program", findings[i].Message + Text(findings[i]));
        }
    }

    [TestMethod]
    public void Diagnostic_KeepsPartPositionArgumentsAndRef()
    {
        var source = new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0902"),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.Compatibility,
            Message = "The shape ID is used twice.",
            Location = new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", Line: 12, Column: 5),
            Arguments = ImmutableArray.Create(KeyValuePair.Create("id", "4"), KeyValuePair.Create("line", "x"), KeyValuePair.Create("Not a name", "y")),
            ElementRef = "slide:257/shape:4",
            Occurrences = 2,
        };

        Finding finding = new[] { source }.ToFindings().Single();

        Assert.AreEqual("PS0902", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Level);
        Assert.AreEqual("slide:257/shape:4", finding.Refs.Single().ToString());
        Assert.AreEqual("/ppt/slides/slide1.xml", finding.PartNames.Single());
        Assert.AreEqual("category=compatibility;line=12;column=5;occurrences=2;id=4", Text(finding));
        Assert.IsEmpty((source with { ElementRef = "no ref", Location = null }).ToFinding().Refs);
    }

    [TestMethod]
    public void ModelFinding_IsAnErrorWithTheInvariantAsItsRule()
    {
        Finding finding = new[] { new ModelFinding("INV-DOM-3", "Two pages have one ID.", "Give one of them another ID.", [ElementRef.Deck]) }.ToFindings().Single();

        Assert.AreEqual("INV-DOM-3", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Error, finding.Level);
        Assert.AreEqual("Two pages have one ID. Give one of them another ID.", finding.Message);
        Assert.AreEqual(ElementRef.Deck, finding.Refs.Single());
    }

    [TestMethod]
    [Requirement("FR-AIX-014")]
    public void Finding_TextOfTheFileIsEscaped()
    {
        var finding = new Finding("PSL1", DiagnosticSeverity.Info, s_reversed, partNames: [s_reversed], properties: [new LintValue("name", s_reversed)]);

        Assert.AreEqual(@"a\u202Eb\u000A", finding.Message);
        Assert.AreEqual(@"a\u202Eb\u000A", finding.PartNames.Single());
        Assert.AreEqual(@"a\u202Eb\u000A", finding.Properties.Single().Text);
        Assert.AreEqual(@"PSL1 Info a\u202Eb\u000A: a\u202Eb\u000A", finding.ToString());
    }

    [TestMethod]
    public void Finding_RejectsWhatNoWriterCanUse()
    {
        LintValue value = new("count", 1);

        _ = Assert.ThrowsExactly<ArgumentException>(() => new Finding(" ", DiagnosticSeverity.Info, "a"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new Finding("PSL1", DiagnosticSeverity.Info, string.Empty));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Finding("PSL1", (DiagnosticSeverity)99, "a"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new Finding("PSL1", DiagnosticSeverity.Info, "a", refs: [null!]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new Finding("PSL1", DiagnosticSeverity.Info, "a", properties: [value, value]));
    }

    private static string Text(Finding finding)
    {
        return string.Join(';', finding.Properties.Select(static property => property.Name + "=" + property));
    }
}
