// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL2201 to PSL2203 for the formats of PowerPoint 97 to 2003 among the target formats (T22.25.04, spec 22 section 12.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-504")]
public sealed class PptTargetLintRulesTests
{
    private static readonly Rect2D s_box = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(12), Length.FromCentimeters(8));
    private static readonly LintOptions s_ppt = new() { TargetFormats = [DocumentFormat.Ppt] };
    private static readonly byte[] s_wave = [0x52, 0x49, 0x46, 0x46, 4, 0, 0, 0, 0x57, 0x41, 0x56, 0x45];

    [TestMethod]
    public void Psl2201_AChart_IsReportedWithWhatIsWritten()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2201", Positive = ChartDeck, Negative = static () => TextDeck(0), Options = s_ppt });

        using Presentation deck = ChartDeck();
        LintFinding finding = Run(deck, "PSL2201", s_ppt).Single();
        Assert.AreEqual(ElementRef.Of(deck.Slides[0].Shapes.Shapes[^1]), finding.Ref);
        Assert.Contains("PS2245", finding.Message);
    }

    [TestMethod]
    public void Psl2202_ADeepParagraph_IsReportedWithTheCount()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2202", Positive = static () => TextDeck(5), Negative = static () => TextDeck(4), Options = s_ppt });

        using Presentation deck = TextDeck(5);
        Assert.Contains("2 paragraphs", Run(deck, "PSL2202", s_ppt).Single().Message);
        Assert.IsEmpty(Run(deck, "PSL2202", s_ppt.WithRule("PSL2202", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["minParagraphs"] = 3 } })));
    }

    [TestMethod]
    public void Psl2203_AVideo_IsReportedAndAWaveIsNot()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2203", Positive = static () => MediaDeck(isVideo: true), Negative = static () => MediaDeck(isVideo: false), Options = s_ppt });
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pps)]
    [DataRow(DocumentFormat.Pot)]
    public void EachFormat_RunsTheRules(DocumentFormat format)
    {
        using Presentation deck = ChartDeck();

        Assert.HasCount(1, Run(deck, "PSL2201", new LintOptions { TargetFormats = [DocumentFormat.Odp, format] }));
    }

    [TestMethod]
    public void WithoutATargetOfTheseFormats_NothingIsReported()
    {
        using Presentation deck = ChartDeck();

        Assert.IsEmpty(Run(deck, "PSL2201", new LintOptions()));
        Assert.IsEmpty(Run(deck, "PSL2201", new LintOptions { TargetFormats = [DocumentFormat.Odp, DocumentFormat.Pptx] }));
        Assert.HasCount(1, Run(deck, "PSL2201", new LintOptions { TargetFormats = [DocumentFormat.Ppt, DocumentFormat.Pps] }));
    }

    [TestMethod]
    public void Psl2201_TheThresholdSaysFromWhichSeverity()
    {
        using Presentation deck = TextDeck(5);

        Assert.IsEmpty(Run(deck, "PSL2201", s_ppt));
        Assert.IsNotEmpty(Run(deck, "PSL2201", s_ppt.WithRule("PSL2201", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["minSeverity"] = 0 } })));
    }

    private static LintFinding[] Run(Presentation deck, string rule, LintOptions options)
    {
        return [.. new DeckLinter().Lint(deck, options).Findings.Where(finding => finding.RuleId == rule)];
    }

    private static Presentation ChartDeck()
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, s_box);
        return presentation;
    }

    private static Presentation TextDeck(int level)
    {
        var presentation = Presentation.Create();
        AutoShape shape = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box, "one\ntwo\nthree");
        shape.TextBody!.Paragraphs[1].Properties.Level = level;
        shape.TextBody!.Paragraphs[2].Properties.Level = level;
        return presentation;
    }

    private static Presentation MediaDeck(bool isVideo)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
        _ = isVideo ? slide.Shapes.Shapes.AddVideo(new byte[] { 0, 0, 0, 16, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32, 0, 0, 0, 0 }, s_box, "video/mp4") : (MediaFrame)slide.Shapes.Shapes.AddAudio(s_wave, s_box, "audio/wav");
        return presentation;
    }
}
