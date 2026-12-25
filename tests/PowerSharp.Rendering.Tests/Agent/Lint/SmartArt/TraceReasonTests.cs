// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint.SmartArt;

/// <summary>PSL1804 and PSL1805 quote the font step of the layout (T18.32.06, FR-SMA-283).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-283")]
public sealed class TraceReasonTests
{
    [TestMethod]
    public void Findings_QuoteTheFontStep()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(2), Length.FromInches(1));
        var text = new SmartArtNodeSpec(string.Join(' ', Enumerable.Repeat("several words of text", 40)));
        _ = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [text, text, text] });
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(new UnusedMeasurement())).Build());

        LintFinding[] findings = [.. linter.Lint(presentation).Findings.Where(static finding => finding.RuleId is "PSL1804" or "PSL1805")];

        Assert.IsNotEmpty(findings);
        foreach (LintFinding finding in findings)
        {
            Assert.Contains("Layout: font size ", finding.Message);
            Assert.Contains(", at layoutNode[@name=", finding.Message);
        }
    }

    private sealed class UnusedMeasurement : ILayoutMeasurement
    {
        public SlideMeasurement MeasureSlide(Slide slide, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("The SmartArt rules ask the SmartArt layout engine.");
        }
    }
}
