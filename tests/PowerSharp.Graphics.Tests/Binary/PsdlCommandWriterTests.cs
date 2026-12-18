// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Binary;

// PsdlWriter, second step (T03.10.03): commands, paints, images and their handles, glyph runs, layers, sub-lists, tags and element annotations
// of the PSDL binary format, docs/formats/psdl.md. The expected bytes are written out by hand from the record and opcode tables of the format
// document (sections 5 and 6); floats are spelled as their little-endian IEEE bit patterns, for example 1 = 00 00 80 3f.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-080")]
[Requirement("FR-DLS-084")]
public sealed class PsdlCommandWriterTests
{
    private const uint KindPage = 1;
    private const uint KindCommands = 2;
    private const uint KindSubLists = 3;
    private const uint KindStringIndex = 4;
    private const uint KindPathVerbs = 7;
    private const uint KindPathPoints = 8;
    private const uint KindPaints = 11;
    private const uint KindGradientStops = 12;
    private const uint KindImages = 13;
    private const uint KindImageEffects = 14;
    private const uint KindGlyphOutlines = 15;
    private const uint KindGlyphRuns = 16;
    private const uint KindGlyphs = 17;
    private const uint KindLayers = 18;
    private const uint KindEffects = 19;
    private const uint KindMasks = 20;
    private const uint KindTags = 22;
    private const uint KindElements = 23;
    private const uint KindBounds = 24;
    private const uint KindRunInfo = 25;
    private const uint KindGlyphInfo = 26;
    private const uint KindRunText = 27;
    private const uint KindAssociatedContent = 28;
    private const uint KindContentBytes = 29;

    // The FillPath command of path 0 and paint 0 with the non-zero rule, 10 bytes: opcode 8, path, paint, rule.
    private const string FillPath00 = "08 00000000 00000000 00";

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    // ------------------------------------------------------------------ payload lengths (section 6.1)

    [TestMethod]
    [DataRow(Opcode.PushTransform, 24)]
    [DataRow(Opcode.PopTransform, 0)]
    [DataRow(Opcode.PushClip, 6)]
    [DataRow(Opcode.PushClipGlyphs, 4)]
    [DataRow(Opcode.PopClip, 0)]
    [DataRow(Opcode.PushLayer, 4)]
    [DataRow(Opcode.PopLayer, 0)]
    [DataRow(Opcode.FillPath, 9)]
    [DataRow(Opcode.StrokePath, 12)]
    [DataRow(Opcode.DrawImage, 49)]
    [DataRow(Opcode.DrawGlyphRun, 16)]
    [DataRow(Opcode.DrawList, 28)]
    [DataRow(Opcode.BeginTag, 4)]
    [DataRow(Opcode.EndTag, 0)]
    [DataRow(Opcode.BeginArtifact, 1)]
    [DataRow(Opcode.EndArtifact, 0)]
    [DataRow(Opcode.Link, 8)]
    [DataRow(Opcode.BeginElement, 4)]
    [DataRow(Opcode.EndElement, 0)]
    public void PayloadLength_IsTheLengthOfTheOpcodeTable(Opcode opcode, int bytes)
    {
        Assert.AreEqual(bytes, PsdlCommandWriter.PayloadLength(opcode));
    }

    // ------------------------------------------------------------------ one list per command kind

    [TestMethod]
    public void FillPath_IsOpcodePathPaintAndRule_AndThePageCountsItsBytes()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        builder.FillPath(builder.AddPath(Triangle()), builder.AddPaint(new SolidPaint(s_red)), FillRule.EvenOdd);

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(Hex("08 00000000 00000000 01"), Hex(file.Records(KindCommands, 1)));
        ReadOnlySpan<byte> page = file.Records(KindPage, 56);
        Assert.AreEqual(1u, U32(page, 44), "command count");
        Assert.AreEqual(10u, U32(page, 48), "command bytes");

