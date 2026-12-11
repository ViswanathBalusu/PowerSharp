// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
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
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Building;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-010")]
[Requirement("FR-DLS-013")]
public sealed class BuilderValidationTests
{
    private static readonly Matrix3x2 s_move = Matrix3x2.CreateTranslation(1f, 2f);
    private static readonly RectangleF s_unit = new(0f, 0f, 1f, 1f);

    // A builder with one resource of each kind (ID 0), so that "missing" is any other ID.
    private static DisplayListBuilder NewBuilder()
    {
        var builder = new DisplayListBuilder(BuilderFixtures.Page);
        builder.AddPath(BuilderFixtures.Triangle);
        builder.AddPaint(BuilderFixtures.Red);
        builder.AddStroke(BuilderFixtures.Thin);
        builder.AddImage(new object());
        builder.AddGlyphRun(new object());
        builder.AddLink(new object());
        builder.AddTag(new object());
        return builder;
    }

    private static Matrix3x2 WithEntry(int entry, float value)
    {
        Matrix3x2 m = Matrix3x2.Identity;
        switch (entry)
        {
            case 0:
                m.M11 = value;
                break;
            case 1:
                m.M12 = value;
                break;
            case 2:
                m.M21 = value;
                break;
            case 3:
                m.M22 = value;
                break;
            case 4:
                m.M31 = value;
                break;
            default:
                m.M32 = value;
                break;
        }

        return m;
    }

    private static readonly string[] s_entryNames = ["M11", "M12", "M21", "M22", "M31", "M32"];

