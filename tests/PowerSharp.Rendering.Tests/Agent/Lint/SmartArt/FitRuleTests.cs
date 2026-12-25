// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint.SmartArt;

/// <summary>PSL1804 and PSL1805 (T18.26.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-330")]
[Requirement("FR-SMA-331")]
[Requirement("FR-SMA-332")]
public sealed class FitRuleTests
{
    [TestMethod]
    public void ShortTextInALargeFrame_IsNotReported()
    {
        using Presentation presentation = Deck(6, 4, "Plan", "Build");

        Assert.IsEmpty(Findings(presentation, "PSL1804"));
        Assert.IsEmpty(Findings(presentation, "PSL1805"));
    }

    [TestMethod]
    public void TextFittedBelowTheMinimum_IsReported_AndALargerFrameHelps()
    {
        string text = string.Join(' ', Enumerable.Repeat("several words of text", 6));
        using Presentation presentation = Deck(3, 2, text, text, text);
        LintFinding[] before = Findings(presentation, "PSL1804");
        Assert.IsNotEmpty(before);
        double smallest = before.Min(static finding => finding.Values[0].Number!.Value);

        for (int i = 0; i < 8 && Findings(presentation, "PSL1804") is [var finding, ..]; i++)
        {
            ApplyResult result = presentation.Apply([.. finding.SuggestedOps], ApplyOptions.Default);
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        LintFinding[] after = Findings(presentation, "PSL1804");
        Assert.IsTrue(after.Length < before.Length || after.Min(static finding => finding.Values[0].Number!.Value) > smallest);
    }

    [TestMethod]
    public void TextThatOverflows_IsReportedWithItsPoints()
    {
        string text = string.Join(' ', Enumerable.Repeat("several words of text", 40));
        using Presentation presentation = Deck(2, 1, text, text, text);

        LintFinding[] findings = Findings(presentation, "PSL1805");

        Assert.IsNotEmpty(findings);
        Assert.IsTrue(findings[0].SuggestedOps.Count > 0);
    }

    [TestMethod]
    public void WithoutLayout_TheRulesDoNotRun()
    {
        using Presentation presentation = Deck(2, 1, string.Join(' ', Enumerable.Repeat("word", 200)));

        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build()).Lint(presentation);

        Assert.IsFalse(report.Findings.Any(static finding => finding.RuleId is "PSL1804" or "PSL1805"));
    }

    private static Presentation Deck(int width, int height, params string[] texts)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(width), Length.FromInches(height));
        _ = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [.. texts.Select(static text => new SmartArtNodeSpec(text))] });
        return presentation;
    }

    private static LintFinding[] Findings(Presentation presentation, string rule)
    {
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(new UnusedMeasurement())).Build());
        return [.. linter.Lint(presentation).Findings.Where(finding => finding.RuleId == rule)];
    }

    private sealed class UnusedMeasurement : ILayoutMeasurement
    {
        public SlideMeasurement MeasureSlide(Slide slide, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("The SmartArt rules ask the SmartArt layout engine.");
        }
    }
}
