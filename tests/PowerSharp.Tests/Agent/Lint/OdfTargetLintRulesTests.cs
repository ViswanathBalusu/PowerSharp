// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL2301 to PSL2303 for the OpenDocument formats among the target formats (T23.24.03, spec 23 section 12.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-504")]
public sealed class OdfTargetLintRulesTests
{
    private static readonly Rect2D s_box = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(12), Length.FromCentimeters(8));
    private static readonly LintOptions s_odp = new() { TargetFormats = [DocumentFormat.Odp] };

    [TestMethod]
    [DataRow("PSL2301", ChartType.Waterfall, ChartType.ClusteredColumn, false)]
    [DataRow("PSL2303", ChartType.Waterfall, ChartType.ClusteredColumn, true)]
    [DataRow("PSL2303", ChartType.Treemap, ChartType.ClusteredBar, true)]
    [DataRow("PSL2303", ChartType.Sunburst, ChartType.Doughnut, true)]
    [DataRow("PSL2303", ChartType.Histogram, ChartType.ClusteredColumn, true)]
    [DataRow("PSL2303", ChartType.Pareto, ChartType.ClusteredColumn, true)]
    [DataRow("PSL2303", ChartType.BoxAndWhisker, ChartType.ClusteredColumn, true)]
    [DataRow("PSL2303", ChartType.Funnel, ChartType.ClusteredBar, true)]
    [DataRow("PSL2303", ChartType.RegionMap, ChartType.ClusteredBar, true)]
    public void Rule_ReportsTheChartAndItsFixClearsIt(string rule, ChartType lost, ChartType kept, bool hasFix)
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = rule, Positive = () => Deck(lost), Negative = () => Deck(kept), Options = s_odp, SuggestsFix = hasFix });
    }

    [TestMethod]
    public void Psl2302_AThemeColor_IsReported()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2302",
            Positive = static () => ShapeDeck(ColorSpec.FromScheme(SchemeColor.Accent1)),
            Negative = WithFixedValues,
            Options = s_odp,
        });
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    public void EveryChart_IsAFindingOfItsOwnInEachFormat(DocumentFormat format)
    {
        using Presentation deck = Deck(ChartType.Waterfall);
        ChartFrame second = deck.Slides[0].Shapes.Shapes.AddChart(ChartType.Funnel, s_box);

        LintFinding[] findings = Run(deck, "PSL2303", format);

        Assert.HasCount(2, findings);
        Assert.AreEqual(ElementRef.Of(second), findings[1].Ref);
        Assert.Contains("funnel", findings[1].Message);
        Assert.AreEqual("clusteredBar", ((AddChartOperation)findings[1].SuggestedOps[0]).Type);
    }

    [TestMethod]
    public void WithoutAnOpenDocumentTarget_NothingIsReported()
    {
        using Presentation deck = Deck(ChartType.Waterfall);

        Assert.IsEmpty(Run(deck, "PSL2301"));
        Assert.IsEmpty(Run(deck, "PSL2303", DocumentFormat.Pptx, DocumentFormat.Potx));
    }

    [TestMethod]
    public void Psl2301_TheThresholdSaysFromWhichSeverity()
    {
        using Presentation deck = ShapeDeck(ColorSpec.FromScheme(SchemeColor.Accent1));
        LintOptions info = s_odp.WithRule("PSL2301", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["minSeverity"] = 0 } });

        Assert.IsEmpty(Run(deck, "PSL2301", DocumentFormat.Odp));
        LintFinding finding = new DeckLinter().Lint(deck, info).Findings.First(static found => found.RuleId == "PSL2301" && found.Message.Contains("PS2341", StringComparison.Ordinal));
        Assert.Contains("written as master pages", finding.Message);
    }

    [TestMethod]
    public void TwoTargets_AreOneFinding()
    {
        using Presentation deck = Deck(ChartType.Waterfall);

        Assert.HasCount(Run(deck, "PSL2301", DocumentFormat.Odp).Length, Run(deck, "PSL2301", DocumentFormat.Odp, DocumentFormat.Otp));
    }

    [TestMethod]
    public void UndefinedTarget_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new LintOptions { TargetFormats = [(DocumentFormat)999] }.Validate());
    }

    private static LintFinding[] Run(Presentation deck, string rule, params DocumentFormat[] formats)
    {
        return [.. new DeckLinter().Lint(deck, new LintOptions { TargetFormats = formats }).Findings.Where(finding => finding.RuleId == rule)];
    }

    private static Presentation Deck(ChartType type)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes.AddChart(type, s_box);
        return presentation;
    }

    // Every new deck has a master whose colors are those of the theme. An OpenDocument file has the values in their place, also after it is read again.
    private static Presentation WithFixedValues()
    {
        using var file = new MemoryStream();
        using (Presentation deck = ShapeDeck(ColorSpec.FromScheme(SchemeColor.Accent1)))
        {
            deck.Save(file, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Extensions = OdfExtensions.None } });
        }

        file.Position = 0;
        return Presentation.Load(file);
    }

    private static Presentation ShapeDeck(ColorSpec color)
    {
        var presentation = Presentation.Create();
        AutoShape shape = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box);
        shape.Format.Fill = new SolidFill(color);
        shape.Format.Line = new LineProperties { Fill = new NoFill() };
        return presentation;
    }
}