    // One row per rejected input: a name, the call, the parameter that ArgumentException.ParamName must name and the field that
    // the message must name.
    public static IEnumerable<(string Case, Action<DisplayListBuilder> Call, string ParamName, string Field)> Rejections()
    {
        float[] bad = [float.NaN, float.PositiveInfinity, float.NegativeInfinity];
        for (int entry = 0; entry < 6; entry++)
        {
            foreach (float value in bad)
            {
                Matrix3x2 matrix = WithEntry(entry, value);
                string name = s_entryNames[entry];
                yield return ($"PushTransform {name}={value}", b => b.PushTransform(matrix), "transform", "transform." + name);
                yield return ($"DrawImage {name}={value}", b => b.DrawImage(new ImageId(0), matrix, s_unit), "transform", "transform." + name);
                yield return ($"DrawList {name}={value}", b => b.DrawList(Finish(b), matrix), "transform", "transform." + name);
            }
        }

        yield return ("DrawImage source X NaN", b => b.DrawImage(new ImageId(0), s_move, new RectangleF(float.NaN, 0f, 1f, 1f)), "sourceRect", "sourceRect.X");
        yield return ("DrawImage source Y infinite", b => b.DrawImage(new ImageId(0), s_move, new RectangleF(0f, float.PositiveInfinity, 1f, 1f)), "sourceRect", "sourceRect.Y");
        yield return ("DrawImage source Width NaN", b => b.DrawImage(new ImageId(0), s_move, new RectangleF(0f, 0f, float.NaN, 1f)), "sourceRect", "sourceRect.Width");
        yield return ("DrawImage source Height negative", b => b.DrawImage(new ImageId(0), s_move, new RectangleF(0f, 0f, 1f, -1f)), "sourceRect", "sourceRect.Height");
        yield return ("DrawImage source Width negative", b => b.DrawImage(new ImageId(0), s_move, new RectangleF(0f, 0f, -2f, 1f)), "sourceRect", "sourceRect.Width");
        yield return ("DrawImage opacity -0.1", b => b.DrawImage(new ImageId(0), s_move, s_unit, ImageInterpolation.Bilinear, -0.1f), "opacity", "opacity");
        yield return ("DrawImage opacity 1.5", b => b.DrawImage(new ImageId(0), s_move, s_unit, ImageInterpolation.Bilinear, 1.5f), "opacity", "opacity");
        yield return ("DrawImage opacity NaN", b => b.DrawImage(new ImageId(0), s_move, s_unit, ImageInterpolation.Bilinear, float.NaN), "opacity", "opacity");
        yield return ("DrawImage opacity infinite", b => b.DrawImage(new ImageId(0), s_move, s_unit, ImageInterpolation.Bilinear, float.PositiveInfinity), "opacity", "opacity");

        yield return ("PushClip path 1", b => b.PushClip(new PathId(1)), "path", "path 1");
        yield return ("PushClip path -1", b => b.PushClip(new PathId(-1)), "path", "path -1");
        yield return ("PushClipGlyphs run 1", b => b.PushClipGlyphs(new GlyphRunId(1)), "glyphRun", "glyph run 1");
        yield return ("BeginTag tag 1", b => b.BeginTag(new TagId(1)), "tag", "structure tag 1");
        yield return ("FillPath path 7", b => b.FillPath(new PathId(7), new PaintId(0)), "path", "path 7");
        yield return ("FillPath paint 7", b => b.FillPath(new PathId(0), new PaintId(7)), "paint", "paint 7");
        yield return ("StrokePath path 2", b => b.StrokePath(new PathId(2), new StrokeId(0), new PaintId(0)), "path", "path 2");
        yield return ("StrokePath stroke 3", b => b.StrokePath(new PathId(0), new StrokeId(3), new PaintId(0)), "stroke", "stroke style 3");
        yield return ("StrokePath paint 4", b => b.StrokePath(new PathId(0), new StrokeId(0), new PaintId(4)), "paint", "paint 4");
        yield return ("DrawImage image 5", b => b.DrawImage(new ImageId(5), s_move, s_unit), "image", "image 5");
        yield return ("DrawGlyphRun run 5", b => b.DrawGlyphRun(new GlyphRunId(5), new PaintId(0)), "glyphRun", "glyph run 5");
        yield return ("DrawGlyphRun fill 5", b => b.DrawGlyphRun(new GlyphRunId(0), new PaintId(5)), "fillPaint", "paint 5");
        yield return ("DrawGlyphRun stroke 5", b => b.DrawGlyphRun(new GlyphRunId(0), null, new StrokeId(5), new PaintId(0)), "stroke", "stroke style 5");
        yield return ("DrawGlyphRun strokePaint 5", b => b.DrawGlyphRun(new GlyphRunId(0), null, new StrokeId(0), new PaintId(5)), "strokePaint", "paint 5");
        yield return ("DrawList sub-list 0 (none finished)", b => b.DrawList(new SubListId(0)), "subList", "sub-list 0");
        yield return ("Link region 1", b => b.Link(new PathId(1), new LinkId(0)), "region", "path 1");
        yield return ("Link target 1", b => b.Link(new PathId(0), new LinkId(1)), "target", "link target 1");

        yield return ("PushLayer clip path", b => b.PushLayer(new LayerParams(1f, clipPathId: new PathId(9))), "parameters", "parameters.ClipPathId");
        yield return ("PushLayer mask sub-list", b => b.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(new SubListId(3)))), "parameters", "parameters.Mask.SubList");
        yield return (
            "PushLayer fill overlay paint",
            b => b.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new FillOverlayEffect(new PaintId(0)), new FillOverlayEffect(new PaintId(6))))),
            "parameters",
            "parameters.Effects[1].Paint");

        yield return ("AddPaint pattern sub-list", b => b.AddPaint(PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 4f, 4f))), "paint", "paint.TileSubList");
        yield return ("AddPaint pattern image", b => b.AddPaint(PatternPaint.FromImage(new ImageId(2), new RectangleF(0f, 0f, 4f, 4f))), "paint", "paint.TileImage");
        yield return (
            "AddPaint shape gradient boundary",
            b => b.AddPaint(new ShapeGradientPaint(new PathId(4), new RectangleF(0f, 0f, 1f, 1f), GradientStops.Solid(new ColorF(0f, 0f, 0f, 1f)))),
            "paint",
            "paint.Boundary");
        yield return ("AddPaint image paint", b => b.AddPaint(new ImagePaint(new ImageId(8))), "paint", "paint.Image");
    }

    private static SubListId Finish(DisplayListBuilder builder)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        return sub.EndSubList();
    }

    [TestMethod]
    [DynamicData(nameof(Rejections))]
    public void EveryRejectedInputThrowsNamingTheParameterAndTheField(string caseName, Action<DisplayListBuilder> call, string paramName, string field)
    {
        DisplayListBuilder builder = NewBuilder();

        ArgumentException exception = Assert.Throws<ArgumentException>(() => call(builder), caseName);

        Assert.AreEqual(paramName, exception.ParamName, caseName);
        StringAssert.Contains(exception.Message, field, caseName);
    }

    [TestMethod]
    [DynamicData(nameof(Rejections))]
    public void ARejectedCallRecordsNothingAndLeavesTheBuilderUsable(string caseName, Action<DisplayListBuilder> call, string paramName, string field)
    {
        DisplayListBuilder builder = NewBuilder();
        _ = paramName;
        _ = field;

        Assert.Throws<ArgumentException>(() => call(builder), caseName);

        Assert.AreEqual(0, builder.CommandCount, caseName);
        Assert.AreEqual(0, builder.ScopeDepth, caseName);
        Assert.AreEqual(Matrix3x2.Identity, builder.CurrentTransform, caseName);
        DisplayList list = builder.Build();
        Assert.AreEqual(0, list.CommandCount, caseName);
    }

    [TestMethod]
    public void PushTransformOverflowKeepsTheCurrentTransformOfTheLastGoodPush()
    {
        DisplayListBuilder builder = NewBuilder();
        var huge = Matrix3x2.CreateScale(3e38f);
        builder.PushTransform(huge);

        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => builder.PushTransform(huge));

        Assert.AreEqual("transform", exception.ParamName);
        StringAssert.Contains(exception.Message, "product");
        Assert.AreEqual(huge, builder.CurrentTransform);
        Assert.AreEqual(1, builder.ScopeDepth);
        Assert.AreEqual(1, builder.CommandCount);
    }

    [TestMethod]
    public void AValidPageUsesEveryEntryPointWithoutThrowing()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId path = builder.AddPath(BuilderFixtures.Square);
        PaintId paint = builder.AddPaint(BuilderFixtures.Blue);
        StrokeId stroke = builder.AddStroke(new StrokeStyle(2f, dashArray: [3f, 1f]));

        builder.FillPath(path, paint, FillRule.EvenOdd);
        builder.StrokePath(path, stroke, paint);
        builder.DrawImage(new ImageId(0), s_move, new RectangleF(-0.5f, -0.5f, 2f, 2f), ImageInterpolation.Nearest, 0.5f);
        builder.DrawGlyphRun(new GlyphRunId(0), paint, stroke, paint);
        builder.DrawGlyphRun(new GlyphRunId(0));
        builder.Link(path, new LinkId(0));
        using (builder.Layer(new LayerParams(0.5f, clipPathId: path, effects: EffectStack.Create(new FillOverlayEffect(paint)))))
        using (builder.Tag(new TagId(0)))
        {
        }

        DisplayList list = builder.Build();

        DisplayListAssert.HasOpcodes(list, Opcode.FillPath, Opcode.StrokePath, Opcode.DrawImage, Opcode.DrawGlyphRun, Opcode.DrawGlyphRun, Opcode.Link, Opcode.PushLayer, Opcode.BeginTag, Opcode.EndTag, Opcode.PopLayer);
        Assert.AreEqual(2, list.Resources.PathCount);
        Assert.AreEqual(2, list.Resources.PaintCount);
        Assert.AreEqual(2, list.Resources.StrokeCount);
    }

    [TestMethod]
    public void FillPathRecordsTheCommandWithTheIssuedIds()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId path = builder.AddPath(BuilderFixtures.Square);
        PaintId paint = builder.AddPaint(BuilderFixtures.Blue);

        builder.FillPath(path, paint, FillRule.EvenOdd);
        DisplayList list = builder.Build();

        FillPathView view = list.Commands[0].AsFillPath();
        Assert.AreEqual(path, view.Path);
        Assert.AreEqual(paint, view.Paint);
        Assert.AreEqual(FillRule.EvenOdd, view.FillRule);
        Assert.AreSame(BuilderFixtures.Square, list.Resources[view.Path]);
        Assert.AreSame(BuilderFixtures.Blue, list.Resources[view.Paint]);
    }

    [TestMethod]
    public void IdsAreIssuedInOrderAndTheSameInstanceKeepsItsId()
    {
        var builder = new DisplayListBuilder(BuilderFixtures.Page);

        PathId first = builder.AddPath(BuilderFixtures.Triangle);
        PathId second = builder.AddPath(BuilderFixtures.Square);
        PathId again = builder.AddPath(BuilderFixtures.Triangle);

        Assert.AreEqual(new PathId(0), first);
        Assert.AreEqual(new PathId(1), second);
        Assert.AreEqual(first, again);
        Assert.AreEqual(new PaintId(0), builder.AddPaint(BuilderFixtures.Red));
        Assert.AreEqual(new StrokeId(0), builder.AddStroke(BuilderFixtures.Thin));
    }

    [TestMethod]
    public void IdsOfAFinishedPageAreNotIssuedByTheNextPage()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.Build();

        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => builder.PushClip(new PathId(0)));

        Assert.AreEqual("path", exception.ParamName);
        Assert.AreEqual(0, builder.CommandCount);
    }

    [TestMethod]
    public void TheMessageOfAMissingIdNamesTheKindTheIndexAndTheCount()
    {
        DisplayListBuilder builder = NewBuilder();

        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => builder.FillPath(new PathId(0), new PaintId(3)));

        StringAssert.Contains(exception.Message, "paint 3 was not issued by this builder, which has 1 paints");
        StringAssert.Contains(exception.Message, "AddPaint");
    }

    [TestMethod]
    public void NullResourcesAreRejected()
    {
        DisplayListBuilder builder = NewBuilder();

        Assert.AreEqual("path", Assert.Throws<ArgumentNullException>(() => builder.AddPath(null!)).ParamName);
        Assert.AreEqual("paint", Assert.Throws<ArgumentNullException>(() => builder.AddPaint(null!)).ParamName);
        Assert.AreEqual("stroke", Assert.Throws<ArgumentNullException>(() => builder.AddStroke(null!)).ParamName);
    }

    [TestMethod]
    public void DrawGlyphRunNeedsBothStrokeAndStrokePaintOrNeither()
    {
        DisplayListBuilder builder = NewBuilder();

        Assert.Throws<ArgumentException>(() => builder.DrawGlyphRun(new GlyphRunId(0), null, new StrokeId(0)));
        Assert.Throws<ArgumentException>(() => builder.DrawGlyphRun(new GlyphRunId(0), null, null, new PaintId(0)));
        Assert.AreEqual(0, builder.CommandCount);
    }

    [TestMethod]
    public void InterpolationAndFillRuleOutsideTheEnumerationAreRejected()
    {
        DisplayListBuilder builder = NewBuilder();

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.DrawImage(new ImageId(0), s_move, s_unit, (ImageInterpolation)77));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.FillPath(new PathId(0), new PaintId(0), (FillRule)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.PushClip(new PathId(0), (FillRule)9));
        Assert.AreEqual(0, builder.CommandCount);
    }

    // The values below are validated when they are created, so they never reach the builder; the exception names the field there.
    // The rows pin the messages that FR-DLS-013 asks for.
    [TestMethod]
    public void InvalidStrokesCannotBeCreatedSoTheyCannotReachTheBuilder()
    {
        ArgumentException negative = Assert.Throws<ArgumentException>(() => new StrokeStyle(-1f));
        Assert.AreEqual("width", negative.ParamName);
        StringAssert.Contains(negative.Message, "Width");

        ArgumentException odd = Assert.Throws<ArgumentException>(() => new StrokeStyle(1f, dashArray: [1f, 2f, 3f]));
        Assert.AreEqual("dashArray", odd.ParamName);
        StringAssert.Contains(odd.Message, "DashArray");

        ArgumentException zero = Assert.Throws<ArgumentException>(() => new StrokeStyle(1f, dashArray: [1f, 2f, 3f, 0f]));
        Assert.AreEqual("dashArray", zero.ParamName);
        StringAssert.Contains(zero.Message, "DashArray[3]");

        ArgumentException nan = Assert.Throws<ArgumentException>(() => new StrokeStyle(1f, dashArray: [1f, float.NaN]));
        StringAssert.Contains(nan.Message, "DashArray[1]");
    }

    [TestMethod]
    public void InvalidLayerParametersPaintsAndGradientsCannotBeCreatedSoTheyCannotReachTheBuilder()
    {
        Assert.AreEqual("opacity", Assert.Throws<ArgumentOutOfRangeException>(() => new LayerParams(1.5f)).ParamName);
        Assert.AreEqual("opacity", Assert.Throws<ArgumentOutOfRangeException>(() => new LayerParams(-0.5f)).ParamName);
        Assert.AreEqual("opacity", Assert.Throws<ArgumentOutOfRangeException>(() => new LayerParams(float.NaN)).ParamName);
        Assert.AreEqual("color", Assert.Throws<ArgumentOutOfRangeException>(() => new SolidPaint(new ColorF(float.NaN, 0f, 0f, 1f))).ParamName);
        Assert.AreEqual("stops", Assert.Throws<ArgumentException>(() => GradientStops.Create([])).ParamName);
    }
}
