// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the pattern writer (T29.04.03, FR-SVG-031, SR-SVG-012): the markup of sub-list and image patterns, the tile grid of an image paint (its natural size, scale and alignment against the painted area),
/// the two and four mirrored copies of the flip modes, the single clipped image of mode None, and the paints that cannot be written yet. The image content is the seam of the image writer (T29.07.01); the
/// tests give the emitter a stand-in that writes a marker element with the placement matrix it was asked for. The expected numbers are worked out by hand from the rules of spec 03 section 4.3 and
/// are written out in the tests. The visual scenes in three browsers wait for the browser corpus (TR-SVG-004).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgPatternWriterTests
{
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\">";

    private static readonly SizeF s_page = new(400f, 400f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    // Stands in for the image writer: <image data-image="n" transform="matrix(placement)"/>.
    private static readonly SvgImagePlacementWriter s_marker = static (buffer, page, image, placement) =>
    {
        _ = buffer.StartElement("image")
            .Attribute("data-image", image.Index)
            .AttributeMatrix("transform", placement.M11, placement.M12, placement.M21, placement.M22, placement.M31, placement.M32)
            .EndElement();
    };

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

    private static DisplayListBuilder Page()
    {
        return new DisplayListBuilder(s_page);
    }

    private static void Fill(DisplayListBuilder builder, Path path, Paint paint)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(paint));
    }

    // A tile sub-list that fills a rectangle with a color.
    private static SubListId Tile(DisplayListBuilder page, float x, float y, float width, float height, ColorF color)
    {
        DisplayListBuilder tile = page.BeginSubList();
        tile.FillPath(page.AddPath(Rect(x, y, width, height)), page.AddPaint(new SolidPaint(color)));
        return tile.EndSubList();
    }

    // A raster image of pixel size (w, h) at 72 dpi unless a resolution is given: natural size in points is the pixel size.
    private static ImageId Picture(DisplayListBuilder page, int width, int height, float dpi = 72f, RectangleF? crop = null, string name = "picture")
    {
        return page.AddImage(ImageResource.CreateRaster(BlobId.Compute(System.Text.Encoding.UTF8.GetBytes(name)), ImageFormat.Png, new Size2I(width, height), dpi, dpi, crop: crop));
    }

    // The definitions and the body, between <svg> and </svg>.
    private static string Emit(DisplayListBuilder builder, SvgImagePlacementWriter? images = null, SvgProfile profile = SvgProfile.Svg11, int decimals = 4)
    {
        var definitions = new SvgDefinitions();
        var body = new SvgPageBuffer(decimals);
        new SvgPageEmitter(body, definitions, accessibility: false, profile: profile, imageWriter: images).EmitPage(builder.Build());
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
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    private static string Pattern(string attributes, string content)
    {
        return "<pattern id=\"pt1\" patternUnits=\"userSpaceOnUse\" " + attributes + ">" + content + "</pattern>";
    }

    // ------------------------------------------------------------------ sub-list patterns (FR-SVG-031)

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void ASubListPattern_IsAUserSpacePattern_WithTheTileContentAndThePaintTransform()
    {
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 0f, 0f, 5f, 5f, s_red);
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 10f, 10f), Matrix3x2.CreateScale(2f)));

        Assert.AreEqual(
            "<defs>" + Pattern("x=\"0\" y=\"0\" width=\"10\" height=\"10\" patternTransform=\"matrix(2 0 0 2 0 0)\"", "<rect x=\"0\" y=\"0\" width=\"5\" height=\"5\" fill=\"#ff0000\" />") + "</defs>"
            + "<rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"url(#pt1)\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void TheIdentityTransform_IsLeftOut()
    {
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 0f, 0f, 5f, 5f, s_red);
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 10f, 12.5f)));

        string svg = Emit(builder);

        Assert.Contains("<pattern id=\"pt1\" patternUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"10\" height=\"12.5\">", svg);
        Assert.DoesNotContain("patternTransform", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void ATileThatDoesNotStartAtTheOrigin_IsMovedByThePatternTransform_AndItsContentBack()
    {
        // The tile rectangle starts at (2, 3); the paint transform moves by (5, 6): a point of the content is at p, in the tile at p - (2, 3), and in the command at p + (5, 6).
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 2f, 3f, 5f, 5f, s_blue);
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, new RectangleF(2f, 3f, 10f, 10f), Matrix3x2.CreateTranslation(5f, 6f)));

        Assert.AreEqual(
            "<defs>" + Pattern(
                "x=\"0\" y=\"0\" width=\"10\" height=\"10\" patternTransform=\"matrix(1 0 0 1 7 9)\"",
                "<g transform=\"matrix(1 0 0 1 -2 -3)\"><rect x=\"2\" y=\"3\" width=\"5\" height=\"5\" fill=\"#0000ff\" /></g>") + "</defs>"
            + "<rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"url(#pt1)\" />",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void ThePatternTransform_FollowsTheOriginOfTheTile_ThroughAScaleAndASkew()
    {
        // translate(2, 3) then (2 0.5 -0.25 3 4 5): (2, 3) goes to (2*2 + 3*-0.25 + 4, 2*0.5 + 3*3 + 5) = (7.25, 15).
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 2f, 3f, 5f, 5f, s_blue);
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, new RectangleF(2f, 3f, 10f, 10f), new Matrix3x2(2f, 0.5f, -0.25f, 3f, 4f, 5f)));

        Assert.Contains("patternTransform=\"matrix(2 0.5 -0.25 3 7.25 15)\"", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void AStrokeWithAPattern_IsAStrokeReference()
    {
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 0f, 0f, 5f, 5f, s_red);
        builder.StrokePath(builder.AddPath(Rect(0f, 0f, 50f, 50f)), builder.AddStroke(new StrokeStyle(4f)), builder.AddPaint(PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 10f, 10f))));

        string svg = Emit(builder);

        Assert.Contains("fill=\"none\" stroke=\"url(#pt1)\" stroke-width=\"4\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void EqualPatterns_AreWrittenOnce_AndDifferentOnesAreNot()
    {
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 0f, 0f, 5f, 5f, s_red);
        var rect = new RectangleF(0f, 0f, 10f, 10f);
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, rect));
        Fill(builder, Rect(0f, 0f, 50f, 50f), PatternPaint.FromSubList(tile, rect));
        Fill(builder, Rect(0f, 0f, 20f, 20f), PatternPaint.FromSubList(tile, rect, Matrix3x2.CreateScale(2f)));

        string svg = Emit(builder);

        Assert.AreEqual(2, Regex.Count(svg, "<pattern "));
        Assert.AreEqual(2, Regex.Count(svg, "fill=\"url\\(#pt1\\)\""));
        Assert.AreEqual(1, Regex.Count(svg, "fill=\"url\\(#pt2\\)\""));
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void ATileThatPaintsWithAPattern_DefinesTheInnerOneFirst()
    {
        DisplayListBuilder builder = Page();
        SubListId inner = Tile(builder, 0f, 0f, 2f, 2f, s_red);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.FillPath(builder.AddPath(Rect(0f, 0f, 8f, 8f)), builder.AddPaint(PatternPaint.FromSubList(inner, new RectangleF(0f, 0f, 4f, 4f))));
        SubListId outer = outerBuilder.EndSubList();
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(outer, new RectangleF(0f, 0f, 8f, 8f)));

        string svg = Emit(builder);

        Assert.AreEqual(
            "<defs>"
            + Pattern("x=\"0\" y=\"0\" width=\"4\" height=\"4\"", "<rect x=\"0\" y=\"0\" width=\"2\" height=\"2\" fill=\"#ff0000\" />")
            + "<pattern id=\"pt2\" patternUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"8\" height=\"8\"><rect x=\"0\" y=\"0\" width=\"8\" height=\"8\" fill=\"url(#pt1)\" /></pattern>"
            + "</defs><rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"url(#pt2)\" />",
            svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void ATileThatDrawsNothing_PaintsNothing()
    {
        DisplayListBuilder builder = Page();
        DisplayListBuilder empty = builder.BeginSubList();
        SubListId tile = empty.EndSubList();
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 10f, 10f)));
        DisplayListBuilder invisible = Page();
        SubListId clear = Tile(invisible, 0f, 0f, 5f, 5f, new ColorF(1f, 0f, 0f, 0f));
        Fill(invisible, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(clear, new RectangleF(0f, 0f, 10f, 10f)));

        Assert.AreEqual(string.Empty, Emit(builder));
        Assert.AreEqual(string.Empty, Emit(invisible));
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void ATileTooSmallForTheCoordinatePrecision_NamesTheGap()
    {
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 0f, 0f, 1f, 1f, s_red);
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 0.00001f, 5f)));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder));

        Assert.Contains("too small", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void APatternPaintThatCannotBeInverted_DrawsNothing()
    {
        DisplayListBuilder builder = Page();
        SubListId tile = Tile(builder, 0f, 0f, 5f, 5f, s_red);
        builder.PushTransform(new Matrix3x2(1f, 2f, 2f, 4f, 0f, 0f));
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 10f, 10f)));
        builder.PopTransform();

        // The builder may already have dropped the command (FR-DLS-037); either way nothing is drawn.
        Assert.AreEqual(string.Empty, Emit(builder));
    }

    // ------------------------------------------------------------------ image tiles of a pattern paint

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void AnImagePattern_HoldsOneImage_OverTheTile()
    {
        DisplayListBuilder builder = Page();
        ImageId image = Picture(builder, 10, 20);
        Fill(builder, Rect(0f, 0f, 100f, 100f), PatternPaint.FromImage(image, new RectangleF(0f, 0f, 10f, 20f)));

        Assert.AreEqual(
            "<defs>" + Pattern("x=\"0\" y=\"0\" width=\"10\" height=\"20\"", "<image data-image=\"0\" transform=\"matrix(10 0 0 20 0 0)\" />") + "</defs>"
            + "<rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"url(#pt1)\" />",
            Emit(builder, s_marker));
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    public void ImagePaints_WithoutAnImageWriter_AreRefused()
    {
        DisplayListBuilder tile = Page();
        Fill(tile, Rect(0f, 0f, 100f, 100f), PatternPaint.FromImage(Picture(tile, 10, 20), new RectangleF(0f, 0f, 10f, 20f)));
        DisplayListBuilder tiled = Page();
        Fill(tiled, Rect(0f, 0f, 100f, 100f), new ImagePaint(Picture(tiled, 10, 20), ImageTileMode.Tile));
        DisplayListBuilder single = Page();
        Fill(single, Rect(0f, 0f, 100f, 100f), new ImagePaint(Picture(single, 10, 20), ImageTileMode.None));

        foreach (DisplayListBuilder scene in new[] { tile, tiled, single })
        {
            NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(scene));
            Assert.Contains("an image writer", exception.Message);
        }
    }

    // ------------------------------------------------------------------ tiled image paints (SR-SVG-012)

    // An image of 100 x 50 points, scaled by (0.5, 2): tiles of 50 x 100, over a shape whose bounds are (10, 20) to (210, 320).
    private static DisplayListBuilder ImageScene(ImageTileMode mode, ImageAlignment alignment, Matrix3x2? transform = null, RectangleF? crop = null, int pixelsWide = 100, float dpi = 72f)
    {
        DisplayListBuilder builder = Page();
        ImageId image = Picture(builder, pixelsWide, 50, dpi, crop);
        Fill(builder, Rect(10f, 20f, 200f, 300f), new ImagePaint(image, mode, alignment, 0.5f, 2f, transform));
        return builder;
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    [Requirement("FR-SVG-031")]
    public void Tile_IsAPatternOfOneImage_WithTheTileAtItsAlignedOrigin()
    {
        // Centered: x = 10 + (200 - 50) / 2 = 85, y = 20 + (300 - 100) / 2 = 120.
        Assert.AreEqual(
            "<defs>" + Pattern("x=\"0\" y=\"0\" width=\"50\" height=\"100\" patternTransform=\"matrix(1 0 0 1 85 120)\"", "<image data-image=\"0\" transform=\"matrix(50 0 0 100 0 0)\" />") + "</defs>"
            + "<rect x=\"10\" y=\"20\" width=\"200\" height=\"300\" fill=\"url(#pt1)\" />",
            Emit(ImageScene(ImageTileMode.Tile, ImageAlignment.Center), s_marker));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void TheAlignment_PlacesTheFirstTileAgainstTheSameCornerOrEdgeOfTheShape()
    {
        // Free room is (150, 200): the origin is at the top-left (10, 20) plus the fraction of it for each alignment.
        (ImageAlignment Alignment, string Origin)[] cases =
        [
            (ImageAlignment.TopLeft, "10 20"),
            (ImageAlignment.Top, "85 20"),
            (ImageAlignment.TopRight, "160 20"),
            (ImageAlignment.Left, "10 120"),
            (ImageAlignment.Center, "85 120"),
            (ImageAlignment.Right, "160 120"),
            (ImageAlignment.BottomLeft, "10 220"),
            (ImageAlignment.Bottom, "85 220"),
            (ImageAlignment.BottomRight, "160 220"),
        ];
        foreach ((ImageAlignment alignment, string origin) in cases)
        {
            Assert.Contains($"patternTransform=\"matrix(1 0 0 1 {origin})\"", Emit(ImageScene(ImageTileMode.Tile, alignment), s_marker), alignment.ToString());
        }
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void TheFillBox_IsTheShapeInTilingSpace()
    {
        // The paint transform scales by 2, so the shape (10, 20, 200, 300) is the box (5, 10, 100, 150) in tiling space: centered, x = 5 + (100 - 50) / 2 = 30, y = 10 + (150 - 100) / 2 = 35.
        // patternTransform is translate(30, 35) then scale(2): (2 0 0 2 60 70).
        Assert.Contains(
            "patternTransform=\"matrix(2 0 0 2 60 70)\"",
            Emit(ImageScene(ImageTileMode.Tile, ImageAlignment.Center, Matrix3x2.CreateScale(2f)), s_marker));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void TheNaturalSize_FollowsTheResolutionAndTheCrop()
    {
        // 96 x 50 pixels without a stated resolution count as 96 dpi: 72 x 37.5 points, scaled by (0.5, 2): 36 x 75.
        string unstated = Emit(ImageScene(ImageTileMode.Tile, ImageAlignment.TopLeft, pixelsWide: 96, dpi: 0f), s_marker);
        // 100 x 50 pixels at 144 dpi: 50 x 25 points, scaled: 25 x 50.
        string dense = Emit(ImageScene(ImageTileMode.Tile, ImageAlignment.TopLeft, dpi: 144f), s_marker);
        // A crop of the left half: 50 x 50 points, scaled: 25 x 100.
        string cropped = Emit(ImageScene(ImageTileMode.Tile, ImageAlignment.TopLeft, crop: new RectangleF(0f, 0f, 0.5f, 1f)), s_marker);

        Assert.Contains("width=\"36\" height=\"75\"", unstated);
        Assert.Contains("width=\"25\" height=\"50\"", dense);
        Assert.Contains("width=\"25\" height=\"100\"", cropped);
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void FlipX_IsAPatternOfTwoCopies_TheSecondMirrored()
    {
        Assert.AreEqual(
            "<defs>" + Pattern(
                "x=\"0\" y=\"0\" width=\"100\" height=\"100\" patternTransform=\"matrix(1 0 0 1 10 20)\"",
                "<image data-image=\"0\" transform=\"matrix(50 0 0 100 0 0)\" /><image data-image=\"0\" transform=\"matrix(-50 0 0 100 100 0)\" />") + "</defs>"
            + "<rect x=\"10\" y=\"20\" width=\"200\" height=\"300\" fill=\"url(#pt1)\" />",
            Emit(ImageScene(ImageTileMode.FlipX, ImageAlignment.TopLeft), s_marker));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void FlipY_IsAPatternOfTwoCopies_TheSecondMirrored()
    {
        Assert.AreEqual(
            "<defs>" + Pattern(
                "x=\"0\" y=\"0\" width=\"50\" height=\"200\" patternTransform=\"matrix(1 0 0 1 10 20)\"",
                "<image data-image=\"0\" transform=\"matrix(50 0 0 100 0 0)\" /><image data-image=\"0\" transform=\"matrix(50 0 0 -100 0 200)\" />") + "</defs>"
            + "<rect x=\"10\" y=\"20\" width=\"200\" height=\"300\" fill=\"url(#pt1)\" />",
            Emit(ImageScene(ImageTileMode.FlipY, ImageAlignment.TopLeft), s_marker));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void FlipXY_IsAPatternOfFourCopies_MirroredByTheirOwnColumnAndRow()
    {
        // Row by row: (0, 0) as it is, (1, 0) mirrored horizontally only, (0, 1) vertically only, (1, 1) both.
        Assert.AreEqual(
            "<defs>" + Pattern(
                "x=\"0\" y=\"0\" width=\"100\" height=\"200\" patternTransform=\"matrix(1 0 0 1 10 20)\"",
                "<image data-image=\"0\" transform=\"matrix(50 0 0 100 0 0)\" />"
                + "<image data-image=\"0\" transform=\"matrix(-50 0 0 100 100 0)\" />"
                + "<image data-image=\"0\" transform=\"matrix(50 0 0 -100 0 200)\" />"
                + "<image data-image=\"0\" transform=\"matrix(-50 0 0 -100 100 200)\" />") + "</defs>"
            + "<rect x=\"10\" y=\"20\" width=\"200\" height=\"300\" fill=\"url(#pt1)\" />",
            Emit(ImageScene(ImageTileMode.FlipXY, ImageAlignment.TopLeft), s_marker));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void TheMirroredCopies_LandInTheirOwnCell_WithTheEdgesSwapped()
    {
        // The unit square's left edge (u = 0) of a mirrored copy is at the right edge of its cell, so the two copies agree along their shared edge.
        var buffers = new List<Matrix3x2>();
        SvgImagePlacementWriter record = (buffer, page, image, placement) => buffers.Add(placement);
        _ = Emit(ImageScene(ImageTileMode.FlipXY, ImageAlignment.TopLeft), record);

        Assert.HasCount(4, buffers);
        Assert.AreEqual(new Vector2(0f, 0f), Vector2.Transform(new Vector2(0f, 0f), buffers[0]));
        Assert.AreEqual(new Vector2(100f, 0f), Vector2.Transform(new Vector2(0f, 0f), buffers[1]));
        Assert.AreEqual(new Vector2(50f, 100f), Vector2.Transform(new Vector2(1f, 1f), buffers[1]));
        Assert.AreEqual(new Vector2(0f, 200f), Vector2.Transform(new Vector2(0f, 0f), buffers[2]));
        Assert.AreEqual(new Vector2(100f, 200f), Vector2.Transform(new Vector2(0f, 0f), buffers[3]));
        Assert.AreEqual(new Vector2(50f, 100f), Vector2.Transform(new Vector2(1f, 1f), buffers[3]));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    [Requirement("FR-SVG-031")]
    public void ModeNone_IsAnImageClippedToThePaintedArea_NotAPattern()
    {
        // Centered tile (50 x 100) at (85, 120), once; the shape is the clip.
        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"10\" y=\"20\" width=\"200\" height=\"300\" clip-rule=\"nonzero\" /></clipPath></defs>"
            + "<g clip-path=\"url(#cp1)\"><image data-image=\"0\" transform=\"matrix(50 0 0 100 85 120)\" /></g>",
            Emit(ImageScene(ImageTileMode.None, ImageAlignment.Center), s_marker));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void ModeNone_PutsThePaintTransformIntoThePlacement()
    {
        // Tile at (30, 35) of size 50 x 100 in tiling space, scaled by 2: the unit square maps to (100 0 0 200 60 70).
        Assert.Contains(
            "<image data-image=\"0\" transform=\"matrix(100 0 0 200 60 70)\" />",
            Emit(ImageScene(ImageTileMode.None, ImageAlignment.Center, Matrix3x2.CreateScale(2f)), s_marker));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void AStrokeWithAnUntiledImage_IsClippedToTheOutlineOfTheStroke()
    {
        DisplayListBuilder builder = Page();
        ImageId image = Picture(builder, 100, 50);
        builder.StrokePath(builder.AddPath(Rect(10f, 20f, 200f, 300f)), builder.AddStroke(new StrokeStyle(4f)), builder.AddPaint(new ImagePaint(image, ImageTileMode.None, ImageAlignment.TopLeft)));

        string svg = Emit(builder, s_marker);

        Assert.Contains("<g clip-path=\"url(#cp1)\"><image data-image=\"0\" transform=\"matrix(100 0 0 50 10 20)\" /></g>", svg);
        Assert.DoesNotContain("stroke=", svg);
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void ATiledImageStroke_IsAStrokeReference()
    {
        DisplayListBuilder builder = Page();
        ImageId image = Picture(builder, 100, 50);
        builder.StrokePath(builder.AddPath(Rect(10f, 20f, 200f, 300f)), builder.AddStroke(new StrokeStyle(4f)), builder.AddPaint(new ImagePaint(image, ImageTileMode.Tile)));

        Assert.Contains("fill=\"none\" stroke=\"url(#pt1)\"", Emit(builder, s_marker));
    }

    // ------------------------------------------------------------------ the writer on its own

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void TheWriter_RefusesNoneAndNulls()
    {
        DisplayListBuilder builder = Page();
        ImageId image = Picture(builder, 10, 10);
        DisplayList page = builder.Build();
        var definitions = new SvgDefinitions();
        var grid = new SvgTileGrid(0d, 0d, 10d, 10d);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgPatternWriter.DefineImagePattern(definitions, 3, page, image, grid, ImageTileMode.None, Matrix3x2.Identity, s_marker));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPatternWriter.DefineImagePattern(definitions, 3, page, image, grid, ImageTileMode.Tile, Matrix3x2.Identity, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPatternWriter.NaturalSize(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgPatternWriter.GridOf(null!));
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void AnImageThatHasNoUsableSize_PaintsNothing()
    {
        // A fill box that is not finite or an image with no natural size has no grid.
        DisplayListBuilder builder = Page();
        var resource = ImageResource.CreateRaster(BlobId.Compute("x"u8), ImageFormat.Png, new Size2I(10, 10), 72f, 72f);
        _ = builder.AddImage(resource);
        var paint = new ImagePaint(new ImageId(0));

        Assert.IsFalse(SvgPatternWriter.TryCreateGrid(paint, resource, new RectangleF(float.NaN, 0f, 1f, 1f), out _));
        Assert.IsTrue(SvgPatternWriter.TryCreateGrid(paint, resource, new RectangleF(1f, 2f, 3f, 4f), out SvgTileGrid grid));
        Assert.AreEqual(new SvgTileGrid(1d, 2d, 10d, 10d), grid);
    }

    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoEmissions_AreByteIdentical()
    {
        static DisplayListBuilder Scene()
        {
            DisplayListBuilder builder = ImageScene(ImageTileMode.FlipXY, ImageAlignment.Center, new Matrix3x2(1.5f, 0.25f, -0.5f, 1f, 3f, 4f));
            SubListId tile = Tile(builder, 1f, 2f, 3f, 4f, s_blue);
            Fill(builder, Rect(0f, 0f, 77f, 33f), PatternPaint.FromSubList(tile, new RectangleF(1f, 2f, 7.5f, 3.25f), Matrix3x2.CreateRotation(0.3f)));
            return builder;
        }

        Assert.AreEqual(Emit(Scene(), s_marker, SvgProfile.Svg2), Emit(Scene(), s_marker, SvgProfile.Svg2));
    }
}
