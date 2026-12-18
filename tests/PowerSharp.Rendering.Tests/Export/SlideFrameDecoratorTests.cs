// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Export;

// SlideFrameDecorator and SlideFrameStyle (T27.02.04, FR-PDF-015, FR-PDF-016, spec 27 section 6.12). The expected texts are written by hand
// from the PSDL text grammar (docs/formats/psdl-text.md) and the formula of section 6.12: the frame rectangle is [w/2, w/2, W - w, H - w].
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-015")]
[Requirement("FR-PDF-016")]
public sealed class SlideFrameDecoratorTests
{
    private static readonly SizeF s_slide = new(960f, 540f);

    // ------------------------------------------------------------------ the text of the result

    [TestMethod]
    public void AddFrame_DefaultStyle_WritesTheContentAsASubListAndAOnePointBlackFrame()
    {
        DisplayList page = RedSquarePage();

        DisplayList framed = SlideFrameDecorator.AddFrame(page, new SlideFrameStyle());

        const string Expected =
            "psdl-text 1\n" +
            "page Slide 0 \"\"\n" +
            "size 960 540\n" +
            "background rgba(1 1 1 1)\n" +
            "sub1 = {\n" +
            "  path1 = M 100 100 L 200 100 L 200 200 L 100 200 Z\n" +
            "  paint1 = Solid rgba(1 0 0 1)\n" +
            "  FillPath path1 paint1 NonZero\n" +
            "}\n" +
            "DrawList sub1 [1 0 0 1 0 0]\n" +
            "BeginArtifact Layout\n" +
            "  path2 = M 0.5 0.5 L 959.5 0.5 L 959.5 539.5 L 0.5 539.5 Z\n" +
            "  stroke1 = width 1\n" +
            "  paint2 = Solid rgba(0 0 0 1)\n" +
            "  StrokePath path2 stroke1 paint2\n" +
            "EndArtifact\n";
        Assert.AreEqual(Expected, DisplayListTextWriter.ToText(framed));
    }

    [TestMethod]
    public void AddFrame_WidthFour_InsetsTheRectangleByTwoPoints()
    {
        DisplayList framed = SlideFrameDecorator.AddFrame(RedSquarePage(), new SlideFrameStyle(new ColorF(0f, 0f, 1f, 1f), 4f));

        string text = DisplayListTextWriter.ToText(framed);

        // [2, 2, 960 - 4, 540 - 4]: the corners are (2, 2), (958, 2), (958, 538) and (2, 538).
        StringAssert.Contains(text, "  path2 = M 2 2 L 958 2 L 958 538 L 2 538 Z\n");
        StringAssert.Contains(text, "  stroke1 = width 4\n");
        StringAssert.Contains(text, "  paint2 = Solid rgba(0 0 1 1)\n");
        StringAssert.EndsWith(text, "  StrokePath path2 stroke1 paint2\nEndArtifact\n");
    }

    [TestMethod]
    public void AddFrame_NonSquarePageWithTranslucentColor_UsesBothPageDimensions()
    {
        DisplayList page = new DisplayListBuilder(new SizeF(300f, 200f)).Build();

        DisplayList framed = SlideFrameDecorator.AddFrame(page, new SlideFrameStyle(new ColorF(0.25f, 0.5f, 0.75f, 0.5f), 10f));

        const string Expected =
            "psdl-text 1\n" +
            "page Slide 0 \"\"\n" +
            "size 300 200\n" +
            "background none\n" +
            "sub1 = {\n" +
            "}\n" +
            "DrawList sub1 [1 0 0 1 0 0]\n" +
            "BeginArtifact Layout\n" +
            "  path1 = M 5 5 L 295 5 L 295 195 L 5 195 Z\n" +
            "  stroke1 = width 10\n" +
            "  paint1 = Solid rgba(0.25 0.5 0.75 0.5)\n" +
            "  StrokePath path1 stroke1 paint1\n" +
            "EndArtifact\n";
        Assert.AreEqual(Expected, DisplayListTextWriter.ToText(framed));
    }

    [TestMethod]
    public void AddFrame_FractionalWidth_InsetsByHalfTheWidth()
    {
        DisplayList page = new DisplayListBuilder(new SizeF(100f, 50f)).Build();

        string text = DisplayListTextWriter.ToText(SlideFrameDecorator.AddFrame(page, new SlideFrameStyle(new ColorF(0f, 0f, 0f, 1f), 0.5f)));

        // [0.25, 0.25, 99.5, 49.5]
        StringAssert.Contains(text, "  path1 = M 0.25 0.25 L 99.75 0.25 L 99.75 49.75 L 0.25 49.75 Z\n");
        StringAssert.Contains(text, "  stroke1 = width 0.5\n");
    }

