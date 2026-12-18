// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-016")]
public sealed class BoundsTests
{
    private const float Tolerance = 1e-4f;

    // The horizontal segment from (0, 0) to (10, 0): its fill bounds have no height.
    private static readonly Path s_segment = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(10f, 0f)).ToPath();

    // A right angle: (0, 0) to (10, 0) to (10, 10), with a 90 degree corner whose miter reaches sqrt(2) half-widths.
    private static readonly Path s_corner = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(10f, 10f)).ToPath();

    private static readonly Paint s_red = BuilderFixtures.Red;

    private static DisplayListBuilder NewBuilder()
    {
        return new DisplayListBuilder(BuilderFixtures.Page);
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static void AssertNear(RectangleF expected, RectangleF actual)
    {
        bool near = Math.Abs(expected.X - actual.X) <= Tolerance
            && Math.Abs(expected.Y - actual.Y) <= Tolerance
            && Math.Abs(expected.Right - actual.Right) <= Tolerance
            && Math.Abs(expected.Bottom - actual.Bottom) <= Tolerance;
        Assert.IsTrue(near, $"Expected {expected}, got {actual}.");
    }

    // The bounds must contain the expected (exact) rectangle and lie within the tolerance of it.
    private static void AssertConservative(RectangleF exact, RectangleF actual)
    {
        Assert.IsTrue(
            actual.X <= exact.X && actual.Y <= exact.Y && actual.Right >= exact.Right && actual.Bottom >= exact.Bottom,
            $"{actual} does not contain {exact}.");
        AssertNear(exact, actual);
    }

    private static RectangleF Single(DisplayListBuilder builder)
    {
        DisplayList list = builder.Build();
        Assert.IsTrue(list.HasCommandBounds);
        Assert.AreEqual(1, list.CommandCount);
        return list.GetCommandBounds(0);
    }

    private static GlyphRun Run(PointF origin, int count, GlyphOrientation orientation = GlyphOrientation.Horizontal, SyntheticStyle style = default)
    {
        float advance = orientation == GlyphOrientation.Horizontal ? 6f : 10f;
        float[] advances = new float[count];
        var clusters = new GlyphCluster[count];
        for (int i = 0; i < count; i++)
        {
            advances[i] = advance;
            clusters[i] = new GlyphCluster(i, 1);
        }

        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            10f,
            new uint[count],
            GlyphPositions.FromAdvances(advances),
            origin,
            orientation,
            0,
            null,
            new string('x', count),
            clusters,
            new VerticalGlyphForm[count],
            style);
    }

    // ------------------------------------------------------------------ fills

    [TestMethod]
    public void Fill_IsTheTightPathBoundsUnderTheCurrentTransform()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);

        builder.FillPath(square, red);
        using (builder.Transform(Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(10f, 20f)))
        {
            builder.FillPath(square, red);
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(new RectangleF(0f, 0f, 8f, 8f), list.GetCommandBounds(0));
        Assert.AreEqual(new RectangleF(10f, 20f, 16f, 16f), list.GetCommandBounds(2));
    }

    [TestMethod]
    public void Fill_UnderARotation_IsTheTightBoundsOfTheTurnedPathNotTheTurnedBox()
    {
        // The triangle (0, 0), (10, 0), (0, 10) turned by 45 degrees has its corners at (0, 0), (7.07, 7.07) and (-7.07, 7.07); the
        // turned bounding box of the triangle would reach 14.1 down.
        DisplayListBuilder builder = NewBuilder();
        PathId id = builder.AddPath(BuilderFixtures.Triangle);
        PaintId red = builder.AddPaint(s_red);
        builder.PushTransform(Matrix3x2.CreateRotation(MathF.PI / 4f));
        builder.FillPath(id, red);
        builder.PopTransform();

        RectangleF bounds = builder.Build().GetCommandBounds(1);

        float half = 10f / MathF.Sqrt(2f);
        AssertNear(new RectangleF(-half, 0f, 2f * half, half), bounds);
    }

    [TestMethod]
    public void Link_OfAnEmptyPath_HasTheEmptyRectangle()
    {
        // A fill of an empty path is dropped by the builder (FR-DLS-018, NoOpFilterTests), so the empty region is a link, which is kept.
        DisplayListBuilder builder = NewBuilder();
        builder.Link(builder.AddPath(Path.Empty), builder.AddLink(new object()));

        Assert.AreEqual(default, Single(builder));
    }

    // ------------------------------------------------------------------ strokes

    [TestMethod]
    [DataRow(StrokeJoin.Miter, StrokeCap.Flat, 4f, 4f)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Square, 1f, 1.4142135f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Square, 10f, 1.4142135f)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Round, 10f, 1f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Flat, 10f, 1f)]
    public void Stroke_GrowsByHalfTheWidthTimesTheLargerOfTheMiterLimitAndTheSquareCapReach(StrokeJoin join, StrokeCap cap, float miterLimit, float factor)
    {
        DisplayListBuilder builder = NewBuilder();
        StrokeId stroke = builder.AddStroke(new StrokeStyle(2f, cap, join, miterLimit));
        builder.StrokePath(builder.AddPath(s_segment), stroke, builder.AddPaint(s_red));

        RectangleF bounds = Single(builder);

        AssertConservative(new RectangleF(-factor, -factor, 10f + (2f * factor), 2f * factor), bounds);
    }

    [TestMethod]
    public void Stroke_UnderARotationAndScale_GrowsByTheReachTimesTheLargestStretch()
    {
        // The segment is turned a quarter turn, scaled by 3 and moved to (100, 100): its centerline runs from (100, 100) to (100, 130),
        // and the reach of a width-2 round stroke, 1 in user space, is 3 on the page.
        DisplayListBuilder builder = NewBuilder();
        StrokeId stroke = builder.AddStroke(new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Round));
        PathId segment = builder.AddPath(s_segment);
        PaintId red = builder.AddPaint(s_red);
        builder.PushTransform(Matrix3x2.CreateTranslation(100f, 100f));
        builder.PushTransform(Matrix3x2.CreateRotation(MathF.PI / 2f) * Matrix3x2.CreateScale(3f));
        builder.StrokePath(segment, stroke, red);
        builder.PopTransform();
        builder.PopTransform();

        RectangleF bounds = builder.Build().GetCommandBounds(2);

        AssertConservative(new RectangleF(97f, 97f, 6f, 36f), bounds);
    }

    [TestMethod]
    public void Stroke_UnderANonUniformScale_UsesTheLargerAxisScale()
    {
        DisplayListBuilder builder = NewBuilder();
        StrokeId stroke = builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Round));
        PathId segment = builder.AddPath(s_segment);
        builder.PushTransform(Matrix3x2.CreateScale(1f, 4f));
        builder.StrokePath(segment, stroke, builder.AddPaint(s_red));
        builder.PopTransform();

        RectangleF bounds = builder.Build().GetCommandBounds(1);

        AssertConservative(new RectangleF(-4f, -4f, 18f, 8f), bounds);
    }

    [TestMethod]
    public void Hairline_GrowsByOnePointWhateverTheTransform()
    {
        DisplayListBuilder builder = NewBuilder();
        StrokeId hairline = builder.AddStroke(StrokeStyle.Hairline);
        PathId segment = builder.AddPath(s_segment);
        builder.PushTransform(Matrix3x2.CreateScale(5f));
        builder.StrokePath(segment, hairline, builder.AddPaint(s_red));
        builder.PopTransform();

        RectangleF bounds = builder.Build().GetCommandBounds(1);

        Assert.AreEqual(new RectangleF(-1f, -1f, 52f, 2f), bounds);
    }

    [TestMethod]
    public void Stroke_BoundsContainTheStrokerOutline_In300SeededCases()
    {
        StrokeCap[] caps = [StrokeCap.Flat, StrokeCap.Square, StrokeCap.Round];
        StrokeJoin[] joins = [StrokeJoin.Miter, StrokeJoin.Round, StrokeJoin.Bevel];
        for (int index = 0; index < 300; index++)
        {
            var random = new Random(0x0B0D_0000 + index);
            var path = new PathBuilder();
            path.MoveTo(new Vector2(random.Next(-50, 50), random.Next(-50, 50)));
            int segments = random.Next(1, 6);
            for (int i = 0; i < segments; i++)
            {
                path.LineTo(new Vector2(random.Next(-50, 50), random.Next(-50, 50)));
            }

            var style = new StrokeStyle(
                1f + random.Next(0, 8),
                caps[random.Next(caps.Length)],
                joins[random.Next(joins.Length)],
                1f + random.Next(0, 12));
            Matrix3x2 transform = Matrix3x2.CreateRotation(random.Next(0, 360) * MathF.PI / 180f) * Matrix3x2.CreateScale(0.5f + (random.Next(0, 8) * 0.25f), 0.5f + (random.Next(0, 8) * 0.25f));

            var centerline = path.ToPath();
            DisplayListBuilder builder = NewBuilder();
            builder.PushTransform(transform);
            builder.StrokePath(builder.AddPath(centerline), builder.AddStroke(style), builder.AddPaint(s_red));
            builder.PopTransform();
            RectangleF bounds = builder.Build().GetCommandBounds(1);

            const float StrokerTolerance = 0.01f;
            Path outline = Stroker.Stroke(centerline, style, transform, StrokerTolerance);
            if (outline.IsEmpty)
            {
                continue;
            }

            RectangleF drawn = outline.Bounds;
            Assert.IsTrue(
                drawn.X >= bounds.X - StrokerTolerance && drawn.Y >= bounds.Y - StrokerTolerance
                && drawn.Right <= bounds.Right + StrokerTolerance && drawn.Bottom <= bounds.Bottom + StrokerTolerance,
                $"Case {index}: the outline {drawn} of {style} leaves the bounds {bounds}.");
        }
    }

    // ------------------------------------------------------------------ glyph runs, images and sub-lists

    [TestMethod]
    public void GlyphRun_UsesTheAscentDescentAndAdvancesOfTheFace()
    {
        // Two box glyphs at 10 pt from (100, 50): the cells run from x 100 to 112 (advance 6 each) and from the ascender (8 above the
        // baseline) to the descender (2 below); the boxes (x 0.5..5.5, height 7) lie inside the cells. The metrics 0.8 and -0.2 are
        // not exact in float, so the bounds are a hair wider than the decimal values.
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId run = builder.AddGlyphRun(Run(new PointF(100f, 50f), 2));
        builder.DrawGlyphRun(run, builder.AddPaint(s_red));

        AssertConservative(new RectangleF(100f, 42f, 12f, 10f), Single(builder));
    }

    [TestMethod]
    public void GlyphRun_WithASyntheticBold_GrowsTheGlyphsByHalfTheBoldWidthOnEverySide()
    {
        // The box glyph of ID 0 at 10 pt from (50, 60) is x 50.5..55.5, y 53..60; the cell is x 50..56, y 52..62. A bold width of 0.5 em
        // grows the box by 0.25 em = 2.5 pt on every side, to x 48..58, y 50.5..62.5, which leaves the cell on the left, right and top.
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId run = builder.AddGlyphRun(Run(new PointF(50f, 60f), 1, style: new SyntheticStyle(0.5f, 0f)));
        builder.DrawGlyphRun(run, builder.AddPaint(s_red));

        AssertConservative(new RectangleF(48f, 50.5f, 10f, 12f), Single(builder));
    }

    [TestMethod]
    public void GlyphRun_WithASyntheticOblique_LeansTheGlyphsToTheRightAboveTheBaseline()
    {
        // The top edge of the box is 7 pt above the baseline, so its right end moves 7 tan(0.25) to the right, from 55.5 to 57.2874,
        // past the cell edge at 56; the bottom edge stays on the baseline and the left edge of the cell stays at 50.
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId run = builder.AddGlyphRun(Run(new PointF(50f, 60f), 1, style: new SyntheticStyle(0f, 0.25f)));
        builder.DrawGlyphRun(run, builder.AddPaint(s_red));

        float right = (float)(55.5d + (7d * Math.Tan(0.25d)));
        AssertConservative(new RectangleF(50f, 52f, right - 50f, 10f), Single(builder));
    }

    [TestMethod]
    public void GlyphRun_WithAStrokeAndATransform_GrowsAndTransformsTheBox()
    {
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId run = builder.AddGlyphRun(Run(new PointF(0f, 0f), 1));
        StrokeId stroke = builder.AddStroke(new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Round));
        PaintId red = builder.AddPaint(s_red);
        builder.PushTransform(Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(10f, 100f));
        builder.DrawGlyphRun(run, null, stroke, red);
        builder.PopTransform();

        RectangleF bounds = builder.Build().GetCommandBounds(1);

        // The cell is x 0..6, y -8..2; grown by 1 it is x -1..7, y -9..3; doubled and moved it is x 8..24, y 82..106.
        AssertConservative(new RectangleF(8f, 82f, 16f, 24f), bounds);
    }

    [TestMethod]
    public void GlyphRun_Vertical_UsesTheColumnMetricsAndTheVerticalAdvances()
    {
        // A vertical run of two upright box glyphs from (50, 0): the column is 0.5 em either side of the center line, and the glyphs
        // advance 10 down. The upright glyph sits with its baseline 8 below the pen, its box 7 high above that, inside the cell.
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId run = builder.AddGlyphRun(Run(new PointF(50f, 0f), 2, GlyphOrientation.Vertical));
        builder.DrawGlyphRun(run, builder.AddPaint(s_red));

        Assert.AreEqual(new RectangleF(45f, 0f, 10f, 20f), Single(builder));
    }

    [TestMethod]
    public void Image_IsTheTransformedUnitSquare()
    {
        DisplayListBuilder builder = NewBuilder();
        ImageId image = builder.AddImage(new object());
        builder.PushTransform(Matrix3x2.CreateRotation(MathF.PI / 2f));
        builder.DrawImage(image, Matrix3x2.CreateScale(40f, 30f) * Matrix3x2.CreateTranslation(5f, 6f), new RectangleF(0f, 0f, 1f, 1f));
        builder.PopTransform();

        RectangleF bounds = builder.Build().GetCommandBounds(1);

        // The destination (5, 6)..(45, 36) turned a quarter turn: x' = -y, y' = x.
        AssertConservative(new RectangleF(-36f, 5f, 30f, 40f), bounds);
    }

    [TestMethod]
    public void DrawList_IsTheSubListBoundsUnderItsMatrixAndTheCurrentTransform()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushTransform(Matrix3x2.CreateTranslation(2f, 0f));
        sub.FillPath(square, red);
        sub.PopTransform();
        SubListId id = sub.EndSubList();

        builder.PushTransform(Matrix3x2.CreateTranslation(0f, 50f));
        builder.DrawList(id, Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(100f, 0f));
        builder.PopTransform();

        // The content is x 2..10, y 0..8; doubled and moved by (100, 0) and then (0, 50).
        Assert.AreEqual(new RectangleF(104f, 50f, 16f, 16f), builder.Build().GetCommandBounds(1));
    }

    [TestMethod]
    public void DrawList_OfANestedSubList_CarriesTheBoundsThroughEveryLevel()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);
        DisplayListBuilder inner = builder.BeginSubList();
        inner.FillPath(square, red);
        SubListId innerId = inner.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.DrawList(innerId, Matrix3x2.CreateTranslation(10f, 10f));
        SubListId outerId = outer.EndSubList();

        builder.DrawList(outerId, Matrix3x2.CreateScale(3f));

        Assert.AreEqual(new RectangleF(30f, 30f, 24f, 24f), Single(builder));
    }

    // ------------------------------------------------------------------ scopes, clips and layers

    [TestMethod]
    public void Scope_OpeningAndClosingCommandsStoreTheUnionOfTheScope()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);
        builder.BeginArtifact(ArtifactKind.Background);
        builder.FillPath(square, red);
        using (builder.Transform(Matrix3x2.CreateTranslation(100f, 50f)))
        {
            builder.FillPath(square, red);
        }

        builder.EndArtifact();
        builder.BeginElement("slide:256/shape:2");
        builder.EndElement();

        DisplayList list = builder.Build();

        var union = new RectangleF(0f, 0f, 108f, 58f);
        Assert.AreEqual(union, list.GetCommandBounds(0));
        Assert.AreEqual(union, list.GetCommandBounds(5));
        Assert.AreEqual(new RectangleF(100f, 50f, 8f, 8f), list.GetCommandBounds(2));
        Assert.AreEqual(list.GetCommandBounds(2), list.GetCommandBounds(4));
        Assert.AreEqual(default, list.GetCommandBounds(6));
        Assert.AreEqual(default, list.GetCommandBounds(7));
    }

    [TestMethod]
    public void Clip_IntersectsTheCommandsInsideItAndTheScopeIsTheirUnion()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId clip = builder.AddPath(Rectangle(4f, 4f, 20f, 20f));
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);
        builder.PushClip(clip);
        builder.FillPath(square, red);
        using (builder.Transform(Matrix3x2.CreateTranslation(100f, 0f)))
        {
            builder.FillPath(square, red);
        }

        builder.PopClip();
        builder.FillPath(square, red);

        DisplayList list = builder.Build();

        Assert.AreEqual(new RectangleF(4f, 4f, 4f, 4f), list.GetCommandBounds(0));
        Assert.AreEqual(new RectangleF(4f, 4f, 4f, 4f), list.GetCommandBounds(1));
        Assert.AreEqual(default, list.GetCommandBounds(3), "A fill entirely outside the clip paints nothing.");
        Assert.AreEqual(new RectangleF(4f, 4f, 4f, 4f), list.GetCommandBounds(5));
        Assert.AreEqual(new RectangleF(0f, 0f, 8f, 8f), list.GetCommandBounds(6), "The clip ends with its scope.");
    }

    [TestMethod]
    public void Link_IsNotClippedButCountsTowardItsScope()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId clip = builder.AddPath(Rectangle(0f, 0f, 4f, 4f));
        PathId region = builder.AddPath(Rectangle(10f, 10f, 30f, 20f));
        LinkId target = builder.AddLink(new object());
        builder.BeginElement("slide:256/shape:3");
        builder.PushClip(clip);
        builder.Link(region, target);
        builder.PopClip();
        builder.EndElement();

        DisplayList list = builder.Build();

        Assert.AreEqual(new RectangleF(10f, 10f, 20f, 10f), list.GetCommandBounds(2));
        Assert.AreEqual(new RectangleF(10f, 10f, 20f, 10f), list.GetCommandBounds(0));
    }

    [TestMethod]
    public void Layer_WithAnOuterShadow_GrowsTheContentByTheEffectBounds()
    {
        // The content is the square at (100, 100)..(108, 108). The shadow is moved 10 to the right and blurred with radius 4, which
        // reaches 1.5 * 4 = 6 further: (104, 94)..(124, 114). The layer is the union of content and shadow.
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);
        var shadow = new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 4f, 10f, 0f, alignment: EffectAlignment.Center);
        builder.PushTransform(Matrix3x2.CreateTranslation(100f, 100f));
        builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(shadow)));
        builder.FillPath(square, red);
        builder.PopLayer();
        builder.PopTransform();

        DisplayList list = builder.Build();

        AssertConservative(new RectangleF(100f, 94f, 24f, 20f), list.GetCommandBounds(1));
        Assert.AreEqual(list.GetCommandBounds(1), list.GetCommandBounds(3));
        Assert.AreEqual(new RectangleF(100f, 100f, 8f, 8f), list.GetCommandBounds(2));
        AssertConservative(new RectangleF(100f, 94f, 24f, 20f), list.GetCommandBounds(0));
    }

    [TestMethod]
    public void Layer_WithAShadowInsideAClip_ClipsTheResultNotTheContent()
    {
        // The content lies left of the clip, the shadow moves 30 to the right into it: the content is not clipped inside the layer, and
        // the layer is the shadow within the clip.
        DisplayListBuilder builder = NewBuilder();
        PathId clip = builder.AddPath(Rectangle(20f, 0f, 100f, 100f));
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);
        var shadow = new OuterShadowEffect(new ColorF(0f, 0f, 0f, 1f), 0f, 30f, 0f, alignment: EffectAlignment.Center);
        builder.PushClip(clip);
        builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(shadow)));
        builder.FillPath(square, red);
        builder.PopLayer();
        builder.PopClip();

        DisplayList list = builder.Build();

        Assert.AreEqual(new RectangleF(0f, 0f, 8f, 8f), list.GetCommandBounds(2));
        AssertConservative(new RectangleF(20f, 0f, 18f, 8f), list.GetCommandBounds(1));
        Assert.AreEqual(list.GetCommandBounds(1), list.GetCommandBounds(0));
    }

    [TestMethod]
    public void Layer_ClipAndBoundsHint_LimitTheLayer()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId clip = builder.AddPath(Rectangle(2f, 0f, 100f, 100f));
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId red = builder.AddPaint(s_red);
        builder.PushLayer(new LayerParams(0.5f, clipPathId: clip, bounds: new RectangleF(0f, 0f, 6f, 6f)));
        builder.FillPath(square, red);
        builder.PopLayer();

        Assert.AreEqual(new RectangleF(2f, 0f, 4f, 6f), builder.Build().GetCommandBounds(0));
    }

    [TestMethod]
    public void GlyphClip_UsesTheGlyphRunBounds()
    {
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId run = builder.AddGlyphRun(Run(new PointF(0f, 10f), 1));
        PathId big = builder.AddPath(Rectangle(-100f, -100f, 100f, 100f));
        builder.PushClipGlyphs(run);
        builder.FillPath(big, builder.AddPaint(s_red));
        builder.PopClip();

        AssertConservative(new RectangleF(0f, 2f, 6f, 10f), builder.Build().GetCommandBounds(1));
    }

    [TestMethod]
    public void GlyphRunOfUnknownType_IsUnboundedButStaysFiniteAndClipped()
    {
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId unknown = builder.AddGlyphRun(new object());
        PaintId red = builder.AddPaint(s_red);
        builder.DrawGlyphRun(unknown, red);
        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 5f, 5f)));
        builder.DrawGlyphRun(unknown, red);
        builder.PopClip();

        DisplayList list = builder.Build();

        RectangleF unbounded = list.GetCommandBounds(0);
        Assert.IsTrue(unbounded.IsFinite);
        Assert.IsTrue(unbounded.X <= -1e37f && unbounded.Right >= 1e37f && unbounded.Y <= -1e37f && unbounded.Bottom >= 1e37f, unbounded.ToString());
        Assert.AreEqual(new RectangleF(0f, 0f, 5f, 5f), list.GetCommandBounds(2));
    }

    // ------------------------------------------------------------------ storage and determinism

    [TestMethod]
    public void EveryCommandHasBounds_AndTheSameSequenceGivesBitIdenticalBounds()
    {
        static DisplayList Build()
        {
            DisplayListBuilder builder = NewBuilder();
            PathId corner = builder.AddPath(s_corner);
            PaintId red = builder.AddPaint(s_red);
            StrokeId stroke = builder.AddStroke(new StrokeStyle(3f, StrokeCap.Square, StrokeJoin.Miter, 4f));
            builder.PushTransform(Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateTranslation(17.25f, 3.5f));
            builder.StrokePath(corner, stroke, red);
            builder.FillPath(corner, red);
            builder.PopTransform();
            return builder.Build();
        }

        DisplayList first = Build();
        DisplayList second = Build();

        Assert.AreEqual(first.CommandCount, first.CommandBounds.Length);
        CollectionAssert.AreEqual(first.CommandBounds.ToArray(), second.CommandBounds.ToArray());
    }

    [TestMethod]
    public void Build_StartsTheNextPageWithFreshBounds()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.FillPath(builder.AddPath(BuilderFixtures.Square), builder.AddPaint(s_red));
        _ = builder.Build();
        builder.FillPath(builder.AddPath(BuilderFixtures.Triangle), builder.AddPaint(s_red));

        DisplayList second = builder.Build();

        Assert.AreEqual(1, second.CommandBounds.Length);
        Assert.AreEqual(new RectangleF(0f, 0f, 10f, 10f), second.GetCommandBounds(0));
    }

    [TestMethod]
    public void VectorImageResource_IsBoundedByItsDestinationLikeAnyImage()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder content = builder.BeginSubList();
        content.FillPath(builder.AddPath(Rectangle(-1000f, -1000f, 1000f, 1000f)), builder.AddPaint(s_red));
        SubListId vector = content.EndSubList();
        ImageId image = builder.AddImage(ImageResource.CreateVector(Primitives.Blobs.BlobId.Compute("svg"u8), ImageFormat.Svg, vector, new SizeF(10f, 10f)));
        builder.DrawImage(image, Matrix3x2.CreateScale(10f), new RectangleF(0f, 0f, 1f, 1f));

        Assert.AreEqual(new RectangleF(0f, 0f, 10f, 10f), Single(builder));
    }
}
