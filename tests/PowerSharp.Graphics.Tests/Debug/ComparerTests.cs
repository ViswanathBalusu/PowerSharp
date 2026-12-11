// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Debug;

// DisplayListComparer (T03.09.05, FR-DLS-094): equal lists, the scope path and the field of the first difference for every kind of value,
// the numbers at the resolution of the text, the resources matched by use, the sub-lists, and a sweep over every number of a list that has
// every kind of resource, checked against the text of the writer (two lists are equal exactly when their texts are).
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-094")]
public sealed class ComparerTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);

    // ------------------------------------------------------------------ equal lists

    [TestMethod]
    public void EqualLists_BuiltIndependently_HaveNoDifference()
    {
        Assert.IsNull(DisplayListComparer.FindFirstDifference(new Scene().Build(), new Scene().Build()));
    }

    [TestMethod]
    public void TheSameList_HasNoDifference()
    {
        DisplayList list = new Scene().Build();

        Assert.IsNull(DisplayListComparer.FindFirstDifference(list, list));
    }

    [TestMethod]
    public void EmptyLists_HaveNoDifference()
    {
        DisplayList a = new DisplayListBuilder(new SizeF(10f, 10f)).Build();
        DisplayList b = new DisplayListBuilder(new SizeF(10f, 10f)).Build();

        Assert.IsNull(DisplayListComparer.FindFirstDifference(a, b));
    }

    [TestMethod]
    public void ListsBuiltInAnotherOrderWithOtherResourceIds_HaveNoDifference()
    {
        DisplayList first = BuildTwoShapes(pathsFirst: true, decoys: false);
        DisplayList second = BuildTwoShapes(pathsFirst: false, decoys: true);

        Assert.AreNotEqual(first.Resources.PathCount, second.Resources.PathCount, "The second list holds resources that no command reaches.");
        Assert.IsNull(DisplayListComparer.FindFirstDifference(first, second));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(second, first));
    }

    [TestMethod]
    public void NumbersThatRoundToTheSameStep_AreEqual()
    {
        // 1/16384 is a quarter of a step of 1/4096, so 100 and 100 + 1/16384 are the same number of the text; so are 0.5 and a tiny change of it.
        var scene = new Scene { PathTopRight = 100f + (1f / 16384f), ImageOpacity = 0.5f + (1f / 16384f), NegativeZero = true };

        Assert.IsNull(DisplayListComparer.FindFirstDifference(new Scene().Build(), scene.Build()));
    }

    [TestMethod]
    public void NumbersOneStepApart_Differ()
    {
        var scene = new Scene { ImageOpacity = 0.5f + (1f / 4096f) };

        DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(new Scene().Build(), scene.Build());

        Assert.IsNotNull(difference);
        Assert.AreEqual("opacity", difference.Field);
        Assert.AreEqual("0.5", difference.LeftValue);
        Assert.AreEqual("0.5002", difference.RightValue);
    }

    [TestMethod]
    public void WhatTheTextDoesNotCarry_IsNotCompared()
    {
        // A command the builder drops (an empty path), an absent and an empty effect stack, and the bounds of the commands change nothing in the text.
        var scene = new Scene { DroppedFill = true, EmptyEffectStack = true };
        DisplayList baseline = new Scene().Build();
        DisplayList changed = scene.Build();

        Assert.AreNotEqual(baseline.DroppedCommandCount, changed.DroppedCommandCount);
        Assert.AreEqual(DisplayListTextWriter.ToText(baseline), DisplayListTextWriter.ToText(changed));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(baseline, changed));
    }

    // ------------------------------------------------------------------ the first difference of the task

    [TestMethod]
    public void DifferingStopColorInsideALayer_IsReportedWithItsScopePathAndField()
    {
        // layer[0] { #1 }, layer[1] { #4 }, layer[2] { clip[0] { #8 } }: the fill with the gradient is the 9th command (index 8) of the page.
        DisplayList a = BuildNestedLayers(s_blue);
        DisplayList b = BuildNestedLayers(s_green);

        DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(a, b);

        Assert.IsNotNull(difference);
        Assert.AreEqual("layer[2]/clip[0]/#8", difference.ScopePath);
        Assert.AreEqual(8, difference.CommandIndex);
        Assert.AreEqual("paint.stops[1].color", difference.Field);
        Assert.AreEqual("rgba(0 0 1 1)", difference.LeftValue);
        Assert.AreEqual("rgba(0 1 0 1)", difference.RightValue);
        Assert.AreEqual("layer[2]/clip[0]/#8: paint.stops[1].color differs: rgba(0 0 1 1) and rgba(0 1 0 1)", difference.ToString());
        Assert.AreEqual(Opcode.FillPath, a.Commands[difference.CommandIndex].Opcode);
    }

    [TestMethod]
    public void ExtraCommandAtTheEnd_IsReportedAtItsIndex()
    {
        DisplayList shorter = new Scene().Build();
        DisplayList longer = new Scene { ExtraCommand = true }.Build();
        int index = shorter.CommandCount;

        DisplayListDifference? atRight = DisplayListComparer.FindFirstDifference(shorter, longer);
        DisplayListDifference? atLeft = DisplayListComparer.FindFirstDifference(longer, shorter);

        Assert.IsNotNull(atRight);
        Assert.AreEqual("#" + index, atRight.ScopePath);
        Assert.AreEqual(index, atRight.CommandIndex);
        Assert.AreEqual("opcode", atRight.Field);
        Assert.AreEqual("(none)", atRight.LeftValue);
        Assert.AreEqual("FillPath", atRight.RightValue);
        Assert.IsNotNull(atLeft);
        Assert.AreEqual("#" + index, atLeft.ScopePath);
        Assert.AreEqual("FillPath", atLeft.LeftValue);
        Assert.AreEqual("(none)", atLeft.RightValue);
    }

    [TestMethod]
    public void ExtraCommandInsideAScope_CarriesTheScopesOfItsPlace()
    {
        DisplayList a = BuildClipWithFills(1);
        DisplayList b = BuildClipWithFills(2);

        // The page is: PushClip (0), FillPath (1), [FillPath (2)], PopClip: the second fill of b meets the PopClip of a at index 2.
        DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(a, b);

        Assert.IsNotNull(difference);
        Assert.AreEqual("clip[0]/#2", difference.ScopePath);
        Assert.AreEqual("opcode", difference.Field);
        Assert.AreEqual("PopClip", difference.LeftValue);
        Assert.AreEqual("FillPath", difference.RightValue);
    }

    // ------------------------------------------------------------------ the place of the first difference for each kind of value

    [TestMethod]
    public void EveryKindOfValue_IsReportedAtItsPlaceWithItsValues()
    {
        // The scene (indices of the page): 0 PushTransform, 1 FillPath gradient, 2 StrokePath, 3 PushClip, 4 DrawImage, 5 DrawGlyphRun,
        // 6 PopClip, 7 PopTransform, 8 PushLayer (mask, effects), 9 DrawList inside the layer, 10 PopLayer, then 11 an optional fill.
        // The expected places and values are written by hand from that structure.
        (string Name, Action<Scene> Change, string Path, string Field, string Left, string Right)[] cases =
        [
            ("label", s => s.Label = "other", string.Empty, "info.label", "\"scene\"", "\"other\""),
            ("page size", s => s.Width = 401f, string.Empty, "pageSize", "(400 300)", "(401 300)"),
            ("background", s => s.Background = null, string.Empty, "background", "rgba(1 1 1 1)", "none"),
            ("path point", s => s.PathTopRight = 101f, "transform[0]/#1", "path.points[1]", "(100 0)", "(101 0)"),
            ("stop color", s => s.StopColor = s_green, "transform[0]/#1", "paint.stops[1].color", "rgba(0 0 1 1)", "rgba(0 1 0 1)"),
            ("stop offset", s => s.StopOffset = 0.75f, "transform[0]/#1", "paint.stops[1].offset", "1", "0.75"),
            ("extend mode", s => s.Extend = ExtendMode.Repeat, "transform[0]/#1", "paint.extend", "Pad", "Repeat"),
            ("opcode", s => s.FirstIsStroke = true, "transform[0]/#1", "opcode", "FillPath", "StrokePath"),
            ("stroke width", s => s.StrokeWidth = 3f, "transform[0]/#2", "stroke.width", "2", "3"),
            ("dash entry", s => s.DashGap = 3f, "transform[0]/#2", "stroke.dashArray[1]", "2", "3"),
            ("clip fill rule", s => s.ClipRule = FillRule.EvenOdd, "transform[0]/#3", "fillRule", "NonZero", "EvenOdd"),
            ("image effect", s => s.ImageThreshold = 0.25f, "transform[0]/clip[0]/#4", "image.effects[0].threshold", "0.5", "0.25"),
            ("image opacity", s => s.ImageOpacity = 0.75f, "transform[0]/clip[0]/#4", "opacity", "0.5", "0.75"),
            ("glyph advance", s => s.Advance = 8f, "transform[0]/clip[0]/#5", "glyphRun.glyphs[1].advance", "7", "8"),
            ("layer opacity", s => s.LayerOpacity = 0.75f, "#8", "layer.opacity", "0.5", "0.75"),
            ("layer effect", s => s.ShadowBlur = 4f, "#8", "layer.effects[0].blurRadius", "3", "4"),
            ("layer effect kind", s => s.SecondEffectIsGlow = true, "#8", "layer.effects[1].kind", "Blur", "Glow"),
            ("mask table entry", s => s.TableEntry = 7, "#8", "layer.mask.transferTable[5]", "5", "7"),
            ("mask table", s => s.NoTable = true, "#8", "layer.mask.hasTransferTable", "true", "false"),
            ("mask content", s => s.MaskColor = s_red, "#8", "layer.mask.subList(#0).paint.color", "rgba(1 1 1 1)", "rgba(1 0 0 1)"),
            ("sub-list content", s => s.SubColor = s_green, "layer[0]/#9", "subList(#0).paint.color", "rgba(1 0 0 1)", "rgba(0 1 0 1)"),
            ("sub-list matrix", s => s.SubOffset = 6f, "layer[0]/#9", "transform", "[1 0 0 1 5 5]", "[1 0 0 1 6 5]"),
            ("paint of a second use", s => s.SplitPaint = true, "transform[0]/clip[0]/#5", "fillPaint", "paint2", "a new paint"),
        ];

        foreach ((string name, Action<Scene> change, string path, string field, string left, string right) in cases)
        {
            var scene = new Scene();
            change(scene);
            DisplayList baseline = new Scene().Build();
            DisplayList changed = scene.Build();

            DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(baseline, changed);

            Assert.IsNotNull(difference, name);
            Assert.AreEqual(path, difference.ScopePath, name + " path");
            Assert.AreEqual(field, difference.Field, name + " field");
            Assert.AreEqual(left, difference.LeftValue, name + " left");
            Assert.AreEqual(right, difference.RightValue, name + " right");
            Assert.AreEqual(path.Length == 0 ? -1 : CommandIndexOf(path), difference.CommandIndex, name + " index");
            Assert.AreNotEqual(DisplayListTextWriter.ToText(baseline), DisplayListTextWriter.ToText(changed), name + " text");
        }
    }

    [TestMethod]
    public void TheDifferenceSwapsWithTheLists()
    {
        DisplayList a = new Scene().Build();
        DisplayList b = new Scene { StopColor = s_green }.Build();

        DisplayListDifference forward = DisplayListComparer.FindFirstDifference(a, b)!;
        DisplayListDifference backward = DisplayListComparer.FindFirstDifference(b, a)!;

        Assert.AreEqual(forward.ScopePath, backward.ScopePath);
        Assert.AreEqual(forward.Field, backward.Field);
        Assert.AreEqual(forward.LeftValue, backward.RightValue);
        Assert.AreEqual(forward.RightValue, backward.LeftValue);
    }

    [TestMethod]
    public void WhenSeveralThingsDiffer_TheFirstInDrawingOrderIsReported()
    {
        // The label (the header) comes before the commands; within the commands the earliest command, and within a command its fields in order.
        var scene = new Scene { Label = "x", StopColor = s_green, ImageOpacity = 0.75f };
        Assert.AreEqual("info.label", DisplayListComparer.FindFirstDifference(new Scene().Build(), scene.Build())!.Field);

        scene.Label = "scene";
        DisplayListDifference second = DisplayListComparer.FindFirstDifference(new Scene().Build(), scene.Build())!;
        Assert.AreEqual("paint.stops[1].color", second.Field);
        Assert.AreEqual("transform[0]/#1", second.ScopePath);
    }

    // ------------------------------------------------------------------ resources matched by use

    [TestMethod]
    public void ASharedResourceInOneListAndTwoEqualOnesInTheOther_Differ()
    {
        // Two paints that are the same in the text but not in the bits stay two resources in the builder; the text of that list defines paint2,
        // so it differs from the text of the list that uses one paint twice, and so does the comparison.
        DisplayList shared = new Scene().Build();
        DisplayList split = new Scene { SplitPaint = true }.Build();

        Assert.AreNotEqual(DisplayListTextWriter.ToText(shared), DisplayListTextWriter.ToText(split));
        DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(shared, split);
        Assert.IsNotNull(difference);
        Assert.AreEqual("fillPaint", difference.Field);
        Assert.AreEqual("paint2", difference.LeftValue);
        Assert.AreEqual("a new paint", difference.RightValue);

        DisplayListDifference? reverse = DisplayListComparer.FindFirstDifference(split, shared);
        Assert.IsNotNull(reverse);
        Assert.AreEqual("a new paint", reverse.LeftValue);
        Assert.AreEqual("paint2", reverse.RightValue);
    }

    [TestMethod]
    public void TwoResourcesOfTheFirstListThatTheSecondListSwaps_Differ()
    {
        DisplayList a = BuildTwoFills(swapSecond: false);
        DisplayList b = BuildTwoFills(swapSecond: true);

        DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(a, b);

        Assert.IsNotNull(difference);
        Assert.AreEqual("#1", difference.ScopePath);
        Assert.AreEqual("path", difference.Field);
        Assert.AreEqual("a new path", difference.LeftValue);
        Assert.AreEqual("path1", difference.RightValue);
        Assert.AreNotEqual(DisplayListTextWriter.ToText(a), DisplayListTextWriter.ToText(b));
    }

    // ------------------------------------------------------------------ the sweep over every number

    [TestMethod]
    public void EveryNumberOfAListWithEveryKindOfResource_IsComparedAtTheResolutionOfTheText()
    {
        DisplayList baseline = RichScene.Build(-1, out int numbers);
        string baselineText = DisplayListTextWriter.ToText(baseline);

        Assert.IsGreaterThan(300, numbers, "The list has hundreds of numbers.");
        Assert.IsNull(DisplayListComparer.FindFirstDifference(baseline, RichScene.Build(-1, out _)));

        bool sawSubList = false;
        for (int i = 0; i < numbers; i++)
        {
            DisplayList changed = RichScene.Build(i, out _);

            DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(baseline, changed);

            Assert.IsNotNull(difference, "Number " + i);
            Assert.AreNotEqual(baselineText, DisplayListTextWriter.ToText(changed), "Number " + i + " is in the text.");
            Assert.IsGreaterThan(0, difference.Field.Length, "Number " + i);
            Assert.AreNotEqual(difference.LeftValue, difference.RightValue, "Number " + i + " " + difference);
            sawSubList |= difference.Field.Contains("subList(#", StringComparison.Ordinal);

            DisplayListDifference? reverse = DisplayListComparer.FindFirstDifference(changed, baseline);
            Assert.IsNotNull(reverse, "Number " + i + " reversed");
            Assert.AreEqual(difference.Field, reverse.Field, "Number " + i + " reversed");
            Assert.AreEqual(difference.ScopePath, reverse.ScopePath, "Number " + i + " reversed");
            Assert.AreEqual(difference.LeftValue, reverse.RightValue, "Number " + i + " reversed");
        }

        Assert.IsTrue(sawSubList, "Some numbers are inside sub-lists.");
    }

    [TestMethod]
    public void EveryEnumerationAndFlagOfAListWithEveryKindOfResource_IsCompared()
    {
        DisplayList baseline = RichScene.Build(-1, out _);
        string baselineText = DisplayListTextWriter.ToText(baseline);
        var seen = new HashSet<string>();

        for (int i = 0; i < RichScene.ChoiceCount; i++)
        {
            DisplayList changed = RichScene.BuildWithChoice(i);

            DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(baseline, changed);

            Assert.IsNotNull(difference, "Choice " + i);
            Assert.AreNotEqual(baselineText, DisplayListTextWriter.ToText(changed), "Choice " + i + " is in the text.");
            seen.Add(difference.Field);
        }

        // The choices differ in kind of value, so they do not all end up in one field.
        Assert.IsGreaterThan(20, seen.Count);
    }

    [TestMethod]
    public void NullLists_AreRejected()
    {
        DisplayList list = new Scene().Build();

        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListComparer.FindFirstDifference(null!, list));
        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListComparer.FindFirstDifference(list, null!));
    }

    // ------------------------------------------------------------------ helpers

    // The command index is the number after the last '#' of the path.
    private static int CommandIndexOf(string path)
    {
        return int.Parse(path[(path.LastIndexOf('#') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    private static DisplayList BuildNestedLayers(ColorF stopColor)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f), new PageInfo(PageKind.Slide, 0, "layers"));
        PathId rect = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        PaintId plain = builder.AddPaint(new SolidPaint(s_red));
        PaintId gradient = builder.AddPaint(new LinearGradientPaint(
            new PointF(0f, 0f),
            new PointF(10f, 0f),
            GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, stopColor)])));
        for (int i = 0; i < 2; i++)
        {
            using (builder.Layer(new LayerParams(0.5f)))
            {
                builder.FillPath(rect, plain);
            }
        }

        using (builder.Layer(new LayerParams(0.5f)))
        using (builder.Clip(rect))
        {
            builder.FillPath(rect, gradient);
        }

        return builder.Build();
    }

    private static DisplayList BuildClipWithFills(int fills)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId rect = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        using (builder.Clip(rect))
        {
            for (int i = 0; i < fills; i++)
            {
                builder.FillPath(rect, paint);
            }
        }

        return builder.Build();
    }

    private static DisplayList BuildTwoFills(bool swapSecond)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId first = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        PathId second = builder.AddPath(Rect(20f, 20f, 10f, 10f));
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        builder.FillPath(first, paint);
        builder.FillPath(swapSecond ? first : second, paint);
        return builder.Build();
    }

    private static DisplayList BuildTwoShapes(bool pathsFirst, bool decoys)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f), new PageInfo(PageKind.Slide, 0, "two"));
        if (decoys)
        {
            builder.AddPath(Rect(90f, 90f, 1f, 1f));
            builder.AddStroke(new StrokeStyle(9f));
        }

        PathId a;
        PathId b;
        PaintId red;
        PaintId blue;
        if (pathsFirst)
        {
            a = builder.AddPath(Rect(0f, 0f, 10f, 10f));
            b = builder.AddPath(Rect(20f, 20f, 10f, 10f));
            red = builder.AddPaint(new SolidPaint(s_red));
            blue = builder.AddPaint(new SolidPaint(s_blue));
        }
        else
        {
            blue = builder.AddPaint(new SolidPaint(s_blue));
            red = builder.AddPaint(new SolidPaint(s_red));
            b = builder.AddPath(Rect(20f, 20f, 10f, 10f));
            a = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        }

        builder.FillPath(a, red);
        builder.FillPath(b, blue);
        builder.StrokePath(a, builder.AddStroke(new StrokeStyle(1f)), blue);
        return builder.Build();
    }

    // A page with a transform, a clip, an image, a glyph run, a layer with a soft mask and effects, and a sub-list. Each field is a knob
    // that a test turns; the defaults are the baseline.
    private sealed class Scene
    {
        public string Label { get; set; } = "scene";

        public float Width { get; set; } = 400f;

        public ColorF? Background { get; set; } = new ColorF(1f, 1f, 1f, 1f);

        public float PathTopRight { get; set; } = 100f;

        public bool NegativeZero { get; set; }

        public ColorF StopColor { get; set; } = s_blue;

        public float StopOffset { get; set; } = 1f;

        public ExtendMode Extend { get; set; } = ExtendMode.Pad;

        public bool FirstIsStroke { get; set; }

        public float StrokeWidth { get; set; } = 2f;

        public float DashGap { get; set; } = 2f;

        public FillRule ClipRule { get; set; } = FillRule.NonZero;

        public float ImageThreshold { get; set; } = 0.5f;

        public float ImageOpacity { get; set; } = 0.5f;

        public float Advance { get; set; } = 7f;

        public bool SplitPaint { get; set; }

        public float LayerOpacity { get; set; } = 0.5f;

        public float ShadowBlur { get; set; } = 3f;

        public bool SecondEffectIsGlow { get; set; }

        public bool EmptyEffectStack { get; set; }

        public byte TableEntry { get; set; } = 5;

        public bool NoTable { get; set; }

        public ColorF MaskColor { get; set; } = new ColorF(1f, 1f, 1f, 1f);

        public ColorF SubColor { get; set; } = s_red;

        public float SubOffset { get; set; } = 5f;

        public bool ExtraCommand { get; set; }

        public bool DroppedFill { get; set; }

        public DisplayList Build()
        {
            var builder = new DisplayListBuilder(new SizeF(Width, 300f), new PageInfo(PageKind.Slide, 0, Label), Background);

            DisplayListBuilder subDraw = builder.BeginSubList();
            subDraw.FillPath(subDraw.AddPath(Rect(0f, 0f, 10f, 10f)), subDraw.AddPaint(new SolidPaint(SubColor)));
            SubListId sub = subDraw.EndSubList();

            DisplayListBuilder maskDraw = builder.BeginSubList();
            maskDraw.FillPath(maskDraw.AddPath(Rect(0f, 0f, 50f, 50f)), maskDraw.AddPaint(new SolidPaint(MaskColor)));
            SubListId mask = maskDraw.EndSubList();

            PathBuilder frameBuilder = new PathBuilder()
                .MoveTo(new Vector2(NegativeZero ? -0f : 0f, 0f))
                .LineTo(new Vector2(PathTopRight, 0f))
                .LineTo(new Vector2(100f, 50f))
                .LineTo(new Vector2(0f, 50f))
                .Close();
            PathId frame = builder.AddPath(frameBuilder.ToPath());
            PathId clipPath = builder.AddPath(Rect(10f, 10f, 80f, 30f));
            PaintId gradient = builder.AddPaint(new LinearGradientPaint(
                new PointF(0f, 0f),
                new PointF(100f, 0f),
                GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(StopOffset, StopColor)]),
                Extend));
            var solidColor = new ColorF(0.25f, 0.5f, 0.75f, 1f);
            PaintId solid = builder.AddPaint(new SolidPaint(solidColor));
            PaintId secondSolid = SplitPaint ? builder.AddPaint(new SolidPaint(new ColorF(0.25f, 0.5f, 0.75f + 0.00001f, 1f))) : solid;
            StrokeId stroke = builder.AddStroke(new StrokeStyle(StrokeWidth, StrokeCap.Round, StrokeJoin.Round, 10f, [4f, DashGap]));
            ImageId image = builder.AddImage(ImageResource.CreateRaster(
                BlobId.Compute("comparer test image"u8),
                ImageFormat.Png,
                new Size2I(64, 64),
                96f,
                96f,
                effects: ImageEffectChain.Create(new BiLevelEffect(ImageThreshold))));
            GlyphRunId run = builder.AddGlyphRun(GlyphRun.Create(
                BoxGlyphFontFace.Default,
                12f,
                [10u, 11u],
                GlyphPositions.FromAdvances([7f, Advance]),
                new PointF(5f, 5f),
                GlyphOrientation.Horizontal,
                0,
                null,
                "ab",
                [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]));

            byte[] table = new byte[SoftMask.TransferTableLength];
            for (int i = 0; i < table.Length; i++)
            {
                table[i] = (byte)i;
            }

            table[5] = TableEntry;
            SoftMask softMask = NoTable ? SoftMask.CreateAlpha(mask) : SoftMask.CreateAlpha(mask, table);
            Effect second = SecondEffectIsGlow ? new GlowEffect(s_red, 2f) : new BlurEffect(2f, true);
            var effects = EffectStack.Create(new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), ShadowBlur, 4f, 0.5f, 1f, 1f, 0f, 0f, EffectAlignment.Bottom, false), second);

            using (builder.Transform(Matrix3x2.CreateTranslation(10f, 20f)))
            {
                if (FirstIsStroke)
                {
                    builder.StrokePath(frame, stroke, gradient);
                }
                else
                {
                    builder.FillPath(frame, gradient);
                }

                builder.StrokePath(frame, stroke, solid);
                using (builder.Clip(clipPath, ClipRule))
                {
                    builder.DrawImage(image, Matrix3x2.CreateScale(64f, 64f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, ImageOpacity);
                    builder.DrawGlyphRun(run, secondSolid);
                }
            }

            using (builder.Layer(new LayerParams(LayerOpacity, BlendMode.Multiply, false, null, softMask, effects)))
            {
                builder.DrawList(sub, Matrix3x2.CreateTranslation(SubOffset, 5f));
            }

            // A plain layer whose effect stack is absent or empty: the text writes neither.
            using (builder.Layer(new LayerParams(1f, effects: EmptyEffectStack ? EffectStack.Empty : null)))
            {
                builder.FillPath(frame, solid);
            }

            if (ExtraCommand)
            {
                builder.FillPath(frame, solid);
            }

            if (DroppedFill)
            {
                builder.FillPath(builder.AddPath(Path.Empty), solid);
            }

            return builder.Build();
        }
    }
}
