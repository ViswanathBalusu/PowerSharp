// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>
/// Tests of fills, strokes, transforms and clips through the page emitter (T29.03.01 to T29.03.03, FR-SVG-020 to FR-SVG-026, SR-SVG-001, SR-SVG-002, SR-SVG-004, SR-SVG-010,
/// RR-SVG-006): the markup of a display list is written out by hand from the spec. The geometry of the outline of a dashed stroke is checked by its extent, worked out from the cap rules.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgPageEmitterShapeTests
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\">";

    private static readonly SizeF s_page = new(960f, 540f);

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    private static DisplayListBuilder Builder()
    {
        return new DisplayListBuilder(s_page);
    }

    private static Path Polygon(params ReadOnlySpan<Vector2> points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            _ = builder.LineTo(points[i]);
        }

        return builder.Close().ToPath();
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        // Clockwise on a y-down page, from the top-left corner and to the right first: the order of <rect>.
        return Polygon(new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom), new Vector2(left, bottom));
    }

    private static Path Triangle()
    {
        return Polygon(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(5f, 8f));
    }

    private static Path Line(float x0, float x1)
    {
        return new PathBuilder().MoveTo(new Vector2(x0, 0f)).LineTo(new Vector2(x1, 0f)).ToPath();
    }

    private static void Fill(DisplayListBuilder builder, Path path, ColorF color, FillRule rule = FillRule.NonZero)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)), rule);
    }

    private static void Stroke(DisplayListBuilder builder, Path path, StrokeStyle style, ColorF color)
    {
        builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), builder.AddPaint(new SolidPaint(color)));
    }

    // The definitions and the body of the page, between <svg> and </svg>.
    private static string Emit(DisplayListBuilder builder, bool accessibility = false, float? hairlineWidth = null, string prefix = "")
    {
        var body = new SvgPageBuffer();
        var definitions = new SvgDefinitions(prefix);
        new SvgPageEmitter(body, definitions, accessibility, hairlineWidth: hairlineWidth).EmitPage(builder.Build());
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        if (svg == Svg[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Svg, svg);
        Assert.EndsWith("</svg>", svg);
        return svg[Svg.Length..^"</svg>".Length];
    }

    // ------------------------------------------------------------------ fills (FR-SVG-020, FR-SVG-021, FR-SVG-024, SR-SVG-004)

    [TestMethod]
    [Requirement("FR-SVG-020")]
    [Requirement("FR-SVG-024")]
    [Requirement("SR-SVG-004")]
    public void AFilledRectangle_IsARect_WithFill()
    {
        DisplayListBuilder builder = Builder();
        Fill(builder, Rectangle(10f, 20f, 40f, 60f), s_red);

        Assert.AreEqual("<rect x=\"10\" y=\"20\" width=\"30\" height=\"40\" fill=\"#ff0000\" />", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    [Requirement("FR-SVG-021")]
    [Requirement("FR-SVG-024")]
    [Requirement("SR-SVG-004")]
    public void AFilledPath_HasDataFillOpacityAndTheEvenOddRule_InThatOrder()
    {
        DisplayListBuilder builder = Builder();
        Fill(builder, Triangle(), new ColorF(0f, 1f, 0f, 0.5f), FillRule.EvenOdd);

        Assert.AreEqual("<path d=\"M0 0L10 0L5 8Z\" fill=\"#00ff00\" fill-opacity=\"0.5\" fill-rule=\"evenodd\" />", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-021")]
    public void TheNonzeroRule_IsNotWritten()
    {
        DisplayListBuilder builder = Builder();
        Fill(builder, Triangle(), s_blue, FillRule.NonZero);

        Assert.AreEqual("<path d=\"M0 0L10 0L5 8Z\" fill=\"#0000ff\" />", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    public void AFilledCurve_IsAbsoluteMoveQuadCubicClose()
    {
        DisplayListBuilder builder = Builder();
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .QuadTo(new Vector2(5f, 5f), new Vector2(10f, 0f))
            .CubicTo(new Vector2(10f, 3f), new Vector2(7f, 6f), new Vector2(5f, 6f))
            .Close()
            .ToPath();
        Fill(builder, path, s_red);

        Assert.AreEqual("<path d=\"M0 0Q5 5 10 0C10 3 7 6 5 6Z\" fill=\"#ff0000\" />", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    public void AFillThatTheAlphaMakesInvisible_WritesNothing()
    {
        DisplayListBuilder builder = Builder();
        Fill(builder, Triangle(), new ColorF(1f, 0f, 0f, 0f));
        Stroke(builder, Line(0f, 10f), new StrokeStyle(2f), new ColorF(1f, 0f, 0f, 0.0001f));
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_blue);

        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#0000ff\" />", Emit(builder));
    }

    // ------------------------------------------------------------------ strokes (FR-SVG-025, SR-SVG-004, SR-SVG-010)

    [TestMethod]
    [Requirement("FR-SVG-025")]
    [Requirement("SR-SVG-004")]
    [Requirement("SR-SVG-010")]
    public void AStrokedPath_HasNoFill_AndEveryStrokeAttribute()
    {
        DisplayListBuilder builder = Builder();
        Stroke(builder, Line(0f, 10f), new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Bevel, 3f), s_blue);

        Assert.AreEqual(
            "<path d=\"M0 0L10 0\" fill=\"none\" stroke=\"#0000ff\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"bevel\" stroke-miterlimit=\"3\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-024")]
    [Requirement("FR-SVG-025")]
    public void AStrokeBelowFullAlpha_HasStrokeOpacity_AfterTheColor()
    {
        DisplayListBuilder builder = Builder();
        Stroke(builder, Line(0f, 10f), new StrokeStyle(1f), new ColorF(1f, 0f, 0f, 0.25f));

        Assert.AreEqual(
            "<path d=\"M0 0L10 0\" fill=\"none\" stroke=\"#ff0000\" stroke-opacity=\"0.25\" stroke-width=\"1\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    [Requirement("FR-SVG-025")]
    public void AStrokedRectangle_IsARect()
    {
        DisplayListBuilder builder = Builder();
        Stroke(builder, Rectangle(10f, 20f, 40f, 60f), new StrokeStyle(1f), s_red);

        Assert.AreEqual(
            "<rect x=\"10\" y=\"20\" width=\"30\" height=\"40\" fill=\"none\" stroke=\"#ff0000\" stroke-width=\"1\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-020")]
    [Requirement("FR-SVG-025")]
    public void ADashedRectangle_IsARect_OnlyWhenItStartsWhereARectDoes()
    {
        // A dash pattern starts at the first point of the path; <rect> starts at its top-left corner and runs to the right.
        var style = new StrokeStyle(1f, dashArray: [4f, 2f]);
        DisplayListBuilder same = Builder();
        Stroke(same, Rectangle(10f, 20f, 40f, 60f), style, s_red);
        DisplayListBuilder other = Builder();
        Stroke(other, Polygon(new Vector2(10f, 60f), new Vector2(10f, 20f), new Vector2(40f, 20f), new Vector2(40f, 60f)), style, s_red);

        Assert.StartsWith("<rect x=\"10\" y=\"20\" width=\"30\" height=\"40\" fill=\"none\"", Emit(same));
        Assert.StartsWith("<path d=\"M10 60L10 20L40 20L40 60Z\" fill=\"none\"", Emit(other));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void ADashedStroke_WritesTheDashes()
    {
        DisplayListBuilder builder = Builder();
        Stroke(builder, Line(0f, 10f), new StrokeStyle(2f, StrokeCap.Square, dashArray: [4f, 2f], dashOffset: 1f), s_blue);

        Assert.AreEqual(
            "<path d=\"M0 0L10 0\" fill=\"none\" stroke=\"#0000ff\" stroke-width=\"2\" stroke-linecap=\"square\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\" stroke-dasharray=\"4 2\" stroke-dashoffset=\"1\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void ADashedStrokeWithoutCapsOnDashes_BecomesAFilledOutline()
    {
        // Width 2, square caps, dashes 4 on and 2 off on a line from 0 to 10: only the ends of the line are capped, so the dashes cover [-1, 4] and [6, 11] in x, [-1, 1] in y.
        DisplayListBuilder builder = Builder();
        Stroke(builder, Line(0f, 10f), new StrokeStyle(2f, StrokeCap.Square, dashArray: [4f, 2f], capsOnDashes: false), s_blue);

        string svg = Emit(builder);

        Assert.StartsWith("<path d=\"", svg);
        Assert.EndsWith("\" fill=\"#0000ff\" />", svg);
        Assert.DoesNotContain("stroke", svg);
        string data = Regex.Match(svg, "d=\"([^\"]*)\"").Groups[1].Value;
        float[] numbers = [.. Regex.Matches(data, @"-?\d+(?:\.\d+)?").Select(static m => float.Parse(m.Value, CultureInfo.InvariantCulture))];
        float[] xs = [.. numbers.Where(static (_, i) => i % 2 == 0)];
        float[] ys = [.. numbers.Where(static (_, i) => i % 2 == 1)];
        Assert.AreEqual(-1f, xs.Min(), 1e-3f);
        Assert.AreEqual(11f, xs.Max(), 1e-3f);
        Assert.AreEqual(-1f, ys.Min(), 1e-3f);
        Assert.AreEqual(1f, ys.Max(), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void ADashedStrokeWithFlatCaps_IsNotConverted_WhateverCapsOnDashesSays()
    {
        DisplayListBuilder builder = Builder();
        Stroke(builder, Line(0f, 10f), new StrokeStyle(2f, StrokeCap.Flat, dashArray: [4f, 2f], capsOnDashes: false), s_blue);

        Assert.Contains("stroke-dasharray=\"4 2\"", Emit(builder));
    }

    // ------------------------------------------------------------------ hairlines (FR-SVG-026, RR-SVG-006)

    [TestMethod]
    [Requirement("FR-SVG-026")]
    [Requirement("RR-SVG-006")]
    public void AHairline_IsOneUnitWide_WithVectorEffect()
    {
        DisplayListBuilder builder = Builder();
        Stroke(builder, Line(0f, 10f), StrokeStyle.Hairline, s_red);

        Assert.AreEqual(
            "<path d=\"M0 0L10 0\" fill=\"none\" stroke=\"#ff0000\" stroke-width=\"1\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\" vector-effect=\"non-scaling-stroke\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-026")]
    public void AHairlineOfTheSimplePreset_HasAFixedWidth()
    {
        DisplayListBuilder builder = Builder();
        Stroke(builder, Line(0f, 10f), StrokeStyle.Hairline, s_red);

        Assert.AreEqual(
            "<path d=\"M0 0L10 0\" fill=\"none\" stroke=\"#ff0000\" stroke-width=\"0.75\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\" />",
            Emit(builder, hairlineWidth: SvgStrokeWriter.SimpleHairlineWidth));
    }

    [TestMethod]
    [Requirement("FR-SVG-026")]
    public void TheHairlineWidth_MustBePositiveAndFinite()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgPageEmitter(new SvgPageBuffer(), new SvgDefinitions(), hairlineWidth: 0f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgPageEmitter(new SvgPageBuffer(), new SvgDefinitions(), hairlineWidth: float.NaN));
        _ = new SvgPageEmitter(new SvgPageBuffer(), new SvgDefinitions(), hairlineWidth: 0.75f);
    }

    // ------------------------------------------------------------------ transforms (FR-SVG-022, SR-SVG-001)

    [TestMethod]
    [Requirement("FR-SVG-022")]
    [Requirement("SR-SVG-001")]
    public void ATransform_WrapsWhatIsDrawnInsideIt()
    {
        DisplayListBuilder builder = Builder();
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.PushTransform(new Matrix3x2(2f, 0f, 0f, 3f, 10f, 20f));
        Fill(builder, Rectangle(0f, 0f, 5f, 5f), s_blue);
        builder.PopTransform();
        Fill(builder, Rectangle(2f, 2f, 3f, 3f), s_red);

        Assert.AreEqual(
            "<rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" />" +
            "<g transform=\"matrix(2 0 0 3 10 20)\"><rect x=\"0\" y=\"0\" width=\"5\" height=\"5\" fill=\"#0000ff\" /></g>" +
            "<rect x=\"2\" y=\"2\" width=\"1\" height=\"1\" fill=\"#ff0000\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void ConsecutiveTransforms_AreOneGroup()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.PushTransform(Matrix3x2.CreateTranslation(10f, 5f));
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.PopTransform();
        builder.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(2 0 0 2 20 10)\"><rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" /></g>", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void ATransformWithNothingDrawn_WritesNothing()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.PopTransform();

        Assert.AreEqual(string.Empty, Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void ATransformAroundAShapeMarker_IsOutsideTheShapeGroup_AndInsideOneThatOpenedBefore()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 6f));
        builder.BeginElement("slide:1/shape:2");
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.EndElement();
        builder.PopTransform();
        builder.BeginElement("slide:1/shape:3");
        builder.PushTransform(Matrix3x2.CreateTranslation(7f, 8f));
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.PopTransform();
        builder.EndElement();

        Assert.AreEqual(
            "<g transform=\"matrix(1 0 0 1 5 6)\"><g id=\"s1-2\" data-ref=\"slide:1/shape:2\"><rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" /></g></g>" +
            "<g id=\"s1-3\" data-ref=\"slide:1/shape:3\"><g transform=\"matrix(1 0 0 1 7 8)\"><rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" /></g></g>",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    [Requirement("FR-SVG-017")]
    public void ATransformAroundAnArtifact_IsWrittenOutsideTheHiddenGroup()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 6f));
        builder.BeginArtifact(ArtifactKind.Background);
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.EndArtifact();
        builder.PopTransform();

        Assert.AreEqual(
            "<g transform=\"matrix(1 0 0 1 5 6)\"><g aria-hidden=\"true\"><rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" /></g></g>",
            Emit(builder, accessibility: true));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void ATransformAroundTagsThatWriteNothing_StillFolds()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.BeginTag(builder.AddTag(new PowerSharp.Graphics.Tags.StructureTag(PowerSharp.Graphics.Tags.StructureRole.Sect)));
        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 1f));
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.PopTransform();
        builder.EndTag();
        builder.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(2 0 0 2 2 2)\"><rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" /></g>", Emit(builder));
    }

    // ------------------------------------------------------------------ clips (FR-SVG-023, SR-SVG-002)

    [TestMethod]
    [Requirement("FR-SVG-023")]
    [Requirement("SR-SVG-002")]
    public void AClip_WrapsWhatIsDrawnInsideIt_AndDefinesItsPath()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Rectangle(10f, 10f, 50f, 50f)));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_red);
        builder.PopClip();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"10\" y=\"10\" width=\"40\" height=\"40\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g clip-path=\"url(#cp1)\"><rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"#ff0000\" /></g>",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void AClipOfAPathWithTheEvenOddRule_WritesClipRule()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Triangle()), FillRule.EvenOdd);
        Fill(builder, Rectangle(0f, 0f, 10f, 10f), s_red);
        builder.PopClip();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><path d=\"M0 0L10 0L5 8Z\" clip-rule=\"evenodd\" /></clipPath></defs>" +
            "<g clip-path=\"url(#cp1)\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"#ff0000\" /></g>",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void EqualClips_ShareOneDefinition()
    {
        DisplayListBuilder builder = Builder();
        for (int i = 0; i < 3; i++)
        {
            builder.PushClip(builder.AddPath(Triangle()));
            Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
            builder.PopClip();
        }

        string svg = Emit(builder);

        Assert.AreEqual(1, Regex.Count(svg, "<clipPath "));
        Assert.AreEqual(3, Regex.Count(svg, Regex.Escape("<g clip-path=\"url(#cp1)\">")));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    [Requirement("FR-SVG-022")]
    public void ATransformAndAClip_NestInTheOrderOfTheScopes()
    {
        // The clip is in the space of the transform that is open when it is pushed.
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 5f, 5f)));
        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 1f));
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.PopTransform();
        builder.PopClip();
        builder.PopTransform();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"5\" height=\"5\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g transform=\"matrix(2 0 0 2 0 0)\"><g clip-path=\"url(#cp1)\"><g transform=\"matrix(1 0 0 1 1 1)\">" +
            "<rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#ff0000\" /></g></g></g>",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void AClipWithoutAntialiasing_AsksForCrispEdges()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 4f, 4f)), FillRule.NonZero, antialias: false);
        Fill(builder, Rectangle(0f, 0f, 9f, 9f), s_red);
        builder.PopClip();

        Assert.Contains("clip-rule=\"nonzero\" shape-rendering=\"crispEdges\" />", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void AClipWithNothingDrawnInside_StillWritesItsGroup()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Triangle()));
        builder.PopClip();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><path d=\"M0 0L10 0L5 8Z\" clip-rule=\"nonzero\" /></clipPath></defs><g clip-path=\"url(#cp1)\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void TheClipPathIds_CarryThePrefix()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Triangle()));
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.PopClip();

        string svg = Emit(builder, prefix: "a1-");

        Assert.Contains("<clipPath id=\"a1-cp1\"", svg);
        Assert.Contains("<g clip-path=\"url(#a1-cp1)\">", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void AGlyphClip_UsesTheOutlinesOfTheGlyphRun()
    {
        // One glyph, a unit square scaled by the em size 10 and placed with its origin at (10, 20): the square is x 10 to 20, and y 20 - 10 to 20 on the y-down page.
        DisplayListBuilder builder = Builder();
        var run = GlyphRun.Create(
            BoxFace.Instance,
            10f,
            [1u],
            GlyphPositions.FromAdvances([6f]),
            new PointF(10f, 20f),
            GlyphOrientation.Horizontal,
            0,
            null,
            "A",
            [new GlyphCluster(0, 1)]);
        builder.PushClipGlyphs(builder.AddGlyphRun(run));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_red);
        builder.PopClip();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"10\" y=\"10\" width=\"10\" height=\"10\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g clip-path=\"url(#cp1)\"><rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"#ff0000\" /></g>",
            Emit(builder));
    }

    // ------------------------------------------------------------------ scopes and later stories

    [TestMethod]
    [Requirement("FR-SVG-022")]
    [Requirement("FR-SVG-023")]
    public void ScopesOfEveryKind_AreClosedInOrder_AndTheShapeCountIsKept()
    {
        DisplayListBuilder builder = Builder();
        builder.BeginElement("slide:1/shape:2");
        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 2f));
        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 9f, 9f)));
        builder.BeginArtifact(ArtifactKind.Layout);
        Fill(builder, Rectangle(0f, 0f, 1f, 1f), s_red);
        builder.EndArtifact();
        builder.PopClip();
        builder.PopTransform();
        builder.EndElement();
        var emitter = new SvgPageEmitter(new SvgPageBuffer(), new SvgDefinitions(), accessibility: true);

        emitter.EmitPage(builder.Build());

        Assert.AreEqual(1, emitter.ShapeGroupCount);
    }

    [TestMethod]
    [Requirement("FR-SVG-030")]
    public void PaintsThatNeedAnIsland_WithoutAnIslandWriter_AreRefused()
    {
        // Linear, radial and rectangle gradients and patterns are written (their own tests); shape and sweep gradients are raster islands.
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
        DisplayListBuilder fill = Builder();
        PathId boundary = fill.AddPath(Rectangle(0f, 0f, 10f, 10f));
        fill.FillPath(fill.AddPath(Rectangle(0f, 0f, 10f, 10f)), fill.AddPaint(new ShapeGradientPaint(boundary, new RectangleF(2f, 2f, 2f, 2f), stops)));
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(fill));
        Assert.Contains("a raster island writer", exception.Message);
        Assert.Contains("ShapeGradient", exception.Message);

        DisplayListBuilder stroke = Builder();
        var sweep = new SweepGradientPaint(new PointF(5f, 5f), 0f, 3f, stops);
        stroke.StrokePath(stroke.AddPath(Line(0f, 10f)), stroke.AddStroke(new StrokeStyle(1f)), stroke.AddPaint(sweep));
        exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(stroke));
        Assert.Contains("a raster island writer", exception.Message);
    }
    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoEmissions_AreByteIdentical()
    {
        static DisplayListBuilder Page()
        {
            DisplayListBuilder builder = Builder();
            builder.PushTransform(new Matrix3x2(0.5f, 0.25f, -0.25f, 0.75f, 3.3f, 4.4f));
            builder.PushClip(builder.AddPath(Triangle()), FillRule.EvenOdd);
            Fill(builder, Rectangle(0f, 0f, 3.3333f, 7.7777f), new ColorF(0.1f, 0.2f, 0.3f, 0.4f));
            Stroke(builder, Line(0f, 10f), new StrokeStyle(2f, StrokeCap.Round, dashArray: [3f, 1f], capsOnDashes: false), s_blue);
            builder.PopClip();
            builder.PopTransform();
            return builder;
        }

        Assert.AreEqual(Emit(Page()), Emit(Page()));
    }

    // A face whose glyphs are unit squares.
    private sealed class BoxFace : IFontFaceRef
    {
        private readonly FontProgram _program = FontProgram.Create(FontProgramFormat.TrueType, Encoding.UTF8.GetBytes("svg group test face"));

        private BoxFace()
        {
            Identity = FontFaceIdentity.ForProgram("SvgPageEmitterShapeTests", FontFaceIdentity.RegularWeight, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, _program);
        }

        public static BoxFace Instance { get; } = new();

        public FontFaceIdentity Identity { get; }

        public int UnitsPerEm => 1000;

        public int GlyphCount => 16;

        public FontFaceMetrics Metrics { get; } = new FontFaceMetrics(0.8f, -0.2f, 0.1f, 0.5f, -0.5f, 0f);

        public FontProgram Program => _program;

        public Path GetOutline(uint glyphId)
        {
            return new PathBuilder()
                .MoveTo(new Vector2(0f, 0f))
                .LineTo(new Vector2(1f, 0f))
                .LineTo(new Vector2(1f, 1f))
                .LineTo(new Vector2(0f, 1f))
                .Close()
                .ToPath();
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.6f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }
}