    [TestMethod]
    public void AddFrame_FrameWiderThanThePage_FollowsTheFormulaWithoutClamping()
    {
        DisplayList page = new DisplayListBuilder(new SizeF(8f, 6f)).Build();

        string text = DisplayListTextWriter.ToText(SlideFrameDecorator.AddFrame(page, new SlideFrameStyle(new ColorF(0f, 0f, 0f, 1f), 10f)));

        // [5, 5, 8 - 10, 6 - 10]: the right and bottom edges are at 3 and 1, so the corners come in the opposite order.
        StringAssert.Contains(text, "  path1 = M 5 5 L 3 5 L 3 1 L 5 1 Z\n");
        StringAssert.Contains(text, "  stroke1 = width 10\n");
    }

    [TestMethod]
    public void AddFrame_RichPage_KeepsEveryCommandOfTheInputInsideTheSubList()
    {
        DisplayList page = RichPage();
        string original = DisplayListTextWriter.ToText(page);
        string[] originalLines = original.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual("size 960 540", originalLines[2]);

        string framed = DisplayListTextWriter.ToText(SlideFrameDecorator.AddFrame(page, new SlideFrameStyle(new ColorF(0f, 1f, 0f, 1f), 2f)));

        // The header, then the whole body of the input indented one level inside sub1, then the draw of sub1 and the frame. The frame's
        // path, stroke and paint are the second of their kind in the page (the input has one path, one paint and one stroke of its own).
        string header = string.Join('\n', originalLines[..4]) + "\n";
        string body = string.Join('\n', originalLines[4..]) + "\n";
        string indented = "  " + body.TrimEnd('\n').Replace("\n", "\n  ", StringComparison.Ordinal) + "\n";
        string expected =
            header +
            "sub1 = {\n" +
            indented +
            "}\n" +
            "DrawList sub1 [1 0 0 1 0 0]\n" +
            "BeginArtifact Layout\n" +
            "  path2 = M 1 1 L 959 1 L 959 539 L 1 539 Z\n" +
            "  stroke2 = width 2\n" +
            "  paint2 = Solid rgba(0 1 0 1)\n" +
            "  StrokePath path2 stroke2 paint2\n" +
            "EndArtifact\n";
        Assert.AreEqual(expected, framed);
    }

    // ------------------------------------------------------------------ the commands of the result

    [TestMethod]
    public void AddFrame_Result_DrawsTheContentThenAStrokeInsideALayoutArtifact()
    {
        DisplayList framed = SlideFrameDecorator.AddFrame(RedSquarePage(), new SlideFrameStyle(new ColorF(0f, 0f, 0f, 1f), 3f));

        Assert.AreEqual(4, framed.CommandCount);
        Assert.AreEqual(Opcode.DrawList, framed.Commands[0].Opcode);
        Assert.AreEqual(Opcode.BeginArtifact, framed.Commands[1].Opcode);
        Assert.AreEqual(ArtifactKind.Layout, framed.Commands[1].AsBeginArtifact().Kind);
        Assert.AreEqual(Opcode.StrokePath, framed.Commands[2].Opcode);
        Assert.AreEqual(Opcode.EndArtifact, framed.Commands[3].Opcode);
        Assert.AreEqual(1, framed.Resources.SubListCount);
    }

