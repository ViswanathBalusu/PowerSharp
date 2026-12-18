// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the rectangle gradient writer (T28.04.02, FR-XPS-043, FR-XPS-044): what a paint becomes, the clipped wedge canvases of the shared decomposition with a focus rectangle,
/// the paint transform and the background, and the shape gradient that is refused until its raster island exists.
/// </summary>
/// <remarks>
/// The expected markup is worked out by hand from the definition of the paint (t = max(t<sub>x</sub>, t<sub>y</sub>) between the focus rectangle and the bounds, spec 03 section 6.5): for the focus
/// rectangle (1, 1, 2, 2) in the bounds (0, 0, 4, 4) and a shape that fills the bounds, the cover rectangle is (-1, -1) to (5, 5), each wedge runs along its corner lines to the cover (twice the margin),
/// and a wedge that has a neighbour is moved out across the shared diagonal by 0.05 points along the normal of the line, which for a 45 degree line is 0.05 x sqrt(2) = 0.0707107 in the other coordinate.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsRectGradientWriterTests
{
    private const string FocusRectangle = "F1 M 0.95,0.95 L 3.05,0.95 L 3.05,3.05 L 0.95,3.05 Z";

    private static RectGradientPaint Paint(
        RectangleF? focus = null,
        RectangleF? bounds = null,
        GradientStops? stops = null,
        Matrix3x2? transform = null)
    {
        return new RectGradientPaint(focus ?? new RectangleF(1f, 1f, 2f, 2f), bounds ?? new RectangleF(0f, 0f, 4f, 4f), stops ?? XpsTestMarkup.RedBlue(), transform: transform);
    }

    private static string Wedge(string clip, string data, string start, string end)
    {
        return "Canvas[Clip=" + clip + "](Path[Data=" + data + "](Path.Fill(" + XpsTestMarkup.RedBlueBrush(start, end) + ")))";
    }

    // The four wedges of the focus rectangle (1, 1, 2, 2) in the bounds (0, 0, 4, 4), covering (-1, -1) to (5, 5), in the order left, right, top, bottom.
    private static string FourWedges()
    {
        return Wedge("F1 M -1,-1.0707 L 1,0.9293 L 1,3.0707 L -1,5.0707 Z", "F1 M -1,-1.0707 L 1,-1.0707 L 1,5.0707 L -1,5.0707 Z", "1,2", "0,2")
            + Wedge("F1 M 3,0.9293 L 5,-1.0707 L 5,5.0707 L 3,3.0707 Z", "F1 M 3,-1.0707 L 5,-1.0707 L 5,5.0707 L 3,5.0707 Z", "3,2", "4,2")
            + Wedge("F1 M -1.0707,-1 L 5.0707,-1 L 3.0707,1 L 0.9293,1 Z", "F1 M -1.0707,-1 L 5.0707,-1 L 5.0707,1 L -1.0707,1 Z", "2,1", "2,0")
            + Wedge("F1 M 0.9293,3 L 3.0707,3 L 5.0707,5 L -1.0707,5 Z", "F1 M -1.0707,3 L 5.0707,3 L 5.0707,5 L -1.0707,5 Z", "2,3", "2,4");
    }

    private static string Write(RectGradientPaint paint, Path area, FillRule rule = FillRule.NonZero)
    {
        using var stream = new MemoryStream();
        using (var writer = FixedPageWriter.Begin(XpsVariant.MsXps, 960d, 540d, null, null, stream))
        {
            _ = XpsRectGradientWriter.WriteClipped(writer, paint, area, rule);
            writer.Complete();
        }

        XElement root = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Root!.Elements().Single();
        return string.Concat(root.Elements().Select(XpsTestMarkup.Tree));
    }

    // ------------------------------------------------------------------ plan

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AnOrdinaryPaint_IsWedges()
    {
        Assert.AreEqual(XpsRectGradientOutcome.Wedges, XpsRectGradientWriter.Plan(Paint()).Outcome);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void OneStop_IsASolidColor_AndTransparentStops_AreNothing()
    {
        XpsRectGradientPlan solid = XpsRectGradientWriter.Plan(Paint(stops: GradientStops.Create([new GradientStop(0.5f, XpsTestMarkup.Red)])));
        Assert.AreEqual(XpsRectGradientOutcome.Solid, solid.Outcome);
        Assert.AreEqual("#FF0000", XpsBrushWriter.FormatColor(solid.Color));

        var clear = new ColorF(0f, 0f, 0f, 0f);
        XpsRectGradientPlan nothing = XpsRectGradientWriter.Plan(Paint(stops: GradientStops.Create([new GradientStop(0f, clear), new GradientStop(1f, clear)])));
        Assert.AreEqual(XpsRectGradientOutcome.Nothing, nothing.Outcome);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void APaintTransformThatCannotBeInverted_DrawsNothing()
    {
        Assert.AreEqual(XpsRectGradientOutcome.Nothing, XpsRectGradientWriter.Plan(Paint(transform: Matrix3x2.CreateScale(0f, 1f))).Outcome);
    }

    // ------------------------------------------------------------------ markup

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AShapeThatFillsTheBounds_IsAClipCanvasWithTheFocusRectangleAndFourClippedWedges()
    {
        string markup = Write(Paint(), XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f));

        // The focus rectangle is grown by 0.05 on each side that has a wedge and comes first, below the wedges.
        Assert.AreEqual(
            "Canvas[Clip=F1 M 0,0 L 4,0 L 4,4 L 0,4 Z](Path[Data=" + FocusRectangle + ";Fill=#FF0000]" + FourWedges() + ")",
            markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void TheClipUsesTheFillRuleOfTheFill()
    {
        string markup = Write(Paint(), XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f), FillRule.EvenOdd);

        Assert.StartsWith("Canvas[Clip=F0 M 0,0 L 4,0 L 4,4 L 0,4 Z](", markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void ThePaintTransform_IsACanvasInsideTheClipCanvas_NeverOnTheSameElement()
    {
        // Paint space is half the size of the shape, so the markup inside the transform canvas is that of the plain case.
        string markup = Write(Paint(transform: Matrix3x2.CreateScale(2f)), XpsTestMarkup.Rectangle(0f, 0f, 8f, 8f));

        Assert.AreEqual(
            "Canvas[Clip=F1 M 0,0 L 8,0 L 8,8 L 0,8 Z](Canvas[RenderTransform=2,0,0,2,0,0](Path[Data=" + FocusRectangle + ";Fill=#FF0000]" + FourWedges() + "))",
            markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AFocusRectangleThatFillsTheBounds_IsOnlyTheFocusRectangle()
    {
        string markup = Write(Paint(focus: new RectangleF(0f, 0f, 4f, 4f)), XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f));

        // No side has room for a wedge, so nothing is grown and nothing is clipped; the shape lies inside the bounds, so there is no background.
        Assert.AreEqual("Canvas[Clip=F1 M 0,0 L 4,0 L 4,4 L 0,4 Z](Path[Data=F1 M 0,0 L 4,0 L 4,4 L 0,4 Z;Fill=#FF0000])", markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AShapePastASideWithoutAWedge_GetsTheLastStopAsItsBackgroundFirst()
    {
        // The focus rectangle touches the left and top sides of the bounds, so those sides have no wedge; the shape reaches 2 points beyond them. The cover rectangle is the shape grown by 1.
        string markup = Write(Paint(focus: new RectangleF(0f, 0f, 2f, 2f)), XpsTestMarkup.Rectangle(-2f, -2f, 6f, 6f));

        Assert.StartsWith("Canvas[Clip=F1 M -2,-2 L 4,-2 L 4,4 L -2,4 Z](Path[Data=F1 M -3,-3 L 5,-3 L 5,5 L -3,5 Z;Fill=#0000FF]Path[Data=", markup);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    [Requirement("FR-XPS-044")]
    public void ABackgroundBeneathAStopThatIsNotOpaque_NeedsAnIsland()
    {
        var stops = GradientStops.Create([new GradientStop(0f, XpsTestMarkup.Red), new GradientStop(1f, new ColorF(0f, 0f, 1f, 0.5f))]);
        RectGradientPaint paint = Paint(focus: new RectangleF(0f, 0f, 2f, 2f), stops: stops);

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Write(paint, XpsTestMarkup.Rectangle(-2f, -2f, 6f, 6f)));

        Assert.Contains("T28.05.03", exception.Message);
        // Inside the bounds the same paint has no background, so it is written, without growing the focus rectangle (the overlap needs opaque stops).
        Assert.StartsWith("Canvas[Clip=F1 M 0,0 L 4,0 L 4,4 L 0,4 Z](Path[Data=F1 M 0,0 L 2,0 L 2,2 L 0,2 Z;Fill=#FF0000]", Write(paint, XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f)));
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void WedgesThatReachBeyondTheMarkupRange_NeedAnIsland()
    {
        // The left margin is 1e-8 and the top margin 50: the corner line of the left wedge reaches 5e9 points up before it meets the cover.
        RectGradientPaint paint = Paint(focus: new RectangleF(1e-8f, 50f, 40f, 40f), bounds: new RectangleF(0f, 0f, 100f, 100f));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Write(paint, XpsTestMarkup.Rectangle(0f, 0f, 100f, 100f)));

        Assert.Contains("T28.05.03", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AnEmptyArea_WritesNothing()
    {
        Assert.AreEqual(string.Empty, Write(Paint(), Path.Empty));
    }

    [TestMethod]
    public void APlanThatIsNotWedges_IsRefused()
    {
        RectGradientPaint paint = Paint(stops: GradientStops.Create([new GradientStop(0.5f, XpsTestMarkup.Red)]));

        Assert.ThrowsExactly<ArgumentException>(() => Write(paint, XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f)));
    }

    // ------------------------------------------------------------------ strokes

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void TheAreaOfAStroke_IsItsOutline_AndAHairlineHasNone()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).ToPath();

        Assert.IsTrue(XpsRectGradientWriter.TryCreateStrokeArea(line, new StrokeStyle(2f), Matrix3x2.Identity, out Path outline));
        RectangleF bounds = outline.Bounds;
        Assert.AreEqual(0f, bounds.Left, 1e-4f);
        Assert.AreEqual(-1f, bounds.Top, 1e-4f);
        Assert.AreEqual(10f, bounds.Right, 1e-4f);
        Assert.AreEqual(1f, bounds.Bottom, 1e-4f);

        Assert.IsFalse(XpsRectGradientWriter.TryCreateStrokeArea(line, StrokeStyle.Hairline, Matrix3x2.Identity, out _));
    }

    // ------------------------------------------------------------------ the page emitter

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AFillWithARectGradient_IsWrittenByTheEmitter_InsideTheCanvasOfItsTransform()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 6f));
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f), Paint());
        builder.PopTransform();

        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,5,6](Canvas[Clip=F1 M 0,0 L 4,0 L 4,4 L 0,4 Z](Path[Data=" + FocusRectangle + ";Fill=#FF0000]" + FourWedges() + "))",
            XpsTestMarkup.Content(XpsTestMarkup.Emit(builder.Build())));
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AStrokeWithARectGradient_FillsItsOutline()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        var line = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).ToPath();
        builder.StrokePath(builder.AddPath(line), builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(Paint()));

        string content = XpsTestMarkup.Content(XpsTestMarkup.Emit(builder.Build()));

        // The outline of the stroke is the clip; the markup inside is the paint's, not the stroke's.
        Assert.StartsWith("Canvas[Clip=F1 M ", content);
        Assert.Contains("LinearGradientBrush", content);
        Assert.DoesNotContain("StrokeThickness", content);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void AHairlineStrokeWithARectGradient_NamesTheIslandStory()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        builder.StrokePath(builder.AddPath(XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f)), builder.AddStroke(StrokeStyle.Hairline), builder.AddPaint(Paint()));
        DisplayList display = builder.Build();

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => XpsTestMarkup.Emit(display));

        Assert.Contains("T28.05.03", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-XPS-043")]
    public void ARectGradientThatIsOneColorOrNothing_IsASolidFillOrNoElement()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f), Paint(stops: GradientStops.Create([new GradientStop(0.5f, XpsTestMarkup.Blue)])));
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f), Paint(transform: Matrix3x2.CreateScale(0f, 1f)));

        Assert.AreEqual("Path[Data=F1 M 0,0 L 4,0 L 4,4 L 0,4 Z;Fill=#0000FF]", XpsTestMarkup.Content(XpsTestMarkup.Emit(builder.Build())));
    }

    // ------------------------------------------------------------------ shape gradients (FR-XPS-044)

    [TestMethod]
    [Requirement("FR-XPS-044")]
    public void AShapeGradient_IsRefusedUntilTheIslandWriterExists()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        PathId boundary = builder.AddPath(XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f));
        var shape = new ShapeGradientPaint(boundary, new RectangleF(1f, 1f, 2f, 2f), XpsTestMarkup.RedBlue());
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(0f, 0f, 4f, 4f), shape);
        DisplayList fill = builder.Build();

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => XpsTestMarkup.Emit(fill));

        Assert.Contains("T28.05.03", exception.Message);
        Assert.Contains("ShapeGradient", exception.Message);
        Assert.Contains("fill", exception.Message);
    }
}
