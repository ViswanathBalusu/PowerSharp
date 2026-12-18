// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Formats.Ppt.Writer.Losses;

/// <summary>
/// Tests of the fill, line and geometry loss rules (T22.22.04, FR-PPT-355 to FR-PPT-357): per-stop opacity, the shade array, path gradients
/// without a binary type, gradient and custom-dash lines, and presets without an <c>MSOSPT</c> value. The rules read a scripted source, because the
/// shape model does not hold fills, lines or geometry yet; the expected codes, kinds, severities and the nearest dashes are written out by hand from
/// spec 22 sections 4.16, 5.4 and 6.3 and the dash table of spec 10 section 6.10.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-355")]
[Requirement("FR-PPT-356")]
[Requirement("FR-PPT-357")]
public sealed class FormattingLossRulesTests
{
    private const int Opaque = 100000;

    private static readonly string[] s_fillOrder = ["fill.gradient.alpha", "fill.gradient.stops", "fill.gradient.path"];

    /// <summary>A source whose answers a test sets per element.</summary>
    private sealed class ScriptedSource : IPptFormattingSource
    {
        internal Dictionary<object, PptGradientFacts> Fills { get; } = new(ReferenceEqualityComparer.Instance);

        internal Dictionary<object, PptLineFacts> Lines { get; } = new(ReferenceEqualityComparer.Instance);

        internal Dictionary<object, ShapeGeometry> Geometries { get; } = new(ReferenceEqualityComparer.Instance);

        public PptGradientFacts? GetFillGradient(object element)
        {
            return Fills.GetValueOrDefault(element);
        }

        public PptLineFacts? GetLine(Shape shape)
        {
            return Lines.GetValueOrDefault(shape);
        }

        public ShapeGeometry? GetGeometry(Shape shape)
        {
            return Geometries.GetValueOrDefault(shape);
        }
    }

    private static PptGradientFacts Linear(params int[] alphas)
    {
        var stops = new PptGradientStopFacts[alphas.Length];
        for (int i = 0; i < alphas.Length; i++)
        {
            stops[i] = new PptGradientStopFacts(alphas.Length == 1 ? 0 : (double)i / (alphas.Length - 1), alphas[i]);
        }

        return new PptGradientFacts(stops);
    }

    private static PptConversionPlan Plan(
        ScriptedSource source,
        Presentation presentation,
        ConversionLossPolicy policy = ConversionLossPolicy.ApproximateAndReport,
        int maxShadeStops = FormattingLossRules.DefaultMaxShadeStops)
    {
        var planner = new PptConversionPlanner([new FormattingLossRules(source, maxShadeStops)]);
        return planner.Plan(presentation, new PptSaveOptions { LossPolicy = policy }, DocumentFormat.Ppt);
    }

    private static (Presentation Deck, Slide Slide, TextShape Shape) NewShape()
    {
        Presentation deck = NewPresentation();
        Slide slide = AddSlide(deck);
        return (deck, slide, AddTextShape(slide, "shape"));
    }

    [TestMethod]
    public void PerStopOpacityBecomesTheOpacityOfTheFirstStop()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Fills[shape] = Linear(Opaque, 50000, 20000);

        IReadOnlyList<PptElementLoss> losses = Plan(source, deck).GetLosses(shape);

        Assert.HasCount(1, losses);
        ConversionLoss loss = losses[0].Loss;
        Assert.AreEqual("PS2242", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(LossSeverity.Minor, loss.Severity);
        Assert.AreEqual("fill.gradient.alpha", loss.Feature);
        Assert.AreEqual(1, loss.Occurrences);
        Assert.AreEqual(PptMapping.Approximate, losses[0].Mapping);
    }

    [TestMethod]
    public void AUniformOpacityOfAllStopsIsNoLoss()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Fills[shape] = Linear(50000, 50000, 50000);

