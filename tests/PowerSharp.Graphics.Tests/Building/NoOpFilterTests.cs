// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

// FR-DLS-018: the builder does not record commands that cannot change a pixel, never drops Link, tag, artifact and element
// commands, and counts what it dropped.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-018")]
public sealed class NoOpFilterTests
{
    private static readonly Path s_rectangle = new PathBuilder()
        .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).LineTo(new Vector2(4f, 4f)).LineTo(new Vector2(0f, 4f)).Close().ToPath();

    private static readonly Path s_farRectangle = new PathBuilder()
        .MoveTo(new Vector2(100f, 100f)).LineTo(new Vector2(110f, 100f)).LineTo(new Vector2(110f, 110f)).LineTo(new Vector2(100f, 110f)).Close().ToPath();

    private static DisplayListBuilder NewBuilder()
    {
        return BuilderFixtures.NewBuilder();
    }

    private static Opcode[] Opcodes(DisplayList list)
    {
        return list.Commands.ToArray().Select(static command => command.Opcode).ToArray();
    }

    private static LayerParams Invisible()
    {
        return new LayerParams(0f);
    }

    // ------------------------------------------------------------------ empty paths

    [TestMethod]
    public void Fill_OfAnEmptyPath_IsDropped()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.FillPath(builder.AddPath(Path.Empty), builder.AddPaint(BuilderFixtures.Red));

        DisplayList list = builder.Build();

        Assert.AreEqual(0, list.CommandCount);
        Assert.AreEqual(1, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Stroke_OfAnEmptyPath_IsDropped_WhateverTheStroke()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId empty = builder.AddPath(Path.Empty);
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        builder.StrokePath(empty, builder.AddStroke(BuilderFixtures.Thin), red);
        builder.StrokePath(empty, builder.AddStroke(new StrokeStyle(0f)), red);

        DisplayList list = builder.Build();

        Assert.AreEqual(0, list.CommandCount);
        Assert.AreEqual(2, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Fill_OfAPathWithAreaOrADegenerateLine_IsKept()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        builder.FillPath(builder.AddPath(BuilderFixtures.Triangle), red);
        builder.FillPath(builder.AddPath(new PathBuilder().MoveTo(Vector2.Zero).LineTo(Vector2.Zero).ToPath()), red);

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.FillPath }, Opcodes(list));
        Assert.AreEqual(0, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Fill_OfATransparentColor_IsKept()
    {
        // Only what the requirement lists is dropped: the content of a paint is not inspected.
        DisplayListBuilder builder = NewBuilder();
        builder.FillPath(new PathId(0), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0f))));

        DisplayList list = builder.Build();

        Assert.AreEqual(1, list.CommandCount);
        Assert.AreEqual(0, list.DroppedCommandCount);
    }

    [TestMethod]
    public void EmptyPath_IsStillValidated_BeforeItIsDropped()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId empty = builder.AddPath(Path.Empty);

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.FillPath(empty, new PaintId(5)));

        Assert.AreEqual("paint", exception.ParamName);
        Assert.AreEqual(0, builder.Build().DroppedCommandCount);
    }

    // ------------------------------------------------------------------ empty clips

    [TestMethod]
    public void Drawing_InsideAClipOfAnEmptyPath_IsDropped_AndTheClipScopeIsKept()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        PathId square = new(1);
        builder.PushClip(builder.AddPath(Path.Empty));
        builder.FillPath(square, red);
        builder.StrokePath(square, builder.AddStroke(BuilderFixtures.Thin), red);
        builder.DrawImage(builder.AddImage(new object()), Matrix3x2.Identity, new RectangleF(0f, 0f, 1f, 1f));
        builder.DrawGlyphRun(new GlyphRunId(0), red);
        builder.DrawList(OneFillSubList(builder));
        builder.PopClip();
        builder.FillPath(square, red);

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.PushClip, Opcode.PopClip, Opcode.FillPath }, Opcodes(list));
        Assert.AreEqual(5, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Drawing_InsideClipsThatDoNotOverlap_IsDropped()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        PathId near = builder.AddPath(s_rectangle);
        PathId far = builder.AddPath(s_farRectangle);
        using (builder.Clip(near))
        {
            builder.FillPath(near, red);
            using (builder.Clip(far))
            {
                builder.FillPath(near, red);
                builder.FillPath(far, red);
            }

            builder.FillPath(far, red);
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(2, list.Commands.ToArray().Count(static command => command.Opcode == Opcode.FillPath), "The fill in the clip of the page and the one outside the inner clip stay.");
        Assert.AreEqual(2, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Drawing_OutsideTheClipButInsideItsBounds_IsKept()
    {
        // Only a clip whose bounds are empty drops what is drawn inside it; a fill that merely lies outside a non-empty clip is kept.
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        using (builder.Clip(builder.AddPath(s_rectangle)))
        {
            builder.FillPath(builder.AddPath(s_farRectangle), red);
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(3, list.CommandCount);
        Assert.AreEqual(0, list.DroppedCommandCount);
        Assert.AreEqual(default, list.GetCommandBounds(1));
    }

    [TestMethod]
    public void Drawing_AfterAnEmptyClipEnds_IsKept()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        using (builder.Clip(builder.AddPath(Path.Empty)))
        {
            builder.FillPath(new PathId(0), red);
        }

        builder.FillPath(new PathId(0), red);

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.PushClip, Opcode.PopClip, Opcode.FillPath }, Opcodes(list));
        Assert.AreEqual(1, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Links_InsideAnEmptyClip_AreKept()
    {
        DisplayListBuilder builder = NewBuilder();
        LinkId target = builder.AddLink(new object());
        using (builder.Clip(builder.AddPath(Path.Empty)))
        using (builder.Tag(new TagId(0)))
        using (builder.Artifact(ArtifactKind.Layout))
        using (builder.Element("slide:256/shape:2"))
        {
            builder.Link(new PathId(1), target);
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(9, list.CommandCount);
        Assert.AreEqual(0, list.DroppedCommandCount);
    }

    // ------------------------------------------------------------------ opacity 0

    [TestMethod]
    public void Layer_WithOpacityZero_IsDroppedWithItsContent()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        builder.FillPath(new PathId(0), red);
        using (builder.Layer(Invisible()))
        {
            builder.FillPath(new PathId(0), red);
            builder.StrokePath(new PathId(1), builder.AddStroke(BuilderFixtures.Thin), red);
            builder.DrawImage(builder.AddImage(new object()), Matrix3x2.Identity, new RectangleF(0f, 0f, 1f, 1f));
            builder.DrawGlyphRun(new GlyphRunId(0), red);
        }

        builder.FillPath(new PathId(1), red);

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.FillPath }, Opcodes(list));

        // The layer's opening and closing command and the four drawing commands inside it.
        Assert.AreEqual(6, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Layer_WithOpacityZero_KeepsLinksTagsArtifactsElementsAndTransforms()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        LinkId target = builder.AddLink(new object());
        PathId region = builder.AddPath(s_rectangle);
        using (builder.Layer(Invisible()))
        {
            builder.FillPath(region, red);
            builder.Link(region, target);
            using (builder.Transform(Matrix3x2.CreateTranslation(20f, 30f)))
            using (builder.Tag(new TagId(1)))
            using (builder.Artifact(ArtifactKind.Pagination))
            using (builder.Element("slide:256/shape:9"))
            {
                builder.FillPath(region, red);
                builder.Link(region, target);
            }
        }

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(
            new[]
            {
                Opcode.Link, Opcode.PushTransform, Opcode.BeginTag, Opcode.BeginArtifact, Opcode.BeginElement, Opcode.Link,
                Opcode.EndElement, Opcode.EndArtifact, Opcode.EndTag, Opcode.PopTransform,
            },
            Opcodes(list));

        // PushLayer, PopLayer and the two fills.
        Assert.AreEqual(4, list.DroppedCommandCount);

        // The link inside the transform is placed by the transform; the other one is not.
        Assert.AreEqual(new RectangleF(0f, 0f, 4f, 4f), list.GetCommandBounds(0));
        Assert.AreEqual(new RectangleF(20f, 30f, 4f, 4f), list.GetCommandBounds(5));
        Assert.AreEqual(new RectangleF(20f, 30f, 4f, 4f), list.GetCommandBounds(4), "The element has the bounds of its link.");
    }

    [TestMethod]
    public void Layer_WithOpacityZero_DropsNestedLayersAndClipsButKeepsTheirLinks()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        LinkId target = builder.AddLink(new object());
        using (builder.Layer(Invisible()))
        using (builder.Layer(new LayerParams(0.5f)))
        using (builder.Clip(new PathId(0)))
        using (builder.ClipGlyphs(new GlyphRunId(0)))
        using (builder.Layer(Invisible()))
        {
            builder.FillPath(new PathId(0), red);
            builder.Link(new PathId(1), target);
        }

        builder.FillPath(new PathId(0), red);

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.Link, Opcode.FillPath }, Opcodes(list));

        // Five scopes dropped with an opening and a closing command each, and the fill inside them.
        Assert.AreEqual(11, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Layer_WithOpacityBelowOne_IsKept()
    {
        DisplayListBuilder builder = NewBuilder();
        using (builder.Layer(new LayerParams(float.Epsilon)))
        {
            builder.FillPath(new PathId(0), builder.AddPaint(BuilderFixtures.Red));
        }

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.PushLayer, Opcode.FillPath, Opcode.PopLayer }, Opcodes(list));
        Assert.AreEqual(0, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Layer_WithNegativeZeroOpacity_IsDropped()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(-0f));
        builder.PopLayer();

        DisplayList list = builder.Build();

        Assert.AreEqual(0, list.CommandCount);
        Assert.AreEqual(2, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Layer_WithOpacityZero_DoesNotHideWhatFollowsIt()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        builder.PushLayer(Invisible());
        builder.PushLayer(Invisible());
        builder.PopLayer();
        builder.FillPath(new PathId(0), red);
        builder.PopLayer();
        builder.FillPath(new PathId(0), red);

        DisplayList list = builder.Build();

        Assert.AreEqual(1, list.CommandCount, "The inner layer closing does not end the hiding of the outer layer; the outer layer closing does.");
        Assert.AreEqual(5, list.DroppedCommandCount);
    }

    // ------------------------------------------------------------------ balance and counting

    [TestMethod]
    public void DroppedScopes_AreStillCheckedForBalance()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Invisible());

        InvalidOperationException mismatch = Assert.ThrowsExactly<InvalidOperationException>(builder.PopClip);
        StringAssert.Contains(mismatch.Message, nameof(Opcode.PopClip));
        StringAssert.Contains(mismatch.Message, nameof(Opcode.PushLayer));

        InvalidOperationException open = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());
        StringAssert.Contains(open.Message, nameof(Opcode.PushLayer));

        builder.PopLayer();
        Assert.AreEqual(0, builder.Build().CommandCount);
    }

    [TestMethod]
    public void DroppedScopes_CanBeClosedOnlyOnceAndInOrder()
    {
        DisplayListBuilder builder = NewBuilder();
        InvalidOperationException none = Assert.ThrowsExactly<InvalidOperationException>(builder.PopLayer);
        StringAssert.Contains(none.Message, "no open scope");

        BuilderScope outer = builder.Layer(Invisible());
        BuilderScope inner = builder.Clip(new PathId(0));

        InvalidOperationException early = ThrowsOnDispose(outer);
        StringAssert.Contains(early.Message, "is still open");
        inner.Dispose();
        outer.Dispose();

        InvalidOperationException again = ThrowsOnDispose(outer);
        StringAssert.Contains(again.Message, "already closed");
        Assert.AreEqual(0, builder.ScopeDepth);
        Assert.AreEqual(4, builder.Build().DroppedCommandCount);
    }

    [TestMethod]
    public void DroppedCommands_TakeNoRoomUnderTheCommandLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxDisplayListCommands = 2 };
        DisplayListBuilder builder = new(BuilderFixtures.Page, limits: limits);
        PathId empty = builder.AddPath(Path.Empty);
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        for (int i = 0; i < 10; i++)
        {
            builder.FillPath(empty, red);
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(0, list.CommandCount);
        Assert.AreEqual(10, list.DroppedCommandCount);
    }

    [TestMethod]
    public void Build_ResetsTheCount()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.FillPath(builder.AddPath(Path.Empty), builder.AddPaint(BuilderFixtures.Red));

        Assert.AreEqual(1, builder.Build().DroppedCommandCount);
        Assert.AreEqual(0, builder.Build().DroppedCommandCount);
    }

    [TestMethod]
    public void SubList_Drops_AreCountedByThePageThatIsBuilt()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        PathId empty = builder.AddPath(Path.Empty);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(empty, red);
        sub.FillPath(new PathId(0), red);
        using (sub.Layer(Invisible()))
        {
            sub.FillPath(new PathId(0), red);
        }

        SubListId id = sub.EndSubList();
        builder.DrawList(id);
        builder.FillPath(empty, red);

        DisplayList list = builder.Build();

        Assert.AreEqual(1, list.CommandCount);
        Assert.AreEqual(1, list.Resources[id].CommandCount);
        Assert.AreEqual(1 + 3 + 1, list.DroppedCommandCount);
    }

    [TestMethod]
    public void SubList_ThatIsNeverFinished_CountsNothing()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Path.Empty), builder.AddPaint(BuilderFixtures.Red));

        Assert.AreEqual(0, builder.Build().DroppedCommandCount);
    }

    [TestMethod]
    public void ImportedList_AddsItsDroppedCountToThePage()
    {
        DisplayListBuilder source = NewBuilder();
        source.FillPath(source.AddPath(Path.Empty), source.AddPaint(BuilderFixtures.Red));
        source.FillPath(new PathId(0), new PaintId(0));
        DisplayList imported = source.Build();

        DisplayListBuilder page = NewBuilder();
        SubListId id = page.ImportSubList(imported);
        page.DrawList(id);
        DisplayList list = page.Build();

        Assert.AreEqual(1, imported.DroppedCommandCount);
        Assert.AreEqual(1, list.DroppedCommandCount);
        Assert.AreEqual(1, list.Resources[id].CommandCount);
    }

    [TestMethod]
    public void Build_IsDeterministic()
    {
        static DisplayList Make()
        {
            DisplayListBuilder builder = NewBuilder();
            PaintId red = builder.AddPaint(BuilderFixtures.Red);
            using (builder.Layer(Invisible()))
            {
                builder.FillPath(new PathId(0), red);
                builder.Link(new PathId(1), builder.AddLink(new object()));
            }

            builder.FillPath(builder.AddPath(Path.Empty), red);
            return builder.Build();
        }

        DisplayList first = Make();
        DisplayList second = Make();

        CollectionAssert.AreEqual(Opcodes(first), Opcodes(second));
        Assert.AreEqual(first.DroppedCommandCount, second.DroppedCommandCount);
        Assert.AreEqual(4, first.DroppedCommandCount, "The layer's two commands, the fill inside it and the fill of the empty path.");
    }

    // A ref struct cannot be captured by a lambda, so the throwing call is made here.
    private static InvalidOperationException ThrowsOnDispose(BuilderScope scope)
    {
        try
        {
            scope.Dispose();
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }

        Assert.Fail("Dispose was expected to throw InvalidOperationException.");
        return null!;
    }

    // A finished sub-list with one visible fill, to draw inside a clip.
    private static SubListId OneFillSubList(DisplayListBuilder builder)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(new PathId(1), builder.AddPaint(BuilderFixtures.Blue));
        return sub.EndSubList();
    }
}
