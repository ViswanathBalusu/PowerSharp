// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Text;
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
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-102")]
[Requirement("FR-DLS-015")]
public sealed class ImportSubListTests
{
    private static readonly RectangleF s_tile = new(0f, 0f, 4f, 4f);

    private static readonly Path s_line = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(20f, 5f)).ToPath();

    private static DisplayListBuilder NewBuilder(ResourceLimits? limits = null)
    {
        return new DisplayListBuilder(BuilderFixtures.Page, limits: limits);
    }

    [TestMethod]
    public void TheOverlayPaintOfAnImage_IsThePaintOfTheSource()
    {
        DisplayListBuilder source = NewBuilder();
        _ = source.AddPaint(BuilderFixtures.Red);
        PaintId blue = source.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        ImageId image = source.AddImage(ImageResource.CreateRaster(
            BlobId.Compute([1, 2, 3]), ImageFormat.Png, new Size2I(4, 4), effects: ImageEffectChain.Create(new FillOverlayImageEffect(blue, BlendMode.Screen))));
        source.DrawImage(image, Matrix3x2.CreateScale(10f), new RectangleF(0f, 0f, 1f, 1f));
        DisplayListBuilder target = NewBuilder();
        for (int i = 0; i < 5; i++)
        {
            _ = target.AddPaint(new SolidPaint(new ColorF(0f, i / 10f, 0f, 1f)));
        }

        target.DrawList(target.ImportSubList(source.Build()));

        DisplayList page = target.Build();
        var copy = (ImageResource)page.Resources[new ImageId(0)];
        var overlay = (FillOverlayImageEffect)copy.Effects[0];
        Assert.AreEqual(BlendMode.Screen, overlay.Blend);
        Assert.AreEqual(new ColorF(0f, 0f, 1f, 1f), ((SolidPaint)page.Resources[overlay.Paint]).Color);
    }

    // A source of two levels: sub-list 0 fills the triangle red, the page draws it twice and strokes the square red, so the red paint
    // and the triangle are shared between the page and the sub-list.
    private static DisplayList TwoLevelSource()
    {
        DisplayListBuilder source = new(new SizeF(100f, 100f), background: new ColorF(1f, 1f, 1f, 1f));
        PathId triangle = source.AddPath(BuilderFixtures.Triangle);
        PaintId red = source.AddPaint(BuilderFixtures.Red);
        DisplayListBuilder sub = source.BeginSubList();
        sub.FillPath(triangle, red);
        SubListId shape = sub.EndSubList();

        source.DrawList(shape);
        using (source.Transform(Matrix3x2.CreateTranslation(30f, 0f)))
        {
            source.DrawList(shape, Matrix3x2.CreateScale(2f));
            source.StrokePath(source.AddPath(BuilderFixtures.Square), source.AddStroke(BuilderFixtures.Thin), red);
        }

        source.FillPath(triangle, red);
        return source.Build();
    }

    // A source that uses every kind of ID that a resource or payload can hold: a pattern tile, a shape-gradient boundary, an image
    // paint, a vector image, a layer clip, a soft mask, a fill-overlay paint, a glyph clip, a tag, a link and an element.
    private static DisplayList RichSource()
    {
        DisplayListBuilder source = NewBuilder();
        PathId square = source.AddPath(BuilderFixtures.Square);
        PathId triangle = source.AddPath(BuilderFixtures.Triangle);
        PathId line = source.AddPath(s_line);
        PaintId red = source.AddPaint(BuilderFixtures.Red);
        DisplayListBuilder tile = source.BeginSubList();
        tile.FillPath(square, red);
        SubListId tileId = tile.EndSubList();
        DisplayListBuilder mask = source.BeginSubList();
        mask.FillPath(triangle, red);
        SubListId maskId = mask.EndSubList();

        ImageId raster = source.AddImage(ImageResource.CreateRaster(BlobId.Compute("png"u8), ImageFormat.Png, new Size2I(4, 4)));
        ImageId vector = source.AddImage(ImageResource.CreateVector(BlobId.Compute("svg"u8), ImageFormat.Svg, tileId, new SizeF(8f, 8f)));
        PaintId pattern = source.AddPaint(PatternPaint.FromSubList(tileId, s_tile));
        PaintId imagePattern = source.AddPaint(PatternPaint.FromImage(raster, s_tile));
        PaintId shape = source.AddPaint(new ShapeGradientPaint(triangle, new RectangleF(1f, 1f, 1f, 1f), GradientStops.Create([new GradientStop(0f, new ColorF(0f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))])));
        PaintId imagePaint = source.AddPaint(new ImagePaint(raster, ImageTileMode.Tile));
        StrokeId stroke = source.AddStroke(new StrokeStyle(2f, StrokeCap.Round));
        GlyphRunId glyphs = source.AddGlyphRun("glyph run");
        TagId tag = source.AddTag("P");
        LinkId link = source.AddLink("https://example.invalid/");

        source.BeginTag(tag);
        source.BeginElement("slide:256/shape:7");
        var overlay = new FillOverlayEffect(imagePaint, BlendMode.Multiply);
        var shadow = new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 2f, 3f, 0.5f);
        source.PushLayer(new LayerParams(0.75f, BlendMode.Screen, true, triangle, SoftMask.CreateLuminosity(maskId), EffectStack.Create(overlay, shadow), new RectangleF(0f, 0f, 50f, 50f)));
        source.FillPath(square, pattern, FillRule.EvenOdd);
        source.FillPath(triangle, shape);
        source.StrokePath(line, stroke, imagePattern);
        source.PopLayer();
        source.PushClipGlyphs(glyphs);
        source.DrawImage(vector, Matrix3x2.CreateScale(8f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Nearest, 0.5f);
        source.DrawGlyphRun(glyphs, red, stroke, imagePaint);
        source.PopClip();
        source.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(tileId)));
        source.DrawList(maskId, Matrix3x2.CreateTranslation(1f, 2f));
        source.PopLayer();
        source.EndElement();
        source.EndTag();
        source.BeginArtifact(ArtifactKind.Pagination);
        source.Link(square, link);
        source.EndArtifact();
        return source.Build();
    }

    // Describes commands with every ID replaced by the value it refers to, so that two lists that draw the same thing with different
    // IDs have the same text; a DrawList is expanded into the commands of its sub-list.
    private static string Describe(DisplayList list, ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        var text = new StringBuilder();
        Describe(text, list, commands, payloads, string.Empty);
        return text.ToString();
    }

    private static void Describe(StringBuilder text, DisplayList list, ReadOnlySpan<Command> commands, CommandPayloads payloads, string indent)
    {
        foreach (Command command in commands)
        {
            text.Append(indent).Append(command.Opcode).Append(' ');
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    text.Append(command.AsPushTransform(payloads).Transform);
                    break;
                case Opcode.PushClip:
                    text.Append(list.Resources[command.AsPushClip().Path]).Append(' ').Append(command.AsPushClip().FillRule);
                    break;
                case Opcode.PushClipGlyphs:
                    text.Append(list.Resources[command.AsPushClipGlyphs().GlyphRun]);
                    break;
                case Opcode.PushLayer:
                    DescribeLayer(text, list, command.AsPushLayer(payloads).Parameters, indent);
                    break;
                case Opcode.FillPath:
                    text.Append(list.Resources[command.AsFillPath().Path]).Append(' ');
                    DescribePaint(text, list, command.AsFillPath().Paint, indent);
                    text.Append(' ').Append(command.AsFillPath().FillRule);
                    break;
                case Opcode.StrokePath:
                    text.Append(list.Resources[command.AsStrokePath().Path]).Append(' ').Append(list.Resources[command.AsStrokePath().Stroke]).Append(' ');
                    DescribePaint(text, list, command.AsStrokePath().Paint, indent);
                    break;
                case Opcode.DrawImage:
                    {
                        DrawImageView view = command.AsDrawImage(payloads);
                        text.Append(CultureInfo.InvariantCulture, $"{view.Transform} {view.SourceRect} {view.Interpolation} {view.Opacity} ");
                        DescribeImage(text, list, view.Image, indent);
                        break;
                    }

                case Opcode.DrawGlyphRun:
                    {
                        DrawGlyphRunView view = command.AsDrawGlyphRun(payloads);
                        text.Append(list.Resources[view.GlyphRun]).Append(' ');
                        if (view.FillPaint is { } fill)
                        {
                            DescribePaint(text, list, fill, indent);
                        }

                        if (view.Stroke is { } stroke && view.StrokePaint is { } strokePaint)
                        {
                            text.Append(' ').Append(list.Resources[stroke]).Append(' ');
                            DescribePaint(text, list, strokePaint, indent);
                        }

                        break;
                    }

                case Opcode.DrawList:
                    {
                        DrawListView view = command.AsDrawList(payloads);
                        text.Append(view.Transform);
                        DescribeSubList(text, list, view.SubList, indent);
                        break;
                    }

                case Opcode.BeginTag:
                    text.Append(list.Resources[command.AsBeginTag().Tag]);
                    break;
                case Opcode.BeginArtifact:
                    text.Append(command.AsBeginArtifact().Kind);
                    break;
                case Opcode.Link:
                    text.Append(list.Resources[command.AsLink().Region]).Append(' ').Append(list.Resources[command.AsLink().Target]);
                    break;
                case Opcode.BeginElement:
                    text.Append(command.AsBeginElement(payloads).ElementRef);
                    break;
                default:
                    break;
            }

            text.Append('\n');
        }
    }

    private static void DescribeSubList(StringBuilder text, DisplayList list, SubListId id, string indent)
    {
        SubList subList = list.Resources[id];
        text.Append(" [\n");
        Describe(text, list, subList.Commands, subList.Payloads, indent + "  ");
        text.Append(indent).Append(']');
    }

    private static void DescribePaint(StringBuilder text, DisplayList list, PaintId id, string indent)
    {
        Paint paint = list.Resources[id];
        switch (paint)
        {
            case PatternPaint { TileSubList: { } tile } pattern:
                text.Append(CultureInfo.InvariantCulture, $"Pattern {pattern.TileRect} {pattern.Transform}");
                DescribeSubList(text, list, tile, indent);
                break;
            case PatternPaint { TileImage: { } tile } pattern:
                text.Append(CultureInfo.InvariantCulture, $"Pattern {pattern.TileRect} {pattern.Transform} ");
                DescribeImage(text, list, tile, indent);
                break;
            case ShapeGradientPaint shape:
                text.Append(CultureInfo.InvariantCulture, $"Shape {list.Resources[shape.Boundary]} {shape.Focus} {shape.Stops}");
                break;
            case ImagePaint image:
                text.Append(CultureInfo.InvariantCulture, $"Image {image.TileMode} {image.Transform} ");
                DescribeImage(text, list, image.Image, indent);
                break;
            default:
                text.Append(paint);
                break;
        }
    }

    private static void DescribeImage(StringBuilder text, DisplayList list, ImageId id, string indent)
    {
        object image = list.Resources[id];
        if (image is ImageResource { VectorContent: { } content } vector)
        {
            text.Append(CultureInfo.InvariantCulture, $"Vector {vector.Source} {vector.VectorSize}");
            DescribeSubList(text, list, content, indent);
        }
        else
        {
            text.Append(image);
        }
    }

    private static void DescribeLayer(StringBuilder text, DisplayList list, LayerParams parameters, string indent)
    {
        text.Append(CultureInfo.InvariantCulture, $"{parameters.Opacity} {parameters.Blend} {parameters.Isolated} {parameters.Bounds}");
        if (parameters.ClipPathId is { } clip)
        {
            text.Append(" clip ").Append(list.Resources[clip]);
        }

        if (parameters.Mask is { } mask)
        {
            text.Append(CultureInfo.InvariantCulture, $" mask {mask.Kind} {mask.BackdropColor}");
            DescribeSubList(text, list, mask.SubList, indent);
        }

        if (parameters.Effects is { } effects)
        {
            foreach (Effect effect in effects)
            {
                if (effect is FillOverlayEffect overlay)
                {
                    text.Append(CultureInfo.InvariantCulture, $" overlay {overlay.Blend} ");
                    DescribePaint(text, list, overlay.Paint, indent);
                }
                else
                {
                    text.Append(' ').Append(effect);
                }
            }
        }
    }

    // The page of a builder that drew only the imported sub-list, and the description of what that DrawList draws.
    private static string DescribeImport(DisplayList page)
    {
        Assert.AreEqual(Opcode.DrawList, page.Commands[^1].Opcode);
        DrawListView view = page.Commands[^1].AsDrawList(page.Payloads);
        SubList imported = page.Resources[view.SubList];
        return Describe(page, imported.Commands, imported.Payloads);
    }

    // ------------------------------------------------------------------ copies and sharing

    [TestMethod]
    public void TwoLevelSource_WithSharedPaints_KeepsOneCopyOfEachResource()
    {
        DisplayList source = TwoLevelSource();
        DisplayListBuilder builder = NewBuilder();

        SubListId imported = builder.ImportSubList(source);
        builder.DrawList(imported);
        DisplayList page = builder.Build();

        Assert.AreEqual(source.Resources.PathCount, page.Resources.PathCount);
        Assert.AreEqual(1, page.Resources.PaintCount);
        Assert.AreEqual(1, page.Resources.StrokeCount);
        Assert.AreEqual(2, page.Resources.SubListCount, "The sub-list of the source and the imported page.");
        Assert.AreEqual(1, imported.Index);
        Assert.AreEqual(2, page.Resources[imported].Depth);
    }

    [TestMethod]
    public void ImportedResources_AreInternedAgainstTheResourcesTheBuilderAlreadyHolds()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId red = builder.AddPaint(BuilderFixtures.Red);
        PathId triangle = builder.AddPath(BuilderFixtures.Triangle);

        builder.ImportSubList(TwoLevelSource());

        Assert.AreEqual(red, builder.AddPaint(BuilderFixtures.Red));
        Assert.AreEqual(triangle, builder.AddPath(BuilderFixtures.Triangle));
        DisplayList page = builder.Build();
        Assert.AreEqual(1, page.Resources.PaintCount);
        Assert.AreEqual(2, page.Resources.PathCount);
    }

    [TestMethod]
    public void ImportedIds_NeverCollideWithTheIdsOfTheBuilder()
    {
        // The builder holds a different path, paint, stroke and sub-list first, so every imported ID is shifted; every ID the imported
        // commands hold must resolve to the value the source has at the source's ID.
        DisplayListBuilder builder = NewBuilder();
        PathId own = builder.AddPath(s_line);
        PaintId blue = builder.AddPaint(BuilderFixtures.Blue);
        StrokeId thick = builder.AddStroke(new StrokeStyle(9f));
        DisplayListBuilder ownSub = builder.BeginSubList();
        ownSub.StrokePath(own, thick, blue);
        SubListId ownId = ownSub.EndSubList();
        DisplayList source = RichSource();

        SubListId imported = builder.ImportSubList(source);
        builder.DrawList(ownId);
        builder.DrawList(imported);
        DisplayList page = builder.Build();

        Assert.AreNotEqual(ownId, imported);
        Assert.AreSame(s_line, page.Resources[own]);
        Assert.AreEqual(BuilderFixtures.Blue, page.Resources[blue]);
        Assert.AreEqual(new StrokeStyle(9f), page.Resources[thick]);
        Assert.AreEqual(Describe(source, source.Commands, source.Payloads), DescribeImport(page));
    }

    [TestMethod]
    public void DebugTextOfTheImport_EqualsTheCommandsOfTheSource()
    {
        DisplayList source = RichSource();
        DisplayListBuilder builder = NewBuilder();

        builder.DrawList(builder.ImportSubList(source));
        DisplayList page = builder.Build();

        string expected = Describe(source, source.Commands, source.Payloads);
        Assert.AreEqual(expected, DescribeImport(page));
        StringAssert.Contains(expected, "Vector");
        StringAssert.Contains(expected, "overlay Multiply Image Tile");
    }

    [TestMethod]
    public void IntoAnEmptyBuilder_TheCommandsAreTheSameCommands()
    {
        // With nothing in the builder first, the copies get the IDs of the source, so even the raw commands are equal.
        DisplayList source = TwoLevelSource();
        DisplayListBuilder builder = NewBuilder();

        SubListId imported = builder.ImportSubList(source);
        DisplayList page = builder.Build();

        CollectionAssert.AreEqual(source.Commands.ToArray(), page.Resources[imported].Commands.ToArray());
        CollectionAssert.AreEqual(source.Resources[new SubListId(0)].Commands.ToArray(), page.Resources[new SubListId(0)].Commands.ToArray());
    }

    [TestMethod]
    public void TheSameImportTwice_GivesTheSameIds()
    {
        static (int Paths, int Paints, SubListId Id) Import()
        {
            DisplayListBuilder builder = NewBuilder();
            builder.AddPath(s_line);
            SubListId id = builder.ImportSubList(RichSource());
            DisplayList page = builder.Build();
            return (page.Resources.PathCount, page.Resources.PaintCount, id);
        }

        Assert.AreEqual(Import(), Import());
    }

    [TestMethod]
    public void ImportedSubList_HasTheBoundsOfTheSource()
    {
        DisplayList source = TwoLevelSource();
        RectangleF union = default;
        foreach (RectangleF bounds in source.CommandBounds)
        {
            union = RectangleF.Union(union, bounds);
        }

        DisplayListBuilder builder = NewBuilder();
        builder.DrawList(builder.ImportSubList(source), Matrix3x2.CreateTranslation(100f, 0f));

        Assert.AreEqual(union.Offset(100f, 0f), builder.Build().GetCommandBounds(0));
    }

    [TestMethod]
    public void ImportIntoASubListBuilder_SharesTheTablesOfThePage()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();

        SubListId imported = sub.ImportSubList(TwoLevelSource());
        sub.DrawList(imported);
        SubListId outer = sub.EndSubList();
        builder.DrawList(outer);
        DisplayList page = builder.Build();

        Assert.AreEqual(3, page.Resources[outer].Depth);
        Assert.AreEqual(1, page.Resources.PaintCount);
    }

    // ------------------------------------------------------------------ limits and errors

    [TestMethod]
    public void DepthLimit_CountsTheImportedLevels()
    {
        // The source nests three sub-lists below its page; with a limit of 2 the page of the import cannot draw the third level.
        DisplayListBuilder source = NewBuilder();
        PathId square = source.AddPath(BuilderFixtures.Square);
        PaintId red = source.AddPaint(BuilderFixtures.Red);
        SubListId? previous = null;
        for (int level = 0; level < 3; level++)
        {
            DisplayListBuilder sub = source.BeginSubList();
            if (previous is { } inner)
            {
                sub.DrawList(inner);
            }

            sub.FillPath(square, red);
            previous = sub.EndSubList();
        }

        source.DrawList(previous!.Value);
        DisplayList list = source.Build();

        DisplayListBuilder limited = NewBuilder(ResourceLimits.Server with { MaxSubListDepth = 2 });
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => limited.ImportSubList(list));
        Assert.AreEqual(LimitIds.MaxSubListDepth, error.LimitId);

        DisplayListBuilder enough = NewBuilder(ResourceLimits.Server with { MaxSubListDepth = 3 });
        SubListId imported = enough.ImportSubList(list);
        Assert.AreEqual(4, enough.Build().Resources[imported].Depth);
    }

    [TestMethod]
    public void CommandLimit_CountsTheImportedCommands()
    {
        DisplayList source = TwoLevelSource();
        DisplayListBuilder builder = NewBuilder(ResourceLimits.Server with { MaxDisplayListCommands = source.CommandCount - 1 });

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => builder.ImportSubList(source));

        Assert.AreEqual(LimitIds.MaxDisplayListCommands, error.LimitId);
    }

    [TestMethod]
    public void ResourceLimit_CountsTheImportedResources()
    {
        DisplayList source = RichSource();
        DisplayListBuilder builder = NewBuilder(ResourceLimits.Server with { MaxDisplayListResourcesPerKind = 2 });

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => builder.ImportSubList(source));

        Assert.AreEqual(LimitIds.MaxDisplayListResourcesPerKind, error.LimitId);
    }

    [TestMethod]
    public void NullSource_AndAFinishedSubListBuilder_AreRejected()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.EndSubList();

        Assert.ThrowsExactly<ArgumentNullException>(() => builder.ImportSubList(null!));
        Assert.ThrowsExactly<InvalidOperationException>(() => sub.ImportSubList(TwoLevelSource()));
    }

    [TestMethod]
    public void TheSourceIsNotChanged()
    {
        DisplayList source = RichSource();
        string before = Describe(source, source.Commands, source.Payloads);

        NewBuilder().ImportSubList(source);

        Assert.AreEqual(before, Describe(source, source.Commands, source.Payloads));
    }
}