    [TestMethod]
    public void AddFrame_Stroke_HasFlatCapsMiterJoinsAndTheStyleWidth()
    {
        DisplayList framed = SlideFrameDecorator.AddFrame(RedSquarePage(), new SlideFrameStyle(new ColorF(0f, 0f, 0f, 1f), 4f));

        StrokePathView stroke = framed.Commands[2].AsStrokePath();
        StrokeStyle style = framed.Resources[stroke.Stroke];

        Assert.AreEqual(4f, style.Width);
        Assert.AreEqual(StrokeCap.Flat, style.Cap);
        Assert.AreEqual(StrokeJoin.Miter, style.Join);
        Assert.IsFalse(style.IsDashed);
        var paint = (SolidPaint)framed.Resources[stroke.Paint];
        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), paint.Color);
    }

    [TestMethod]
    public void AddFrame_Result_HasThePageSizeBackgroundAndDescriptionOfTheInput()
    {
        var info = new PageInfo(Graphics.PageKind.Slide, 6, "Seven", "de-DE", "slide:7");
        var background = new ColorF(0.1f, 0.2f, 0.3f, 1f);
        DisplayList page = new DisplayListBuilder(new SizeF(720f, 405f), info, background).Build();

        DisplayList framed = SlideFrameDecorator.AddFrame(page, new SlideFrameStyle());

        Assert.AreEqual(new SizeF(720f, 405f), framed.PageSize);
        Assert.AreEqual(info, framed.Info);
        Assert.AreEqual(background, framed.Background);
    }

    [TestMethod]
    public void AddFrame_PageWithoutBackground_StaysTransparent()
    {
        DisplayList page = new DisplayListBuilder(new SizeF(10f, 10f)).Build();

        DisplayList framed = SlideFrameDecorator.AddFrame(page, new SlideFrameStyle());

        Assert.IsNull(framed.Background);
    }

    // ------------------------------------------------------------------ the input and determinism

    [TestMethod]
    public void AddFrame_Input_IsNotChanged()
    {
        DisplayList page = RichPage();
        string textBefore = DisplayListTextWriter.ToText(page);
        UInt128 hashBefore = page.ContentHash;
        int commands = page.CommandCount;
        int paths = page.Resources.PathCount;

        DisplayList framed = SlideFrameDecorator.AddFrame(page, new SlideFrameStyle(new ColorF(1f, 0f, 1f, 1f), 6f));

        Assert.AreNotSame(page, framed);
        Assert.AreEqual(textBefore, DisplayListTextWriter.ToText(page));
        Assert.AreEqual(hashBefore, page.ContentHash);
        Assert.AreEqual(commands, page.CommandCount);
        Assert.AreEqual(paths, page.Resources.PathCount);
        Assert.AreNotEqual(hashBefore, framed.ContentHash);
    }

    [TestMethod]
    public void AddFrame_SameInput_GivesIdenticalResults()
    {
        var style = new SlideFrameStyle(new ColorF(0.5f, 0.5f, 0.5f, 1f), 2f);

        DisplayList first = SlideFrameDecorator.AddFrame(RichPage(), style);
        DisplayList second = SlideFrameDecorator.AddFrame(RichPage(), style);

        Assert.AreEqual(first.ContentHash, second.ContentHash);
        Assert.AreEqual(DisplayListTextWriter.ToText(first), DisplayListTextWriter.ToText(second));
    }

    [TestMethod]
    public void AddFrame_FramedPageFramedAgain_NestsTheFirstResultAsASubList()
    {
        DisplayList once = SlideFrameDecorator.AddFrame(RedSquarePage(), new SlideFrameStyle());

        DisplayList twice = SlideFrameDecorator.AddFrame(once, new SlideFrameStyle(new ColorF(1f, 0f, 0f, 1f), 2f));

        Assert.AreEqual(4, twice.CommandCount);
        Assert.AreEqual(Opcode.DrawList, twice.Commands[0].Opcode);
        Assert.AreEqual(ArtifactKind.Layout, twice.Commands[1].AsBeginArtifact().Kind);
        Assert.AreEqual(2, twice.Resources.SubListCount);
    }

    // ------------------------------------------------------------------ limits and arguments

    [TestMethod]
    public void AddFrame_WithLimitsThatFitTheFourCommandsOfThePage_Succeeds()
    {
        var limits = new ResourceLimits { MaxDisplayListCommands = 4 };

        DisplayList framed = SlideFrameDecorator.AddFrame(new DisplayListBuilder(s_slide).Build(), new SlideFrameStyle(), diagnostics: null, limits);

        Assert.AreEqual(4, framed.CommandCount);
    }

    [TestMethod]
    public void AddFrame_WithLimitsThatAreTooSmallForTheFrame_ThrowsALimitException()
    {
        var limits = new ResourceLimits { MaxDisplayListCommands = 3 };

        Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SlideFrameDecorator.AddFrame(new DisplayListBuilder(s_slide).Build(), new SlideFrameStyle(), diagnostics: null, limits));
    }

    [TestMethod]
    public void AddFrame_NullArguments_Throw()
    {
        DisplayList page = RedSquarePage();

        Assert.ThrowsExactly<ArgumentNullException>(() => SlideFrameDecorator.AddFrame(null!, new SlideFrameStyle()));
        Assert.ThrowsExactly<ArgumentNullException>(() => SlideFrameDecorator.AddFrame(page, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => SlideFrameDecorator.AddFrame(null!, new SlideFrameStyle(), null, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => SlideFrameDecorator.AddFrame(page, null!, null, null));
    }

    // ------------------------------------------------------------------ the style

    [TestMethod]
    public void Style_Default_IsBlackAndOnePoint()
    {
        var style = new SlideFrameStyle();

        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), style.Color);
        Assert.AreEqual(1f, style.WidthPoints);
    }

    [TestMethod]
    public void Style_ColorOnly_DefaultsTheWidthToOnePoint()
    {
        var style = new SlideFrameStyle(new ColorF(1f, 0f, 0f, 1f));

        Assert.AreEqual(1f, style.WidthPoints);
    }

    [TestMethod]
    public void Style_With_CopiesAndKeepsTheOtherValue()
    {
        var style = new SlideFrameStyle(new ColorF(1f, 0f, 0f, 1f), 3f);

        SlideFrameStyle wider = style with { WidthPoints = 5f };
        SlideFrameStyle green = style with { Color = new ColorF(0f, 1f, 0f, 1f) };

        Assert.AreEqual(new ColorF(1f, 0f, 0f, 1f), wider.Color);
        Assert.AreEqual(5f, wider.WidthPoints);
        Assert.AreEqual(3f, green.WidthPoints);
        Assert.AreEqual(3f, style.WidthPoints);
    }

    [TestMethod]
    public void Style_EqualValues_AreEqual()
    {
        var left = new SlideFrameStyle(new ColorF(1f, 0f, 0f, 1f), 3f);
        var right = new SlideFrameStyle(new ColorF(1f, 0f, 0f, 1f), 3f);

        Assert.AreEqual(left, right);
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
        Assert.AreNotEqual(left, left with { WidthPoints = 4f });
    }

    [TestMethod]
    public void Style_Deconstruct_GivesColorAndWidth()
    {
        (ColorF color, float width) = new SlideFrameStyle(new ColorF(0f, 0f, 1f, 1f), 2.5f);

        Assert.AreEqual(new ColorF(0f, 0f, 1f, 1f), color);
        Assert.AreEqual(2.5f, width);
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-1f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    public void Style_WidthThatIsNotPositiveAndFinite_Throws(float width)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideFrameStyle(new ColorF(0f, 0f, 0f, 1f), width));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideFrameStyle { WidthPoints = width });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideFrameStyle() with { WidthPoints = width });
    }

    [TestMethod]
    public void Style_ColorWithANonFiniteComponent_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideFrameStyle(new ColorF(float.NaN, 0f, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideFrameStyle(new ColorF(0f, float.PositiveInfinity, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideFrameStyle(new ColorF(0f, 0f, float.NegativeInfinity, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideFrameStyle() with { Color = new ColorF(0f, 0f, 0f, float.NaN) });
    }

    // ------------------------------------------------------------------ pages used above

    private static DisplayList RedSquarePage()
    {
        var builder = new DisplayListBuilder(s_slide, background: new ColorF(1f, 1f, 1f, 1f));
        PathId square = builder.AddPath(Rectangle(100f, 100f, 200f, 200f));
        builder.FillPath(square, builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        return builder.Build();
    }

    // A transform, an element, a stroke, a Pagination artifact and a slide description: every kind of scope that a slide page holds, with
    // one path, one paint and one stroke of the input's own besides the ones of the nested content.
    private static DisplayList RichPage()
    {
        var builder = new DisplayListBuilder(s_slide, new PageInfo(Graphics.PageKind.Slide, 2, "Three", "en-US", "slide:3"), new ColorF(1f, 1f, 1f, 1f));
        PathId square = builder.AddPath(Rectangle(10f, 10f, 110f, 60f));
        PaintId blue = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        StrokeId line = builder.AddStroke(new StrokeStyle(3f, StrokeCap.Round, StrokeJoin.Round));
        using (builder.Element("slide:3/shape:1"))
        using (builder.Transform(Matrix3x2.CreateTranslation(20f, 30f)))
        {
            builder.FillPath(square, blue);
            builder.StrokePath(square, line, blue);
        }

        using (builder.Artifact(ArtifactKind.Pagination))
        {
            builder.FillPath(square, blue, FillRule.EvenOdd);
        }

        return builder.Build();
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
}