        // The solid paint: kind 0, no stops, no transform (all 0), g0 to g3 the color.
        Assert.AreEqual(
            Hex("00 00 00 00 00 00 00 00 00000000 00000000 00000000 00000000" + Zeros(24) + "0000803f 00000000 00000000 0000803f" + Zeros(16)),
            Hex(file.Records(KindPaints, 80)));
    }

    [TestMethod]
    public void StrokePath_IsOpcodePathStrokeAndPaint()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        builder.StrokePath(builder.AddPath(Triangle()), builder.AddStroke(new StrokeStyle(2f)), paint);

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(Hex("09 00000000 00000000 00000000"), Hex(file.Records(KindCommands, 1)));
    }

    [TestMethod]
    public void ScopedCommands_WriteTheirPayloadsAndTheClosingOpcodesHaveNone()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        PathId path = builder.AddPath(Triangle());
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        builder.PushTransform(Matrix3x2.CreateTranslation(10f, 20f));
        builder.FillPath(path, paint);
        builder.PopTransform();
        builder.BeginArtifact(ArtifactKind.Pagination);
        builder.FillPath(path, paint);
        builder.EndArtifact();
        builder.BeginElement("shape:1");
        builder.FillPath(path, paint);
        builder.EndElement();
        builder.PushClip(path, FillRule.EvenOdd, antialias: false);
        builder.FillPath(path, paint);
        builder.PopClip();

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(
            Hex("01 0000803f 00000000 00000000 0000803f 00002041 0000a041" + FillPath00 + "02" + // PushTransform [1 0 0 1 10 20], PopTransform
                "0f 01" + FillPath00 + "10" + // BeginArtifact Pagination, EndArtifact
                "12 00000000" + FillPath00 + "13" + // BeginElement record 0, EndElement
                "03 00000000 01 00" + FillPath00 + "05"), // PushClip path 0 EvenOdd aliased, PopClip
            Hex(file.Records(KindCommands, 1)));
        ReadOnlySpan<byte> page = file.Records(KindPage, 56);
        Assert.AreEqual(12u, U32(page, 44));
        Assert.AreEqual(83u, U32(page, 48));

        // The element record names its ref in the string table: "" (the label) is 0, "shape:1" is 1.
        Assert.AreEqual(Hex("01000000"), Hex(file.Records(KindElements, 4)));
        Assert.AreEqual("|shape:1", string.Join('|', file.Strings()));
    }

    [TestMethod]
    public void DrawImage_IsImageMatrixSourceRectOpacityAndInterpolation()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(Blob(0), ImageFormat.Png, new Size2I(10, 10)));
        builder.DrawImage(image, Matrix3x2.CreateScale(100f, 50f), new RectangleF(0.25f, 0f, 0.5f, 1f), ImageInterpolation.Nearest, 0.5f);

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(
            Hex("0a 00000000" +
                "0000c842 00000000 00000000 00004842 00000000 00000000" + // [100 0 0 50 0 0]
                "0000803e 00000000 0000003f 0000803f" + // source (0.25 0 0.5 1)
                "0000003f 01"), // opacity 0.5, Nearest
            Hex(file.Records(KindCommands, 1)));
        Assert.AreEqual(50u, U32(file.Records(KindPage, 56), 48));
    }

    [TestMethod]
    public void DrawGlyphRun_WritesNoneForAnAbsentFillStrokeAndStrokePaint()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        GlyphRunId run = builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, 6f, [65u], new PointF(0f, 20f), null, "A"));
        PaintId fill = builder.AddPaint(new SolidPaint(s_red));
        PaintId outline = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        StrokeId stroke = builder.AddStroke(new StrokeStyle(1f));
        builder.DrawGlyphRun(run, fill);
        builder.DrawGlyphRun(run, null, stroke, outline);

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(
            Hex("0b 00000000 00000000 ffffffff ffffffff" + // fill paint 0, no stroke
                "0b 00000000 ffffffff 00000000 01000000"), // no fill, stroke 0 with paint 1
            Hex(file.Records(KindCommands, 1)));
    }

    [TestMethod]
    public void PushClipGlyphs_IsTheRunIndex()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        GlyphRunId run = builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, 6f, [65u], new PointF(0f, 20f), null, "A"));
        PathId path = builder.AddPath(Triangle());
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        builder.PushClipGlyphs(run);
        builder.FillPath(path, paint);
        builder.PopClip();

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(Hex("04 00000000" + FillPath00 + "05"), Hex(file.Records(KindCommands, 1)));
    }

    [TestMethod]
    public void DrawList_IsTheSubListAndItsMatrix_AndTheSubListStreamFollowsThePageStream()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        PathId path = builder.AddPath(Triangle());
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        DisplayListBuilder content = builder.BeginSubList();
        content.FillPath(path, paint);
        SubListId subList = content.EndSubList();
        builder.DrawList(subList, Matrix3x2.CreateTranslation(5f, 5f));

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(
            Hex("0c 00000000 0000803f 00000000 00000000 0000803f 0000a040 0000a040" + FillPath00),
            Hex(file.Records(KindCommands, 1)));

        // The sub-list stream starts at byte 29, holds 1 command and is 10 bytes long.
        Assert.AreEqual(Hex("1d000000 01000000 0a000000"), Hex(file.Records(KindSubLists, 12)));
        Assert.AreEqual(29u, U32(file.Records(KindPage, 56), 48));
    }

    [TestMethod]
    public void BeginTag_IsTheTagIndex_AndTagsStoreEveryAttributeAndTheirAssociatedContent()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        PathId path = builder.AddPath(Triangle());
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        TagId figure = builder.AddTag(new StructureTag(
            StructureRole.Figure,
            alternateText: "A chart",
            language: "en",
            title: string.Empty,
            boundingBox: new RectangleF(1f, 2f, 3f, 4f),
            associatedContent: [AssociatedContent.Create("application/mathml+xml", [1, 2, 3], "f.mml")],
            readingOrder: 7));
        TagId paragraph = builder.AddTag(new StructureTag(StructureRole.P));
        builder.BeginTag(figure);
        builder.FillPath(path, paint);
        builder.EndTag();
        builder.BeginTag(paragraph);
        builder.FillPath(path, paint);
        builder.EndTag();

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(Hex("0d 00000000" + FillPath00 + "0e" + "0d 01000000" + FillPath00 + "0e"), Hex(file.Records(KindCommands, 1)));

        // Strings by UTF-8 bytes: "" 0, "A chart" 1, "application/mathml+xml" 2, "en" 3, "f.mml" 4.
        Assert.AreEqual("|A chart|application/mathml+xml|en|f.mml", string.Join('|', file.Strings()));
        Assert.AreEqual(
            Hex("13 00 0300 01000000 ffffffff 03000000 00000000 0000803f 00000040 00004040 00008040 07000000 00000000 01000000" + // Figure
                "09 00 0000 ffffffff ffffffff ffffffff ffffffff" + Zeros(16) + "00000000 01000000 00000000"), // P: content range starts at 1, empty
            Hex(file.Records(KindTags, 48)));
        Assert.AreEqual(Hex("02000000 04000000 00000000 03000000"), Hex(file.Records(KindAssociatedContent, 16)));
        Assert.AreEqual(Hex("01 02 03"), Hex(file.Records(KindContentBytes, 1)));
        Assert.AreEqual(0u, file.Flags(KindAssociatedContent), "associated content is optional");
        Assert.AreEqual(0u, file.Flags(KindContentBytes), "content bytes are optional");
        Assert.AreEqual(1u, file.Flags(KindTags));
    }

    [TestMethod]
    public void PushLayer_NamesLayerRecordsInStreamOrder_WithTheirEffectsAndMasks()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        PathId path = builder.AddPath(Triangle());
        PathId clip = builder.AddPath(Square());
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        PaintId overlay = builder.AddPaint(new SolidPaint(new ColorF(0f, 1f, 0f, 1f)));
        DisplayListBuilder maskContent = builder.BeginSubList();
        maskContent.FillPath(path, paint);
        SubListId maskSubList = maskContent.EndSubList();
        DisplayListBuilder layered = builder.BeginSubList();
        layered.PushLayer(new LayerParams(0.25f));
        layered.FillPath(path, paint);
        layered.PopLayer();
        SubListId layeredSubList = layered.EndSubList();
        byte[] table = [.. Enumerable.Range(0, 256).Select(static i => (byte)(255 - i))];
        builder.PushLayer(new LayerParams(
            0.5f,
            BlendMode.Multiply,
            isolated: true,
            clipPathId: clip,
            mask: SoftMask.CreateAlpha(maskSubList, table),
            effects: EffectStack.Create(new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 4f, 3f, 1.5f), new FillOverlayEffect(overlay, BlendMode.Screen)),
            bounds: new RectangleF(0f, 0f, 100f, 50f)));
        builder.FillPath(path, paint);
        builder.PopLayer();
        builder.DrawList(layeredSubList);

        var file = PsdlFile.Read(Encode(builder.Build()));

        // The page stream names layer 0; the stream of sub-list 1 (after sub-list 0, the mask content) names layer 1.
        Assert.AreEqual(
            Hex("06 00000000" + FillPath00 + "07" + "0c 01000000 0000803f 00000000 00000000 0000803f 00000000 00000000" + FillPath00 + "06 01000000" + FillPath00 + "07"),
            Hex(file.Records(KindCommands, 1)));
        Assert.AreEqual(
            Hex("0000003f 01 01 01 00 01000000 00000000 00000000 02000000 00000000 00000000 0000c842 00004842" + // page layer
                "0000803e 00 00 00 00 ffffffff ffffffff 02000000 00000000" + Zeros(16)), // sub-list layer: effects range starts at 2, empty
            Hex(file.Records(KindLayers, 40)));
        Assert.AreEqual(
            Hex("00 07 01 00 00000000" + // OuterShadow, align Bottom, rotate with shape
                "00000000 00000000 00000000 0000003f 00008040 00004040 0000c03f 0000803f 0000803f 00000000 00000000 00000000" +
                "06 00 00 02 01000000" + Zeros(48)), // FillOverlay paint 1, Screen
            Hex(file.Records(KindEffects, 56)));
        Assert.AreEqual(
            Hex("00 01 0000 00000000" + Zeros(16) + Zeros(8)) + Convert.ToHexString(table),
            Hex(file.Records(KindMasks, 288)));
    }

    [TestMethod]
    public void LuminosityMask_StoresItsBackdropAndNoTable()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        PathId path = builder.AddPath(Triangle());
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        DisplayListBuilder maskContent = builder.BeginSubList();
        maskContent.FillPath(path, paint);
        SubListId maskSubList = maskContent.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(maskSubList, new ColorF(0.5f, 0.25f, 0f, 1f))));
        builder.FillPath(path, paint);
        builder.PopLayer();

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(Hex("01 00 0000 00000000 0000003f 0000803e 00000000 0000803f" + Zeros(8 + 256)), Hex(file.Records(KindMasks, 288)));
    }

    // ------------------------------------------------------------------ paints

    [TestMethod]
    public void Paints_StoreKindFieldsTransformAndGeometry_AndTheStopsTileByPaint()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(Blob(0), ImageFormat.Png, new Size2I(10, 10)));
        PathId boundary = builder.AddPath(Square());
        DisplayListBuilder tile = builder.BeginSubList();
        tile.FillPath(boundary, tile.AddPaint(new SolidPaint(s_red)));
        SubListId tileSubList = tile.EndSubList();
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(100f, 0f), stops, ExtendMode.Reflect, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, Matrix3x2.CreateScale(2f)));
        builder.AddPaint(new RadialGradientPaint(new PointF(1f, 2f), 0.5f, new PointF(3f, 4f), 5f, stops));
        builder.AddPaint(new RectGradientPaint(new RectangleF(1f, 2f, 3f, 4f), new RectangleF(0f, 0f, 10f, 10f), stops));
        builder.AddPaint(new ShapeGradientPaint(boundary, new RectangleF(1f, 1f, 0f, 0f), stops));
        builder.AddPaint(PatternPaint.FromSubList(tileSubList, new RectangleF(0f, 0f, 10f, 10f)));
        builder.AddPaint(PatternPaint.FromImage(image, new RectangleF(0f, 0f, 4f, 2f)));
        builder.AddPaint(new ImagePaint(image, ImageTileMode.Tile, ImageAlignment.Center, 0.5f, 2f));

        var file = PsdlFile.Read(Encode(builder.Build()));
        ReadOnlySpan<byte> paints = file.Records(KindPaints, 80);

        // Paint 0 is the solid paint of the tile sub-list (added first); paints 1 to 7 follow in the order they were added.
        Assert.AreEqual(8, paints.Length / 80);
        const string Identity = "0000803f 00000000 00000000 0000803f 00000000 00000000";
        Assert.AreEqual(
            Hex("01 02 01 01 00 00 00 00 00000000 02000000 00000000 00000000" + // Linear, Reflect, LinearSrgb, Straight, stops 0..2
                "00000040 00000000 00000000 00000040 00000000 00000000" + // scale 2
                "00000000 00000000 0000c842 00000000" + Zeros(16)), // start (0 0), end (100 0)
            Hex(paints.Slice(80, 80)));
        Assert.AreEqual(
            Hex("02 00 00 00 00 00 00 00 02000000 02000000 00000000 00000000" + Identity + // Radial, stops 2..4
                "0000803f 00000040 00004040 00008040 0000003f 0000a040 00000000 00000000"), // focal (1 2), center (3 4), 0.5, 5
            Hex(paints.Slice(160, 80)));
        Assert.AreEqual(
            Hex("03 00 00 00 00 00 00 00 04000000 02000000 00000000 00000000" + Identity +
                "0000803f 00000040 00004040 00008040 00000000 00000000 00002041 00002041"), // focus (1 2 3 4), bounds (0 0 10 10)
            Hex(paints.Slice(240, 80)));
        Assert.AreEqual(
            Hex("04 00 00 00 00 00 00 00 06000000 02000000 00000000 00000000" + Identity + // Shape, boundary path 0
                "0000803f 0000803f 00000000 00000000" + Zeros(16)),
            Hex(paints.Slice(320, 80)));
        Assert.AreEqual(
            Hex("05 00 00 00 00 00 00 00 00000000 00000000 00000000 00000000" + Identity + // Pattern, tile is sub-list 0
                "00000000 00000000 00002041 00002041" + Zeros(16)),
            Hex(paints.Slice(400, 80)));
        Assert.AreEqual(
            Hex("05 00 00 00 00 00 01 00 00000000 00000000 00000000 00000000" + Identity + // Pattern, tile is image 0
                "00000000 00000000 00008040 00000040" + Zeros(16)),
            Hex(paints.Slice(480, 80)));
        Assert.AreEqual(
            Hex("06 00 00 00 01 04 00 00 00000000 00000000 00000000 00000000" + Identity + // Image 0, Tile, Center
                "0000003f 00000040" + Zeros(24)), // scale (0.5 2)
            Hex(paints.Slice(560, 80)));

        string twoStops = "00000000 0000803f 00000000 00000000 0000803f" + "0000803f 00000000 00000000 0000803f 0000803f";
        Assert.AreEqual(Hex(twoStops + twoStops + twoStops + twoStops), Hex(file.Records(KindGradientStops, 20)));
    }

    // ------------------------------------------------------------------ images and handles

    [TestMethod]
    public void Images_StoreTheirRecords_AndTheEffectsDepthFirst()
    {
        DisplayList list = ImageList(out _);

        var file = PsdlFile.Read(Encode(list));

        Assert.AreEqual(
            Hex("00 04 00 01 00000000 80020000 e0010000 0000c042 0000c042" + // Png, ProfiledRgb, raster, ICC; handle 0; 640 x 480; 96 dpi
                "0000803e 00000000 0000003f 0000803f 00000000 03000000" + // crop (0.25 0 0.5 1); effects 0..3
                "ffffffff 00000000 00000000 00000000" + // no vector content
                BlobHex(0) + BlobHex(32)) + // source, ICC profile
            Hex("08 00 01 00 01000000 00000000 00000000 00000000 00000000" + // Svg, vector, no ICC; handle 1; no pixel size, no dpi
                "00000000 00000000 0000803f 0000803f 07000000 00000000" + // whole crop; effects start at 7, none
                "00000000 00004843 0000c842 00000000" + // sub-list 0, 200 x 100 pt
                BlobHex(64) + Zeros(32)),
            Hex(file.Records(KindImages, 128)));

        // The top-level chain (AlphaModulate a, Tint, AlphaModulate b) is records 0 to 2; the chain of a (AlphaModulate c, BiLevel) is 3
        // and 4; the chain of c (Grayscale) is 5; the chain of b (AlphaFloor) is 6.
        Assert.AreEqual(
            Hex("04 00 00 00 03000000 02000000" + Zeros(36) +
                "10 00 00 00 c0655200 00000000 0000003f" + Zeros(32) + // Tint, hue 5400000 (90 degrees), amount 0.5
                "04 00 00 00 06000000 01000000" + Zeros(36) +
                "04 00 00 00 05000000 01000000" + Zeros(36) +
                "07 00 00 00 00000000 00000000 0000003f" + Zeros(32) + // BiLevel 0.5
                "0d 00 00 00 00000000 00000000" + Zeros(36) + // Grayscale
                "02 00 00 00 00000000 00000000" + Zeros(36)), // AlphaFloor
            Hex(file.Records(KindImageEffects, 48)));
    }

    [TestMethod]
    public void ImageEffects_StoreTheirParametersAndFlags()
    {
        var builder = new DisplayListBuilder(new SizeF(1f, 1f));
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        var effects = ImageEffectChain.Create(
            new AlphaInverseEffect(new ColorF(0f, 0f, 1f, 0.5f)),
            new BlurImageEffect(2f, grow: true),
            new ColorChangeEffect(s_red, new ColorF(0f, 1f, 0f, 1f), useAlpha: false),
            new DuotoneEffect(s_red, new ColorF(0f, 0f, 0f, 1f)),
            new FillOverlayImageEffect(paint, BlendMode.Darken),
            new HslEffect(new Angle(60000), 0.5f, -0.5f));
        builder.AddImage(ImageResource.CreateRaster(Blob(0), ImageFormat.Jpeg, new Size2I(1, 1), effects: effects));

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual(
            Hex("03 01 00 00 00000000 00000000 00000000 00000000 0000803f 0000003f" + Zeros(16) + "00000000" + // AlphaInverse with a color
                "08 01 00 00 00000000 00000000 00000040" + Zeros(28) + "00000000" + // BlurImage 2, grow
                "09 00 00 00 00000000 00000000 0000803f 00000000 00000000 0000803f 00000000 0000803f 00000000 0000803f 00000000" + // ColorChange
                "0b 00 00 00 00000000 00000000 0000803f 00000000 00000000 0000803f 00000000 00000000 00000000 0000803f 00000000" + // Duotone
                "0c 00 00 04 00000000 00000000" + Zeros(32) + "00000000" + // FillOverlayImage paint 0, Darken
                "0e 00 00 00 60ea0000 00000000 0000003f 000000bf" + Zeros(24) + "00000000"), // Hsl hue 60000, 0.5, -0.5
            Hex(file.Records(KindImageEffects, 48)));
    }

    [TestMethod]
    public void ImageHandles_FromACustomTable_AreStoredAndResolveBack()
    {
        DisplayList list = ImageList(out ImageResource[] images);
        var handles = ImageHandleTable.Create(list, [0xCAFEu, 7u]);

        var file = PsdlFile.Read(Encode(list, new PsdlWriteOptions { ImageHandles = handles }));

        ReadOnlySpan<byte> records = file.Records(KindImages, 128);
        Assert.AreEqual(0xCAFEu, U32(records, 4));
        Assert.AreEqual(7u, U32(records, 128 + 4));
        Assert.AreEqual(2, handles.Count);
        Assert.AreEqual(7u, handles.GetHandle(new ImageId(1)));
        Assert.IsTrue(handles.TryGetImage(0xCAFEu, out ImageResource? first));
        Assert.AreSame(images[0], first);
        Assert.IsFalse(handles.TryGetImage(0u, out _));
    }

    [TestMethod]
    public void ImageHandles_ByDefault_AreTheImageIds()
    {
        DisplayList list = ImageList(out ImageResource[] images);
        var handles = ImageHandleTable.Create(list);

        CollectionAssert.AreEqual(Encode(list), Encode(list, new PsdlWriteOptions { ImageHandles = handles }));
        Assert.AreEqual(1u, handles.GetHandle(new ImageId(1)));
        Assert.IsTrue(handles.TryGetImage(1u, out ImageResource? second));
        Assert.AreSame(images[1], second);
        Assert.IsFalse(handles.TryGetImage(2u, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => handles.GetHandle(new ImageId(2)));
    }

    [TestMethod]
    public void ImageHandles_InvalidTables_AreRejected()
    {
        DisplayList list = ImageList(out _);
        DisplayList other = ImageList(out _);

        Assert.ThrowsExactly<ArgumentException>(() => ImageHandleTable.Create(list, [1u, 1u]));
        Assert.ThrowsExactly<ArgumentException>(() => ImageHandleTable.Create(list, [1u]));
        Assert.ThrowsExactly<ArgumentNullException>(() => ImageHandleTable.Create(null!));
        var output = new ArrayBufferWriter<byte>();
        Assert.ThrowsExactly<ArgumentException>(() => PsdlWriter.Write(list, output, new PsdlWriteOptions { ImageHandles = ImageHandleTable.Create(other) }));
        Assert.AreEqual(0, output.WrittenCount);
        Assert.ThrowsExactly<ArgumentNullException>(() => PsdlWriter.Write(list, output, null!));
    }

    // ------------------------------------------------------------------ glyph runs

    [TestMethod]
    public void GlyphRuns_ShareOneOutlinePerFaceAndGlyph_AcrossRuns()
    {
        var other = new BoxGlyphFontFace("Other Box");
        var builder = new DisplayListBuilder(new SizeF(200f, 300f));
        builder.AddPath(Triangle());
        builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, 6f, [65u, 66u, 65u], new PointF(100f, 200f), "en", "ABA"));
        builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 20f, 12f, [66u, 67u], new PointF(0f, 50f), null, "BC"));
        builder.AddGlyphRun(Run(other, 10f, 6f, [65u], new PointF(0f, 0f), null, "A"));

        var file = PsdlFile.Read(Encode(builder.Build()));

        // Six glyphs, four outlines: (default, 65), (default, 66), (default, 67), (other, 65), numbered in order of first use.
        Assert.AreEqual(
            Hex("00000000 00002041 00000000 00000000 000020c1 0000c842 00004843 00 000000" + // outline 0 at (100 200), em 10, y flipped
                "01000000 00002041 00000000 00000000 000020c1 0000d442 00004843 00 000000" + // outline 1 at (106 200)
                "00000000 00002041 00000000 00000000 000020c1 0000e042 00004843 00 000000" + // outline 0 again at (112 200)
                "01000000 0000a041 00000000 00000000 0000a0c1 00000000 00004842 00 000000" + // run 1: outline 1 at (0 50), em 20
                "02000000 0000a041 00000000 00000000 0000a0c1 00004041 00004842 00 000000" + // outline 2 at (12 50)
                "03000000 00002041 00000000 00000000 000020c1 00000000 00000000 00 000000"), // run 2: the other face
            Hex(file.Records(KindGlyphs, 32)));
        Assert.AreEqual(
            Hex("00000000 03000000 00002041 00000000 00000000 00 000000" +
                "03000000 02000000 0000a041 00000000 00000000 00 000000" +
                "05000000 01000000 00002041 00000000 00000000 00 000000"),
            Hex(file.Records(KindGlyphRuns, 24)));

        // The outlines are embedded after the triangle (4 verbs, 3 points) in the order (65, 66, 67, 65 of the other face).
        Path[] outlines = [BoxGlyphFontFace.Default.GetOutline(65), BoxGlyphFontFace.Default.GetOutline(66), BoxGlyphFontFace.Default.GetOutline(67), other.GetOutline(65)];
        var expected = new StringBuilder();
        int verbFirst = 4;
        int pointFirst = 3;
        foreach (Path outline in outlines)
        {
            expected.Append(Le(1)).Append(Le(verbFirst)).Append(Le(outline.VerbCount)).Append(Le(pointFirst)).Append(Le(outline.PointCount)).Append(Le(0));
            verbFirst += outline.VerbCount;
            pointFirst += outline.PointCount;
        }

        Assert.AreEqual(expected.ToString(), Hex(file.Records(KindGlyphOutlines, 24)));
        byte[] verbs = file.Records(KindPathVerbs, 1).ToArray();
        CollectionAssert.AreEqual(outlines.SelectMany(static o => o.Verbs.ToArray().Select(static v => (byte)v)).ToArray(), verbs[4..]);
        byte[] points = file.Records(KindPathPoints, 8).ToArray();
        Assert.AreEqual(pointFirst * 8, points.Length);
        Vector2 first = outlines[0].Points[0];
        Assert.AreEqual(first.X, BinaryPrimitives.ReadSingleLittleEndian(points.AsSpan(3 * 8)));
        Assert.AreEqual(first.Y, BinaryPrimitives.ReadSingleLittleEndian(points.AsSpan((3 * 8) + 4)));
    }

    [TestMethod]
    public void GlyphRuns_WriteTheirSyntheticStyle_AndApplyItToTheirOutlinesAndMatrices()
    {
        // Run 0 is plain; run 1 is the same glyph 65 twice with a bold width of 1/16 em and an oblique angle of 1/4 rad (both exact in float).
        var style = new SyntheticStyle(0.0625f, 0.25f);
        var builder = new DisplayListBuilder(new SizeF(200f, 300f));
        builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, 6f, [65u, 66u], new PointF(100f, 200f), null, "AB"));
        builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, 6f, [65u, 65u], new PointF(100f, 200f), null, "AA", style));

        var file = PsdlFile.Read(Encode(builder.Build()));

        // GLYPH_RUNS: the bold width 0.0625 is 0x3d800000 and the angle 0.25 is 0x3e800000 (little endian below); the plain run has 0 and 0.
        Assert.AreEqual(
            Hex("00000000 02000000 00002041 00000000 00000000 00 000000" +
                "02000000 02000000 00002041 0000803d 0000803e 00 000000"),
            Hex(file.Records(KindGlyphRuns, 24)));

        // Three outlines: (65, plain) 0, (66, plain) 1 and (65, bold 1/16) 2, which both glyphs of the second run share.
        ReadOnlySpan<byte> glyphs = file.Records(KindGlyphs, 32);
        Assert.AreEqual(4 * 32, glyphs.Length);
        Assert.AreEqual(0u, U32(glyphs, 0));
        Assert.AreEqual(1u, U32(glyphs, 32));
        Assert.AreEqual(2u, U32(glyphs, 64));
        Assert.AreEqual(2u, U32(glyphs, 96));
        ReadOnlySpan<byte> outlines = file.Records(KindGlyphOutlines, 24);
        Assert.AreEqual(3 * 24, outlines.Length);

        // The matrix of glyph 2 (the first of run 1) has the skew in M21: 10 tan(0.25) with the em size 10, and the pen position in M31, M32.
        double expectedSkew = 10d * Math.Tan(0.25d);
        Assert.AreEqual(expectedSkew, BinaryPrimitives.ReadSingleLittleEndian(glyphs[(64 + 12)..]), 1e-5);
        Assert.AreEqual(10f, BinaryPrimitives.ReadSingleLittleEndian(glyphs[(64 + 4)..]));
        Assert.AreEqual(-10f, BinaryPrimitives.ReadSingleLittleEndian(glyphs[(64 + 16)..]));
        Assert.AreEqual(100f, BinaryPrimitives.ReadSingleLittleEndian(glyphs[(64 + 20)..]));
        Assert.AreEqual(200f, BinaryPrimitives.ReadSingleLittleEndian(glyphs[(64 + 24)..]));
        Assert.AreEqual(0f, BinaryPrimitives.ReadSingleLittleEndian(glyphs[12..]), "The plain run has no skew.");

        // The stored outline 2 is the emboldened one: its points reach 1/32 em beyond the box of the plain glyph on every side.
        Path plain = BoxGlyphFontFace.Default.GetOutline(65);
        uint pointFirst = U32(outlines, (2 * 24) + 12);
        uint pointCount = U32(outlines, (2 * 24) + 16);
        Assert.IsGreaterThan((uint)plain.PointCount, pointCount, "Rounded joins add points.");
        ReadOnlySpan<byte> points = file.Records(KindPathPoints, 8);
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        for (uint i = pointFirst; i < pointFirst + pointCount; i++)
        {
            float x = BinaryPrimitives.ReadSingleLittleEndian(points[(int)(i * 8)..]);
            float y = BinaryPrimitives.ReadSingleLittleEndian(points[(int)((i * 8) + 4)..]);
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        const float Grow = 0.03125f;
        const float Slack = 1e-3f;
        Assert.AreEqual(plain.Bounds.Left - Grow, minX, Slack);
        Assert.AreEqual(plain.Bounds.Top - Grow, minY, Slack);
        Assert.AreEqual(plain.Bounds.Right + Grow, maxX, Slack);
        Assert.AreEqual(plain.Bounds.Bottom + Grow, maxY, Slack);
    }

    [TestMethod]
    public void GlyphRunInfo_KeepsFaceGlyphIdsPositionsClustersAndText()
    {
        var other = new BoxGlyphFontFace("Other Box", 700, FontFaceStyle.Italic, faceIndex: 2);
        var builder = new DisplayListBuilder(new SizeF(200f, 300f));
        builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, 6f, [65u, 66u], new PointF(100f, 200f), "en", "AB"));
        builder.AddGlyphRun(Run(other, 10f, 6f, [67u], new PointF(0f, 0f), null, "C"));

        var file = PsdlFile.Read(Encode(builder.Build()));

        // Strings: "" 0, "Other Box" 1, "PowerSharp Box Glyph" 2, "en" 3.
        Assert.AreEqual("|Other Box|PowerSharp Box Glyph|en", string.Join('|', file.Strings()));
        Assert.AreEqual(
            Hex("02000000 90010000 00000000 05 00 00 00 0000c842 00004843 03000000 00000000 02000000 00000000") +
                Convert.ToHexString(BoxGlyphFontFace.Default.Identity.ContentHash) +
                Hex("01000000 bc020000 02000000 05 01 00 00 00000000 00000000 ffffffff 02000000 01000000 00000000") +
                Convert.ToHexString(other.Identity.ContentHash),
            Hex(file.Records(KindRunInfo, 72)));
        Assert.AreEqual(
            Hex("41000000 0000c040 00000000 00000000 00000000 01000000" + // glyph 65, advance 6, cluster (0 1)
                "42000000 0000c040 00000000 00000000 01000000 01000000" +
                "43000000 0000c040 00000000 00000000 00000000 01000000"),
            Hex(file.Records(KindGlyphInfo, 24)));
        Assert.AreEqual(Hex("4100 4200 4300"), Hex(file.Records(KindRunText, 2)));
        Assert.AreEqual(0u, file.Flags(KindRunInfo));
        Assert.AreEqual(0u, file.Flags(KindGlyphInfo));
        Assert.AreEqual(0u, file.Flags(KindRunText));
    }

    [TestMethod]
    public void GlyphRunInfo_CanBeLeftOut_AndThenItsStringsAreNotStored()
    {
        var builder = new DisplayListBuilder(new SizeF(200f, 300f));
        builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 10f, 6f, [65u, 66u], new PointF(100f, 200f), "en", "AB"));

        var file = PsdlFile.Read(Encode(builder.Build(), new PsdlWriteOptions { IncludeGlyphRunInfo = false }));

        Assert.AreEqual("1 4 7 8 15 16 17", string.Join(' ', file.Kinds));
        Assert.AreEqual(string.Empty, string.Join('|', file.Strings()));
    }

    [TestMethod]
    public void GlyphRunInfo_WithOnlyEmptyText_HasNoTextSection()
    {
        var builder = new DisplayListBuilder(new SizeF(200f, 300f));
        builder.AddGlyphRun(GlyphRun.Create(BoxGlyphFontFace.Default, 10f, [], GlyphPositions.Empty, new PointF(0f, 0f), GlyphOrientation.Horizontal, 0, null, string.Empty, []));

        var file = PsdlFile.Read(Encode(builder.Build()));

        Assert.AreEqual("1 4 5 16 25", string.Join(' ', file.Kinds));
        Assert.AreEqual(Hex("00000000 00000000 00002041 00000000 00000000 00 000000"), Hex(file.Records(KindGlyphRuns, 24)));
    }

    // ------------------------------------------------------------------ the whole file

    [TestMethod]
    public void RichList_FollowsTheLayoutRules_WithTheRequiredBitOnKinds1To23Only()
    {
        var file = PsdlFile.Read(Encode(RichList()));

        Assert.AreEqual("1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 22 23 24 25 26 27 28 29", string.Join(' ', file.Kinds));
        foreach (PsdlSection section in file.Sections)
        {
            Assert.AreEqual(section.Kind <= 23 ? 1u : 0u, section.Flags, $"kind {section.Kind}");
        }
    }

    [TestMethod]
    public void RichList_BuiltTwice_IsByteIdentical_AndWritingItTwiceToo()
    {
        DisplayList list = RichList();

        CollectionAssert.AreEqual(Encode(list), Encode(RichList()));
        CollectionAssert.AreEqual(Encode(list), Encode(list));
    }

    [TestMethod]
    public void Bounds_HoldOneRectPerPageCommand()
    {
        DisplayList list = RichList();

        var file = PsdlFile.Read(Encode(list));

        ReadOnlySpan<byte> bounds = file.Records(KindBounds, 16);
        Assert.AreEqual(list.CommandCount * 16, bounds.Length);
        for (int i = 0; i < list.CommandCount; i++)
        {
            RectangleF expected = list.CommandBounds[i];
            Assert.AreEqual(expected.X, BinaryPrimitives.ReadSingleLittleEndian(bounds[(16 * i)..]));
            Assert.AreEqual(expected.Height, BinaryPrimitives.ReadSingleLittleEndian(bounds[((16 * i) + 12)..]));
        }
    }

    // ------------------------------------------------------------------ what the encoder does not write yet (sweep gradients and composite
    // operators, minor version 1, are tested in PsdlRoundTripTests)

    [TestMethod]
    public void LinkTargets_AreNotSupportedUntilTheirTypeExists()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        builder.Link(builder.AddPath(Triangle()), builder.AddLink(new object()));
        DisplayList list = builder.Build();
        var output = new ArrayBufferWriter<byte>();

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => PsdlWriter.Write(list, output));

        Assert.Contains("link targets", exception.Message);
        Assert.AreEqual(0, output.WrittenCount);
    }

    [TestMethod]
    public void AnImageEntryThatIsNotAnImageResource_IsRejected()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        builder.AddImage(new object());
        DisplayList list = builder.Build();

        Assert.ThrowsExactly<InvalidOperationException>(() => PsdlWriter.Write(list, new ArrayBufferWriter<byte>()));
        Assert.ThrowsExactly<ArgumentException>(() => ImageHandleTable.Create(list));
    }

    // ------------------------------------------------------------------ helpers

    private static DisplayList ImageList(out ImageResource[] images)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 50f));
        DisplayListBuilder content = builder.BeginSubList();
        content.FillPath(content.AddPath(Triangle()), content.AddPaint(new SolidPaint(s_red)));
        SubListId vectorContent = content.EndSubList();
        var effects = ImageEffectChain.Create(
            new AlphaModulateEffect(ImageEffectChain.Create(new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect())), new BiLevelEffect(0.5f))),
            new TintEffect(new Angle(5_400_000), 0.5f),
            new AlphaModulateEffect(ImageEffectChain.Create(new AlphaFloorEffect())));
        images =
        [
            ImageResource.CreateRaster(Blob(0), ImageFormat.Png, new Size2I(640, 480), 96f, 96f, ImageColorSpace.ProfiledRgb, Blob(32), new RectangleF(0.25f, 0f, 0.5f, 1f), effects),
            ImageResource.CreateVector(Blob(64), ImageFormat.Svg, vectorContent, new SizeF(200f, 100f)),
        ];
        builder.AddImage(images[0]);
        builder.AddImage(images[1]);
        return builder.Build();
    }

    // A list with every section: commands in the page and in sub-lists, every resource kind but links, layers with effects and masks,
    // tags with associated content, element annotations, bounds and glyph-run information.
    private static DisplayList RichList()
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 2, "Slide 3", "en-US", "slide:259"), new ColorF(1f, 1f, 1f, 1f));
        PathId path = builder.AddPath(Triangle());
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        StrokeId dashed = builder.AddStroke(new StrokeStyle(2f, dashArray: [3f, 1f]));
        DisplayListBuilder mask = builder.BeginSubList();
        mask.FillPath(path, red);
        SubListId maskSubList = mask.EndSubList();
        ImageId image = builder.AddImage(ImageResource.CreateRaster(Blob(0), ImageFormat.Png, new Size2I(4, 4), effects: ImageEffectChain.Create(new GrayscaleEffect())));
        PaintId gradient = builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))])));
        GlyphRunId run = builder.AddGlyphRun(Run(BoxGlyphFontFace.Default, 12f, 7f, [72u, 105u], new PointF(50f, 60f), "en", "Hi"));
        TagId tag = builder.AddTag(new StructureTag(StructureRole.Formula, alternateText: "x", associatedContent: [AssociatedContent.CreateText(AssociatedContent.MathMlMediaType, "<math/>")]));
        builder.BeginElement("slide:259/shape:1");
        builder.BeginTag(tag);
        builder.PushLayer(new LayerParams(0.5f, mask: SoftMask.CreateLuminosity(maskSubList), effects: EffectStack.Create(new GlowEffect(s_red, 3f), new SoftEdgeEffect(1f), new BlurEffect(2f, false))));
        builder.FillPath(path, gradient);
        builder.StrokePath(path, dashed, red);
        builder.PopLayer();
        builder.EndTag();
        builder.EndElement();
        builder.DrawImage(image, Matrix3x2.CreateScale(40f, 40f), new RectangleF(0f, 0f, 1f, 1f));
        builder.DrawGlyphRun(run, red);
        builder.DrawList(maskSubList, Matrix3x2.CreateTranslation(100f, 0f));
        return builder.Build();
    }

    private static GlyphRun Run(IFontFaceRef face, float emSize, float advance, uint[] glyphIds, PointF origin, string? language, string text, SyntheticStyle style = default)
    {
        float[] advances = [.. glyphIds.Select(_ => advance)];
        GlyphCluster[] clusters = [.. Enumerable.Range(0, glyphIds.Length).Select(static i => new GlyphCluster(i, 1))];
        return GlyphRun.Create(face, emSize, glyphIds, GlyphPositions.FromAdvances(advances), origin, GlyphOrientation.Horizontal, 0, language, text, clusters, new VerticalGlyphForm[glyphIds.Length], style);
    }

    private static Path Triangle()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(10f, 10f)).Close().ToPath();
    }

    private static Path Square()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(50f, 0f)).LineTo(new Vector2(50f, 50f)).LineTo(new Vector2(0f, 50f)).Close().ToPath();
    }

    // The blob whose digest is the 32 bytes first, first + 1, ...
    private static BlobId Blob(int first)
    {
        return new BlobId([.. Enumerable.Range(first, 32).Select(static i => (byte)i)]);
    }

    private static string BlobHex(int first)
    {
        return string.Concat(Enumerable.Range(first, 32).Select(static i => ((byte)i).ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static byte[] Encode(DisplayList list)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output);
        return output.WrittenSpan.ToArray();
    }

    private static byte[] Encode(DisplayList list, PsdlWriteOptions options)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output, options);
        return output.WrittenSpan.ToArray();
    }

    private static uint U32(ReadOnlySpan<byte> bytes, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
    }

    private static string Le(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return Convert.ToHexString(bytes);
    }

    private static string Zeros(int count)
    {
        return new string('0', count * 2);
    }

    private static string Hex(string spaced)
    {
        return spaced.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
    }

    private static string Hex(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexString(bytes);
    }

    // A reader of the file layout of docs/formats/psdl.md section 2, written from the document for these tests: it checks the header, the
    // table, the offsets (each section follows the previous one, rounded up to 8), the zero padding, the array headers and the end of the
    // file, and gives the records of a section.
    private sealed class PsdlFile
    {
        private readonly byte[] _bytes;

        private PsdlFile(byte[] bytes, List<PsdlSection> sections)
        {
            _bytes = bytes;
            Sections = sections;
        }

        public IReadOnlyList<PsdlSection> Sections { get; }

        public uint[] Kinds => [.. Sections.Select(static section => section.Kind)];

        public static PsdlFile Read(byte[] bytes)
        {
            Assert.IsGreaterThanOrEqualTo(16, bytes.Length);
            Assert.AreEqual("PSDL", Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.AreEqual(0x0000_0001u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)), "major 1, minor 0");
            Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)));
            int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12));
            var sections = new List<PsdlSection>(count);
            long expectedOffset = 16 + (24L * count);
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> entry = bytes.AsSpan(16 + (24 * i), 24);
                var section = new PsdlSection(
                    BinaryPrimitives.ReadUInt32LittleEndian(entry),
                    BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]),
                    (long)BinaryPrimitives.ReadUInt64LittleEndian(entry[8..]),
                    (long)BinaryPrimitives.ReadUInt64LittleEndian(entry[16..]));
                Assert.AreEqual(expectedOffset, section.Offset, $"offset of section {i}");
                if (i > 0)
                {
                    Assert.IsGreaterThan(sections[^1].Kind, section.Kind, "kinds ascend");
                }

                long end = section.Offset + section.Length;
                long aligned = (end + 7) / 8 * 8;
                Assert.IsLessThanOrEqualTo(bytes.Length, aligned);
                Assert.IsLessThan(0, bytes.AsSpan((int)end, (int)(aligned - end)).IndexOfAnyExcept((byte)0), $"padding after section {i} is zero");
                uint records = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)section.Offset));
                uint stride = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)section.Offset + 4));
                Assert.AreEqual(8L + ((long)records * stride), section.Length, $"length of section {i}");
                Assert.AreNotEqual(0u, records, $"section {i} is not written without records");
                sections.Add(section);
                expectedOffset = aligned;
            }

            Assert.AreEqual(expectedOffset, bytes.Length, "the file ends at the end of the last section rounded up to 8");
            return new PsdlFile(bytes, sections);
        }

        public uint Flags(uint kind)
        {
            return Sections.Single(s => s.Kind == kind).Flags;
        }

        public ReadOnlySpan<byte> Records(uint kind, uint stride)
        {
            PsdlSection section = Sections.Single(s => s.Kind == kind);
            Assert.AreEqual(stride, BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan((int)section.Offset + 4)), $"stride of kind {kind}");
            return _bytes.AsSpan((int)section.Offset + 8, (int)section.Length - 8);
        }

        public string[] Strings()
        {
            ReadOnlySpan<byte> index = Records(KindStringIndex, 8);
            ReadOnlySpan<byte> bytes = Sections.Any(static s => s.Kind == 5) ? Records(5, 1) : [];
            string[] strings = new string[index.Length / 8];
            for (int i = 0; i < strings.Length; i++)
            {
                int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(index[(8 * i)..]);
                int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(index[((8 * i) + 4)..]);
                strings[i] = Encoding.UTF8.GetString(bytes.Slice(offset, length));
            }

            return strings;
        }
    }

    private readonly record struct PsdlSection(uint Kind, uint Flags, long Offset, long Length);
}
