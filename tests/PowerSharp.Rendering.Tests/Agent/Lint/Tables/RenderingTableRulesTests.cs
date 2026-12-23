// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Lint.Tables;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Tables;

/// <summary>PSL1303, PSL1304 and PSL1307 (spec 13 section 12.5, FR-TBL-440). In the test font a character of 20 pt is 10 pt wide and a line 24 pt high.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-440")]
public sealed class RenderingTableRulesTests
{
    internal static LintFinding[] Findings(TableTestDeck deck, LintOptions? options = null)
    {
        var module = new RenderingLintModule(new NoMeasurement(), _ => TableLayoutRules.Create(deck.Fonts));
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(module).Build()).Lint(deck.Presentation, options);
        Assert.IsFalse(report.Notes.Any(static note => note.Kind == LintNoteKind.RuleFailed), string.Join("; ", report.Notes.Select(static note => note.Message)));
        return [.. report.Findings];
    }

    internal static void Apply(TableTestDeck deck, LintFinding finding)
    {
        var options = new ApplyOptions { Lint = false, Layout = new LayoutServices { TableFit = new TableFitService(deck.Fonts) } };
        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(deck.Presentation, [.. finding.SuggestedOps], options);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    [TestMethod]
    public void RowsThatGrowBelowTheSlide_AreReported()
    {
        using var deck = new TableTestDeck();
        double slide = deck.Presentation.SlideSize.Height.ToPoints();
        Table table = deck.Add([100], [40]);
        int lines = (int)((slide - 50 - 7.2) / 24);
        _ = TableTestDeck.Write(table[0, 0], string.Join('\n', Enumerable.Repeat("a", lines)));
        Assert.IsEmpty(Findings(deck));

        _ = TableTestDeck.Write(table[0, 0], string.Join('\n', Enumerable.Repeat("a", lines + 1)));

        LintFinding finding = Findings(deck).Single();
        Assert.AreEqual("PSL1303", finding.RuleId);
        Assert.AreEqual(ElementRef.Of(table), finding.Ref);
        Assert.AreEqual(TableAutoFitMode.ShrinkText, ((AutoFitTableOperation)finding.SuggestedOps.Single()).Mode);
    }

    [TestMethod]
    public void TextThatIsAsSmallAsShrinkingMakesIt_HasNoFix()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [40]);
        _ = TableTestDeck.Write(table[0, 0], string.Join('\n', Enumerable.Repeat("a", 100)), size: 10);

        LintFinding finding = Findings(deck).Single();

        Assert.AreEqual("PSL1303", finding.RuleId);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void ACharacterWiderThanItsCell_IsReportedOnTheCell()
    {
        using var deck = new TableTestDeck();
        // The cell has room for 11.6 points of text. Longer words break, so that only a character of 20 points does not fit.
        Table table = deck.Add([26, 200], [40]);
        _ = TableTestDeck.Write(table[0, 0], "aaa");
        Assert.IsEmpty(Findings(deck));

        _ = TableTestDeck.Write(table[0, 0], "a", size: 40);

        LintFinding finding = Findings(deck).Single();
        Assert.AreEqual("PSL1304", finding.RuleId);
        Assert.AreEqual(ElementRef.Of(table[0, 0]), finding.Ref);
        Assert.AreEqual(TableAutoFitMode.Columns, ((AutoFitTableOperation)finding.SuggestedOps.Single()).Mode);
    }

    [TestMethod]
    public void VerticalText_IsNotFixedByWiderColumns()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [40]);
        TableTestDeck.Write(table[0, 0], "aaaaaaaaaaaaaaaaaaaa").Format.Vertical = VerticalTextKind.Vertical;

        LintFinding finding = Findings(deck).Single();

        Assert.AreEqual("PSL1304", finding.RuleId);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void NarrowColumns_CountOnlyWithText()
    {
        using var deck = new TableTestDeck();
        // 21 points are below 0.3 inch, which is 21.6 points; 22 are not.
        Table table = deck.Add([21, 22, 200], [40]);
        _ = TableTestDeck.Write(table[0, 1], "a", size: 8);
        Assert.IsEmpty(Findings(deck));

        _ = TableTestDeck.Write(table[0, 0], "a", size: 8);

        LintFinding finding = Findings(deck).Single();
        Assert.AreEqual("PSL1307", finding.RuleId);
        Assert.AreEqual(ElementRef.Of(table), finding.Ref);
    }

    // The rules lay out tables themselves; the service only says that layout is there.
    private sealed class NoMeasurement : ILayoutMeasurement
    {
        public SlideMeasurement MeasureSlide(Slide slide, System.Threading.CancellationToken cancellationToken)
        {
            return new SlideMeasurement(default);
        }
    }
}