        Assert.IsEmpty(Plan(source, deck).GetLosses(shape), "One opacity for the whole fill is the binary fillOpacity.");
    }

    [TestMethod]
    public void MoreStopsThanTheShadeArrayAreResampled()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Fills[shape] = Linear(Opaque, Opaque, Opaque, Opaque, Opaque);

        IReadOnlyList<PptElementLoss> losses = Plan(source, deck, maxShadeStops: 4).GetLosses(shape);

        Assert.HasCount(1, losses);
        Assert.AreEqual("PS2242", losses[0].Loss.Code);
        Assert.AreEqual("fill.gradient.stops", losses[0].Loss.Feature);
        Assert.AreEqual("resampled to 4 stops", losses[0].Loss.Action);

        source.Fills[shape] = Linear(Opaque, Opaque, Opaque, Opaque);
        Assert.IsEmpty(Plan(source, deck, maxShadeStops: 4).GetLosses(shape), "Four stops fill the array exactly.");
    }

    [TestMethod]
    public void ACirclePathGradientBecomesTheCenterRectanglePath()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Fills[shape] = Linear(Opaque, Opaque) with { PathShade = PptPathShade.Circle };

        IReadOnlyList<PptElementLoss> losses = Plan(source, deck).GetLosses(shape);

        Assert.HasCount(1, losses);
        Assert.AreEqual("PS2242", losses[0].Loss.Code);
        Assert.AreEqual(LossSeverity.Major, losses[0].Loss.Severity);
        Assert.AreEqual("fill.gradient.path", losses[0].Loss.Feature);
    }

    [TestMethod]
    public void RectanglePathAndShapePathGradientsHaveBinaryTypes()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Fills[shape] = Linear(Opaque, Opaque) with { PathShade = PptPathShade.Rectangle };
        Assert.IsEmpty(Plan(source, deck).GetLosses(shape), "msofillShadeCenter and msofillShadeTitle hold a rectangle path.");

        source.Fills[shape] = Linear(Opaque, Opaque) with { PathShade = PptPathShade.Shape };
        Assert.IsEmpty(Plan(source, deck).GetLosses(shape), "msofillShadeShape holds a shape path.");
    }

    [TestMethod]
    public void FillStepsAreReportedInTheOrderOfSpecSection63()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Fills[shape] = Linear(Opaque, 50000, Opaque, Opaque, Opaque) with { PathShade = PptPathShade.Circle };

        string[] features = [.. Plan(source, deck, maxShadeStops: 3).GetLosses(shape).Select(l => l.Loss.Feature)];

        CollectionAssert.AreEqual(s_fillOrder, features);
    }

    [TestMethod]
    public void APageBackgroundGradientIsPlannedAndItsLineAndGeometryAreIgnored()
    {
        (Presentation deck, Slide slide, _) = NewShape();
        var source = new ScriptedSource();
        source.Fills[slide] = Linear(Opaque, 10000);

        PptConversionPlan plan = Plan(source, deck);

        Assert.HasCount(1, plan.GetLosses(slide));
        Assert.AreEqual("fill.gradient.alpha", plan.GetLosses(slide)[0].Loss.Feature);
    }

    [TestMethod]
    public void AGradientLineBecomesASolidLineOfTheFirstStopColor()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Lines[shape] = new PptLineFacts(Gradient: Linear(Opaque, Opaque));

        IReadOnlyList<PptElementLoss> losses = Plan(source, deck).GetLosses(shape);

        Assert.HasCount(1, losses);
        ConversionLoss loss = losses[0].Loss;
        Assert.AreEqual("PS2243", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(LossSeverity.Major, loss.Severity);
        Assert.AreEqual("line.gradient", loss.Feature);
        Assert.AreEqual("solid line in the color of the first stop", loss.Action);
    }

    [TestMethod]
    public void ACustomDashBecomesTheNearestPresetDash()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Lines[shape] = new PptLineFacts(CustomDash: [new PptDashStopFacts(5, 1)]);

        IReadOnlyList<PptElementLoss> losses = Plan(source, deck).GetLosses(shape);

        Assert.HasCount(1, losses);
        Assert.AreEqual("PS2243", losses[0].Loss.Code);
        Assert.AreEqual(LossSeverity.Minor, losses[0].Loss.Severity);
        Assert.AreEqual("line.dash", losses[0].Loss.Feature);
        Assert.AreEqual("nearest preset dash (sysDash)", losses[0].Loss.Action, "Distances from (5, 1): sysDash 2, sysDot 4, dash 3, lgDash 5.");
    }

    [TestMethod]
    public void ACustomDashThatIsAPresetPatternOrEmptyIsNoLoss()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Lines[shape] = new PptLineFacts(CustomDash: [new PptDashStopFacts(8, 3), new PptDashStopFacts(1, 3), new PptDashStopFacts(1, 3)]);
        Assert.IsEmpty(Plan(source, deck).GetLosses(shape), "8,3,1,3,1,3 is lgDashDotDot.");

        source.Lines[shape] = new PptLineFacts(CustomDash: []);
        Assert.IsEmpty(Plan(source, deck).GetLosses(shape), "An empty custom dash is a solid line.");
    }

    [TestMethod]
    [DataRow(4.2, 2.9, 1.1, 3.1, "dashDot")]
    [DataRow(3.2, 0.9, 0.0, 0.0, "sysDash")]
    [DataRow(1.1, 1.2, 0.0, 0.0, "sysDot")]
    [DataRow(7.0, 4.0, 0.0, 0.0, "lgDash")]
    [DataRow(0.5, 4.0, 0.0, 0.0, "dot")]
    public void NearestPresetDashPicksTheClosestPattern(double d1, double s1, double d2, double s2, string expected)
    {
        PptDashStopFacts[] pattern = d2 == 0 && s2 == 0
            ? [new PptDashStopFacts(d1, s1)]
            : [new PptDashStopFacts(d1, s1), new PptDashStopFacts(d2, s2)];

        Assert.AreEqual(expected, FormattingLossRules.NearestPresetDash(pattern));
    }

    [TestMethod]
    public void APresetWithoutABinaryTypeIsWrittenAsCustomGeometry()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Geometries[shape] = PresetGeometry.Create(PresetShape.Pie).WithAdjustment("adj1", 1000);

        IReadOnlyList<PptElementLoss> losses = Plan(source, deck).GetLosses(shape);

        Assert.HasCount(1, losses);
        ConversionLoss loss = losses[0].Loss;
        Assert.AreEqual("PS2251", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(LossSeverity.Info, loss.Severity);
        Assert.AreEqual("geometry.preset", loss.Feature);
        Assert.AreEqual("written as custom geometry (pie)", loss.Action);
        Assert.AreEqual(PptMapping.Approximate, losses[0].Mapping);
    }

    [TestMethod]
    [DataRow(PresetShape.Rectangle)]
    [DataRow(PresetShape.RoundRectangle)]
    [DataRow(PresetShape.Star5)]
    [DataRow(PresetShape.FlowChartProcess)]
    [DataRow(PresetShape.ActionButtonHome)]
    [DataRow(PresetShape.StraightConnector1)]
    [DataRow(PresetShape.Unknown)]
    public void PresetsWithABinaryTypeOrNoMeaningPlanNothing(PresetShape preset)
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Geometries[shape] = PresetGeometry.Create(preset);

        Assert.IsEmpty(Plan(source, deck).GetLosses(shape));
    }

    [TestMethod]
    [DataRow(PresetShape.Pie)]
    [DataRow(PresetShape.Chord)]
    [DataRow(PresetShape.Frame)]
    [DataRow(PresetShape.Heptagon)]
    [DataRow(PresetShape.LineInverse)]
    [DataRow(PresetShape.Star6)]
    public void PresetsWithoutAnMsosptRowAreCustomGeometry(PresetShape preset)
    {
        Assert.IsFalse(FormattingLossRules.HasBinaryShapeType(preset));
    }

    [TestMethod]
    public void TheBinaryPresetsAreTheExactRowsOfTheShapeTypeTable()
    {
        // Counted from spec 22 section 5.4: 13 + 7 + 9 + 12 + 13 + 10 + 7 + 16 + 8 + 7 = 102 named rows without the approximate ones, 29 flow charts
        // (the 27 of values 109 to 135, the alternate process 176 and the offpage connector 177) and 12 action buttons.
        PresetShape[] all = [.. Enum.GetValues<PresetShape>().Where(p => p != PresetShape.Unknown)];
        string[] exact = [.. all.Where(FormattingLossRules.HasBinaryShapeType).Select(PresetShapeTokens.ToToken)];

        Assert.HasCount(143, exact);
        Assert.AreEqual(29, exact.Count(t => t.StartsWith("flowChart", StringComparison.Ordinal)));
        Assert.AreEqual(12, exact.Count(t => t.StartsWith("actionButton", StringComparison.Ordinal)));
        Assert.IsFalse(exact.Contains("notchedCircularArrow"), "Approximate rows are never used in reverse (SR-PPT-041).");
        Assert.IsFalse(exact.Contains("pie"));
    }

    [TestMethod]
    public void DropAndReportOmitsTheApproximationsButKeepsTheCustomGeometryNote()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Fills[shape] = Linear(Opaque, 50000);
        source.Lines[shape] = new PptLineFacts(Gradient: Linear(Opaque, Opaque));
        source.Geometries[shape] = PresetGeometry.Create(PresetShape.Pie);

        PptConversionPlan plan = Plan(source, deck, ConversionLossPolicy.DropAndReport);

        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "fill.gradient.alpha"));
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "line.gradient"));
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(shape, "geometry.preset"), "An information-level note is never an omission.");
        Assert.AreEqual(PptMapping.Exact, plan.GetMapping(shape, "line.dash"));
    }

    [TestMethod]
    public void FailStopsAtTheFirstFillLossAndNotAtTheCustomGeometryNote()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var source = new ScriptedSource();
        source.Geometries[shape] = PresetGeometry.Create(PresetShape.Pie);
        Assert.IsNull(Plan(source, deck, ConversionLossPolicy.Fail).Failure, "PS2251 is information.");

        source.Fills[shape] = Linear(Opaque, 50000);
        PptConversionPlan plan = Plan(source, deck, ConversionLossPolicy.Fail);

        Assert.IsNotNull(plan.Failure);
        Assert.AreEqual("PS2242", plan.Failure.Loss.Code);
    }

    [TestMethod]
    public void NoSourceMeansNoLossesAndBadArgumentsAreRefused()
    {
        (Presentation deck, _, TextShape shape) = NewShape();
        var planner = new PptConversionPlanner([new FormattingLossRules(PptNoFormattingSource.Instance)]);

        PptConversionPlan plan = planner.Plan(deck, new PptSaveOptions(), DocumentFormat.Ppt);

        Assert.IsEmpty(plan.GetLosses(shape));
        Assert.IsEmpty(plan.Report.Losses);
        Assert.ThrowsExactly<ArgumentNullException>(() => new FormattingLossRules(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FormattingLossRules(PptNoFormattingSource.Instance, 1));
    }
}
