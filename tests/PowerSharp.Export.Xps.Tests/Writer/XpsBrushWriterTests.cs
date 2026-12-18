// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the brushes of a <c>Path</c> (T28.04.01, FR-XPS-040, FR-XPS-041, FR-XPS-042, FR-XPS-048, SR-XPS-013, SR-XPS-021): the color text, what a paint becomes, and the golden
/// markup of linear and radial gradient brushes.
/// </summary>
/// <remarks>
/// The expected markup is written by hand from the grammar of ECMA-388 (<c>LinearGradientBrush</c> and <c>RadialGradientBrush</c> with the property element
/// <c>*.GradientStops</c> of <c>GradientStop</c> elements, and <c>Path.Fill</c> or <c>Path.Stroke</c> around the brush) and from the stop rules of FR-XPS-048. A page is
/// shown as a compact tree, <c>Name[a=v;b=w](children)</c>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsBrushWriterTests
{
    private const string MsXpsNamespace = "http://schemas.microsoft.com/xps/2005/06";

    private const string SquareData = "Data=F1 M 0,0 L 10,0 L 10,10 L 0,10 Z";

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    private static readonly ColorF s_clear = new(0f, 0f, 0f, 0f);

    private static GradientStops RedBlue()
    {
        return GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
    }

    private static Path Square()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .LineTo(new Vector2(10f, 0f))
            .LineTo(new Vector2(10f, 10f))
            .LineTo(new Vector2(0f, 10f))
            .Close()
            .ToPath();
    }

    private static LinearGradientPaint Linear(
        GradientStops stops,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        Matrix3x2? transform = null)
    {
        return new LinearGradientPaint(new PointF(0f, 0f), new PointF(100f, 0f), stops, extend, space, transform: transform);
    }

    private static RadialGradientPaint Radial(
        GradientStops stops,
        PointF? focal = null,
        float focalRadius = 0f,
        float radius = 40f,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        Matrix3x2? transform = null)
    {
        return new RadialGradientPaint(focal ?? new PointF(50f, 50f), focalRadius, new PointF(50f, 50f), radius, stops, extend, space, transform: transform);
    }

    private static string Tree(XElement element)
    {
        Assert.AreEqual(MsXpsNamespace, element.Name.NamespaceName);
        var text = new StringBuilder(element.Name.LocalName);
        if (element.HasAttributes)
        {
            _ = text.Append('[').AppendJoin(';', element.Attributes().Select(static a => a.Name.LocalName + "=" + a.Value)).Append(']');
        }

        if (element.HasElements)
        {
            _ = text.Append('(').Append(string.Concat(element.Elements().Select(Tree))).Append(')');
        }

        return text.ToString();
    }

    // The elements that the action wrote into the root canvas, as a tree.
    private static string Written(Action<FixedPageWriter> write)
    {
        using var stream = new MemoryStream();
        using (var page = FixedPageWriter.Begin(XpsVariant.MsXps, 960d, 540d, null, null, stream))
        {
            write(page);
            page.Complete();
        }

        XElement root = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Root!.Elements().Single();
        return string.Concat(root.Elements().Select(Tree));
    }

    private static string FillOf(Paint paint)
    {
        return Written(page => Assert.IsTrue(XpsPathWriter.WriteFill(page, Square(), FillRule.NonZero, XpsBrushWriter.Prepare(paint))));
    }

    private static string Stops(params (string Color, string Offset)[] stops)
    {
        return string.Concat(stops.Select(static s => "GradientStop[Color=" + s.Color + ";Offset=" + s.Offset + "]"));
    }

    // The whole Path of a fill with a LinearGradientBrush from (0,0) to (100,0).
    private static string LinearPath(string attributes, string stops)
    {
        return "Path[" + SquareData + "](Path.Fill(LinearGradientBrush[" + attributes + "](LinearGradientBrush.GradientStops(" + stops + "))))";
    }

    // ------------------------------------------------------------------ solid colors

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void FormatColor_OmitsTheAlphaWhenOpaque_AndUsesUpperCase()
    {
        Assert.AreEqual("#FF0000", XpsBrushWriter.FormatColor(s_red));
        Assert.AreEqual("#0A1B2C", XpsBrushWriter.FormatColor(ColorFExtensions.FromRgba8(new Rgba32(0x0A, 0x1B, 0x2C, 0xFF))));
        Assert.AreEqual("#000000", XpsBrushWriter.FormatColor(new ColorF(0f, 0f, 0f, 1f)));
        Assert.AreEqual("#FFFFFF", XpsBrushWriter.FormatColor(new ColorF(1f, 1f, 1f, 1f)));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void FormatColor_PutsTheAlphaFirst_WhenNotOpaque()
    {
        Assert.AreEqual("#80123456", XpsBrushWriter.FormatColor(ColorFExtensions.FromRgba8(new Rgba32(0x12, 0x34, 0x56, 0x80))));
        Assert.AreEqual("#01FEDCBA", XpsBrushWriter.FormatColor(ColorFExtensions.FromRgba8(new Rgba32(0xFE, 0xDC, 0xBA, 0x01))));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void FormatColor_ClampsComponentsToEightBits_SoNoScRgbIsNeeded()
    {
        Assert.AreEqual("#FF0000", XpsBrushWriter.FormatColor(new ColorF(3f, -1f, float.NaN, 1f)));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void IsVisible_IsFalseOnlyForAnAlphaOfZeroAtEightBits()
    {
        Assert.IsFalse(XpsBrushWriter.IsVisible(new ColorF(1f, 0f, 0f, 0f)));
        Assert.IsFalse(XpsBrushWriter.IsVisible(new ColorF(1f, 0f, 0f, 0.001f)), "An alpha of 0.001 quantizes to 0 at 8 bits: nothing would be drawn.");
        Assert.IsTrue(XpsBrushWriter.IsVisible(new ColorF(1f, 0f, 0f, 0.01f)));
        Assert.IsTrue(XpsBrushWriter.IsVisible(s_red));
    }

    // ------------------------------------------------------------------ the plan

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void Plan_OfASolidPaint_IsItsColorOrNothing()
    {
        XpsBrushPlan visible = XpsBrushWriter.Plan(new SolidPaint(s_red));
        Assert.AreEqual(XpsBrushOutcome.Solid, visible.Outcome);
        Assert.AreEqual(s_red, visible.Color);
        Assert.AreEqual(XpsBrushOutcome.Nothing, XpsBrushWriter.Plan(new SolidPaint(new ColorF(1f, 0f, 0f, 0.001f))).Outcome);
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void Plan_OfALinearGradient_IsAGradientOnlyWhenItHasAnAxisAndStopsThatShow()
    {
        Assert.AreEqual(XpsBrushOutcome.Gradient, XpsBrushWriter.Plan(Linear(RedBlue())).Outcome);

        // One stop is that color; the point axis paints the last stop (as the reference evaluator does).
        XpsBrushPlan single = XpsBrushWriter.Plan(Linear(GradientStops.Solid(s_blue)));
        Assert.AreEqual(XpsBrushOutcome.Solid, single.Outcome);
        Assert.AreEqual(s_blue, single.Color);
        var point = new LinearGradientPaint(new PointF(5f, 5f), new PointF(5f, 5f), RedBlue());
        XpsBrushPlan axis = XpsBrushWriter.Plan(point);
        Assert.AreEqual(XpsBrushOutcome.Solid, axis.Outcome);
        Assert.AreEqual(s_blue, axis.Color);

        // Transparent at 8 bits everywhere, or a transform that cannot be inverted: nothing is drawn (FR-DLS-037).
        Assert.AreEqual(XpsBrushOutcome.Nothing, XpsBrushWriter.Plan(Linear(GradientStops.Create([new GradientStop(0f, s_clear), new GradientStop(1f, new ColorF(0f, 1f, 0f, 0.001f))]))).Outcome);
        Assert.AreEqual(XpsBrushOutcome.Nothing, XpsBrushWriter.Plan(Linear(RedBlue(), transform: new Matrix3x2(1f, 2f, 2f, 4f, 0f, 0f))).Outcome);
    }

    [TestMethod]
    [Requirement("FR-XPS-042")]
    public void Plan_OfARadialGradient_IsAGradientWithFocalRadiusZeroAndTheFocalPointInside()
    {
        Assert.AreEqual(XpsBrushOutcome.Gradient, XpsBrushWriter.Plan(Radial(RedBlue())).Outcome);
        Assert.AreEqual(XpsBrushOutcome.Gradient, XpsBrushWriter.Plan(Radial(RedBlue(), focal: new PointF(60f, 50f))).Outcome);
        Assert.AreEqual(XpsBrushOutcome.Gradient, XpsBrushWriter.Plan(Radial(RedBlue(), focal: new PointF(89f, 50f))).Outcome, "39 from the center of a circle of 40.");
    }

    [TestMethod]
    [Requirement("FR-XPS-042")]
    public void Plan_OfARadialGradientXpsCannotDraw_IsAnIsland()
    {
        Assert.AreEqual(XpsBrushOutcome.Island, XpsBrushWriter.Plan(Radial(RedBlue(), focalRadius: 5f)).Outcome, "A focal radius.");
        Assert.AreEqual(XpsBrushOutcome.Island, XpsBrushWriter.Plan(Radial(RedBlue(), focal: new PointF(100f, 50f))).Outcome, "The focal point lies outside the circle.");
        Assert.AreEqual(XpsBrushOutcome.Island, XpsBrushWriter.Plan(Radial(RedBlue(), focal: new PointF(90f, 50f))).Outcome, "The focal point lies on the circle: not strictly inside.");
        var point = new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(10f, 0f), 0f, RedBlue());
        Assert.AreEqual(XpsBrushOutcome.Island, XpsBrushWriter.Plan(point).Outcome, "An end radius of zero never holds the focal point strictly inside.");
        var coneInto = new RadialGradientPaint(new PointF(50f, 50f), 20f, new PointF(50f, 50f), 40f, RedBlue());
        Assert.AreEqual(XpsBrushOutcome.Island, XpsBrushWriter.Plan(coneInto).Outcome, "A ring is not a RadialGradientBrush.");
    }

    [TestMethod]
    [Requirement("FR-XPS-042")]
    public void Plan_OfAnIslandWhoseStopsAreInvisible_IsNothing_AndEqualCirclesCarryNoDirection()
    {
        var clear = GradientStops.Create([new GradientStop(0f, s_clear), new GradientStop(1f, s_clear)]);
        Assert.AreEqual(XpsBrushOutcome.Nothing, XpsBrushWriter.Plan(Radial(clear, focalRadius: 5f)).Outcome);

        var samePoint = new RadialGradientPaint(new PointF(3f, 3f), 0f, new PointF(3f, 3f), 0f, RedBlue());
        XpsBrushPlan point = XpsBrushWriter.Plan(samePoint);
        Assert.AreEqual(XpsBrushOutcome.Solid, point.Outcome, "Equal circles with radius zero: the last stop everywhere.");
        Assert.AreEqual(s_blue, point.Color);
        var sameCircle = new RadialGradientPaint(new PointF(3f, 3f), 8f, new PointF(3f, 3f), 8f, RedBlue());
        Assert.AreEqual(XpsBrushOutcome.Nothing, XpsBrushWriter.Plan(sameCircle).Outcome, "Equal circles with a radius: nothing is painted.");
    }

    [TestMethod]
    public void Plan_AndPrepare_RejectWhatTheyDoNotWrite()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsBrushWriter.Plan(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsBrushWriter.Prepare(null!));
        var sweep = new SweepGradientPaint(new PointF(0f, 0f), 0f, 1f, RedBlue());
        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsBrushWriter.Plan(sweep));
        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsBrushWriter.Prepare(new SolidPaint(s_red)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsBrushWriter.Prepare(Radial(RedBlue(), focalRadius: 1f)));
    }

    // ------------------------------------------------------------------ linear gradients

    [TestMethod]
    [Requirement("FR-XPS-041")]
    [Requirement("SR-XPS-013")]
    public void ALinearGradientFill_IsAPathWithAPropertyElementBrush()
    {
        Assert.AreEqual(
            LinearPath(
                "ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Pad;MappingMode=Absolute;StartPoint=0,0;EndPoint=100,0",
                Stops(("#FF0000", "0"), ("#0000FF", "1"))),
            FillOf(Linear(RedBlue())));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    [Requirement("SR-XPS-021")]
    public void TheExtendModeAndTheSpace_MapToSpreadMethodAndColorInterpolationMode()
    {
        (ExtendMode Extend, string Spread)[] extends = [(ExtendMode.Pad, "Pad"), (ExtendMode.Repeat, "Repeat"), (ExtendMode.Reflect, "Reflect")];
        foreach ((ExtendMode extend, string spread) in extends)
        {
            Assert.AreEqual(spread, XpsBrushWriter.SpreadMethod(extend));
            Assert.Contains(";SpreadMethod=" + spread + ";", FillOf(Linear(RedBlue(), extend)));
        }

        Assert.AreEqual("SRgbLinearInterpolation", XpsBrushWriter.InterpolationMode(GradientSpace.Srgb));
        Assert.AreEqual("ScRgbLinearInterpolation", XpsBrushWriter.InterpolationMode(GradientSpace.LinearSrgb));
        Assert.Contains("[ColorInterpolationMode=ScRgbLinearInterpolation;", FillOf(Linear(RedBlue(), space: GradientSpace.LinearSrgb)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsBrushWriter.SpreadMethod((ExtendMode)99));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsBrushWriter.InterpolationMode((GradientSpace)99));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    [Requirement("SR-XPS-023")]
    public void ThePaintTransform_IsTheTransformAttribute_AsItIs_AndTheIdentityIsLeftOut()
    {
        string markup = FillOf(Linear(RedBlue(), transform: new Matrix3x2(2f, 0f, 0.5f, 2f, 5f, 6.25f)));

        Assert.AreEqual(
            LinearPath(
                "ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Pad;MappingMode=Absolute;StartPoint=0,0;EndPoint=100,0;Transform=2,0,0.5,2,5,6.25",
                Stops(("#FF0000", "0"), ("#0000FF", "1"))),
            markup);
        Assert.DoesNotContain("Transform", FillOf(Linear(RedBlue(), transform: Matrix3x2.Identity)));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void StopAlpha_IsPartOfTheStopColor_SoNoMaskIsNeeded()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, ColorFExtensions.FromRgba8(new Rgba32(0x10, 0x20, 0x30, 0x80))),
            new GradientStop(1f, ColorFExtensions.FromRgba8(new Rgba32(0xFF, 0x00, 0x00, 0x00))),
        ]);

        Assert.AreEqual(
            LinearPath(
                "ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Pad;MappingMode=Absolute;StartPoint=0,0;EndPoint=100,0",
                Stops(("#80102030", "0"), ("#00FF0000", "1"))),
            FillOf(Linear(stops)));
    }

    [TestMethod]
    [Requirement("FR-XPS-048")]
    public void Stops_AreSortedAndPaddedToZeroAndOne()
    {
        // Given out of order; the display list sorts them. The first stop is at 0.25 and the last at 0.75, so a stop of each neighbour color is added at 0 and at 1.
        var stops = GradientStops.Create([new GradientStop(0.75f, s_blue), new GradientStop(0.25f, s_red)]);

        Assert.AreEqual(
            LinearPath(
                "ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Pad;MappingMode=Absolute;StartPoint=0,0;EndPoint=100,0",
                Stops(("#FF0000", "0"), ("#FF0000", "0.25"), ("#0000FF", "0.75"), ("#0000FF", "1"))),
            FillOf(Linear(stops)));
    }

    [TestMethod]
    [Requirement("FR-XPS-048")]
    public void Stops_OutsideTheRange_AreClampedByTheDisplayList_AndNeedNoPadding()
    {
        var stops = GradientStops.Create([new GradientStop(-3f, s_red), new GradientStop(7f, s_blue)]);

        Assert.Contains(Stops(("#FF0000", "0"), ("#0000FF", "1")), FillOf(Linear(stops)));
        Assert.AreEqual(2, XpsBrushWriter.Prepare(Linear(stops)).Stops.Count, "Stops at 0 and 1 are not padded again.");
    }

    [TestMethod]
    [Requirement("FR-XPS-048")]
    public void StopsAtTheSameOffset_StayInOrder_ForAHardEdge()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, s_red),
            new GradientStop(0.5f, s_red),
            new GradientStop(0.5f, s_blue),
            new GradientStop(1f, s_blue),
        ]);

        Assert.Contains(
            Stops(("#FF0000", "0"), ("#FF0000", "0.5"), ("#0000FF", "0.5"), ("#0000FF", "1")),
            FillOf(Linear(stops)));
    }

    [TestMethod]
    [Requirement("FR-XPS-048")]
    public void Offsets_HaveSixFractionalDigits_AndNeverLoseTheOrder()
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, s_red),
            new GradientStop(1f / 3f, s_blue),
            new GradientStop(1f / 3f, s_red),
            new GradientStop(1f, s_blue),
        ]);

        Assert.Contains(
            Stops(("#FF0000", "0"), ("#0000FF", "0.333333"), ("#FF0000", "0.333333"), ("#0000FF", "1")),
            FillOf(Linear(stops)));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void Points_AreRoundedToATenThousandth()
    {
        var paint = new LinearGradientPaint(new PointF(1.23456f, -0.00004f), new PointF(10f, 20.5f), RedBlue());

        Assert.Contains("StartPoint=1.2346,0;EndPoint=10,20.5", FillOf(paint));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    [Requirement("SR-XPS-013")]
    public void ALinearGradientStroke_PutsTheBrushInPathStrokeAfterTheStrokeAttributes()
    {
        string markup = Written(page => Assert.IsTrue(
            XpsPathWriter.WriteStroke(page, Square(), new StrokeStyle(2f), XpsBrushWriter.Prepare(Linear(RedBlue(), ExtendMode.Reflect)))));

        Assert.AreEqual(
            "Path[" + SquareData + ";StrokeEndLineCap=Flat;StrokeStartLineCap=Flat;StrokeLineJoin=Miter;StrokeMiterLimit=10;StrokeThickness=2]"
            + "(Path.Stroke(LinearGradientBrush[ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Reflect;MappingMode=Absolute;StartPoint=0,0;EndPoint=100,0]"
            + "(LinearGradientBrush.GradientStops(" + Stops(("#FF0000", "0"), ("#0000FF", "1")) + "))))",
            markup);
    }

    // ------------------------------------------------------------------ radial gradients

    [TestMethod]
    [Requirement("FR-XPS-042")]
    [Requirement("SR-XPS-013")]
    public void ARadialGradient_IsARadialGradientBrushWithCenterOriginAndRadii()
    {
        string markup = FillOf(Radial(RedBlue(), focal: new PointF(60f, 45f), extend: ExtendMode.Repeat, space: GradientSpace.LinearSrgb));

        Assert.AreEqual(
            "Path[" + SquareData + "](Path.Fill(RadialGradientBrush[ColorInterpolationMode=ScRgbLinearInterpolation;SpreadMethod=Repeat;MappingMode=Absolute;"
            + "Center=50,50;GradientOrigin=60,45;RadiusX=40;RadiusY=40]"
            + "(RadialGradientBrush.GradientStops(" + Stops(("#FF0000", "0"), ("#0000FF", "1")) + "))))",
            markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-042")]
    [Requirement("SR-XPS-023")]
    public void ARadialGradient_CarriesItsTransformAndPaddedStops()
    {
        var stops = GradientStops.Create([new GradientStop(0.5f, s_red), new GradientStop(0.5f, s_blue)]);

        string markup = FillOf(Radial(stops, transform: Matrix3x2.CreateScale(2f, 3f)));

        Assert.AreEqual(
            "Path[" + SquareData + "](Path.Fill(RadialGradientBrush[ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Pad;MappingMode=Absolute;"
            + "Center=50,50;GradientOrigin=50,50;RadiusX=40;RadiusY=40;Transform=2,0,0,3,0,0]"
            + "(RadialGradientBrush.GradientStops(" + Stops(("#FF0000", "0"), ("#FF0000", "0.5"), ("#0000FF", "0.5"), ("#0000FF", "1")) + "))))",
            markup);
    }

    // ------------------------------------------------------------------ the page

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void AGradientFill_WritesNothing_ForAnEmptyPath()
    {
        XpsGradientBrush brush = XpsBrushWriter.Prepare(Linear(RedBlue()));

        Assert.AreEqual(string.Empty, Written(page => Assert.IsFalse(XpsPathWriter.WriteFill(page, Path.Empty, FillRule.NonZero, brush))));
        Assert.AreEqual(string.Empty, Written(page => Assert.IsFalse(XpsPathWriter.WriteStroke(page, Path.Empty, new StrokeStyle(1f), brush))));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void APaintWithACoordinateThatCannotBeWritten_FailsBeforeAnElementStarts()
    {
        var paint = new LinearGradientPaint(new PointF(0f, 0f), new PointF(2e9f, 0f), RedBlue());

        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsBrushWriter.Prepare(paint));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void TheBrushIsReadableAsXml_WithTheGradientStopsAsAChild()
    {
        XpsGradientBrush brush = XpsBrushWriter.Prepare(Linear(RedBlue()));

        Assert.AreEqual("LinearGradientBrush", brush.Element);
        Assert.AreEqual(2, brush.Stops.Count);
        Assert.AreEqual("MappingMode", brush.Attributes[2].Key);
        Assert.AreEqual("Absolute", brush.Attributes[2].Value);
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        XpsGradientBrush brush = XpsBrushWriter.Prepare(Linear(RedBlue()));
        using var stream = new MemoryStream();
        using var page = FixedPageWriter.Begin(XpsVariant.MsXps, 10d, 10d, null, null, stream);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteFill(null!, Square(), FillRule.NonZero, brush));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteFill(page, null!, FillRule.NonZero, brush));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteFill(page, Square(), FillRule.NonZero, (XpsGradientBrush)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteStroke(page, Square(), null!, brush));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsPathWriter.WriteStroke(page, Square(), new StrokeStyle(1f), (XpsGradientBrush)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => brush.Write(null!, MsXpsNamespace));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => brush.WriteProperty(page.Xml, MsXpsNamespace, null!));
    }
}
