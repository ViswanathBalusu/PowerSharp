// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Numerics;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Images;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Reuse;

/// <summary>
/// Tests of the tiling patterns of pattern paints (T27.07.02): the pattern dictionary and content, the matrix as the paint transform times
/// the CTM at the point of use under nested transforms, interning by paint and effective matrix, patterns inside Form XObjects and
/// patterns, and the state a pattern fill leaves behind. The expected matrices are worked out by hand from ISO 32000-2 section 8.7.3 and
/// the row-vector convention of section 8.3.4; the dictionary texts are written by hand from section 8.7.3.1 (Table 75).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TilingPatternWriterTests
{
    private const string Flip = "1 0 0 -1 0 100 cm\n";
    // A pattern can be drawn with any opacity in effect, so its opaque color says so (FR-PDF-135).
    private const string BlueSquare = "0 0 1 rg\n/GS1 gs\n0 0 4 4 re\nf\n";
    private const string FilledRect = "10 10 30 20 re\nf\n";

    private static readonly SizeF s_pageSize = new(200, 100);
    private static readonly RectangleF s_tile = new(0, 0, 8, 8);
    private static readonly ColorF s_blue = new(0, 0, 1, 1);
    private static readonly ColorF s_red = new(1, 0, 0, 1);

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

    // A tile sub-list that fills the square (0, 0, 4, 4) with blue.
    private static SubListId BlueTile(DisplayListBuilder page)
    {
        DisplayListBuilder tile = page.BeginSubList();
        tile.FillPath(page.AddPath(Rect(0, 0, 4, 4)), page.AddPaint(new SolidPaint(s_blue)));
        return tile.EndSubList();
    }

    private static PaintId PatternOf(DisplayListBuilder page, Matrix3x2? transform = null, RectangleF? tileRect = null)
    {
        return page.AddPaint(PatternPaint.FromSubList(BlueTile(page), tileRect ?? s_tile, transform));
    }

    private static PaintId ImagePattern(DisplayListBuilder page, ImageResource image, RectangleF tileRect)
    {
        return page.AddPaint(PatternPaint.FromImage(page.AddImage(image), tileRect));
    }

    private static DisplayList ImagePage(ImageResource image, RectangleF? tileRect = null)
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), ImagePattern(builder, image, tileRect ?? s_tile));
        return builder.Build();
    }

    private static List<(int Number, string Dictionary, byte[] Data)> Images(byte[] file)
    {
        return [.. ExportedPdf.TopLevelStreams(file).Where(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal))];
    }

    private static byte[] Export(DisplayList page)
    {
        return ExportedPdf.Export([page], ExportedPdf.PlainClassic);
    }

    private static List<(int Number, string Dictionary, string Data)> Patterns(byte[] file)
    {
        return
        [
            .. ExportedPdf.TopLevelStreams(file)
                .Where(static s => s.Dictionary.Contains("/PatternType 1", StringComparison.Ordinal))
                .Select(static s => (s.Number, s.Dictionary, System.Text.Encoding.ASCII.GetString(s.Data))),
        ];
    }

    private static string Matrix(string dictionary)
    {
        int start = dictionary.IndexOf("/Matrix[", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, start, "The pattern has no /Matrix: " + dictionary);
        start += "/Matrix[".Length;
        return dictionary[start..dictionary.IndexOf(']', start)];
    }

    // The pattern dictionary and content ------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-130")]
    [Requirement("SR-PDF-045")]
    public void PatternPaint_BecomesAColoredTilingPatternWithTheTileAsContent()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder));
        byte[] file = Export(builder.Build());

        // The page: the Pattern color space, the pattern, the path; in a q of its own so that no other color is disturbed.
        Assert.AreEqual(Flip + "q\n/Pattern cs\n/P1 scn\n" + FilledRect + "Q\n", ExportedPdf.ContentStreams(file).Single());
        List<(int Number, string Dictionary, string Data)> patterns = Patterns(file);
        Assert.HasCount(1, patterns);

        // The tile rectangle (0, 0, 8, 8) is the box and the step; the matrix is the page flip alone; the tile is drawn in tile space.
        Assert.Contains("/Type/Pattern/PatternType 1/PaintType 1/TilingType 1/BBox[0 0 8 8]/XStep 8/YStep 8/Matrix[1 0 0 -1 0 100]/Resources<</ExtGState<</GS1 6 0 R>>>>", patterns[0].Dictionary);
        Assert.AreEqual(BlueSquare, patterns[0].Data);

        // The page names the pattern with the number that was allocated when the page first referred to it (FR-PDF-022).
        Assert.AreEqual(5, patterns[0].Number);
        Assert.Contains("/Resources<</Pattern<</P1 5 0 R>>>>", ExportedPdf.ObjectBody(file, 3));
    }

    [TestMethod]
    [Requirement("SR-PDF-045")]
    public void TileRectangle_GivesTheBoxAndTheStepsRoundedTogether()
    {
        // 3.14159 and 2.00004 round to 3.1416 and 2; the box is exactly one step wide and high from its rounded origin.
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder, tileRect: new RectangleF(0.5f, 0.25f, 3.14159f, 2.00004f)));
        List<(int Number, string Dictionary, string Data)> patterns = Patterns(Export(builder.Build()));

        Assert.HasCount(1, patterns);
        Assert.Contains("/BBox[0.5 0.25 3.6416 2.25]/XStep 3.1416/YStep 2/", patterns[0].Dictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Matrix_IsWrittenRoundedToOneTenThousandth()
    {
        // The paint transform scales by 0.33333 and moves by 1.23456; the flip is composed with them: a = 0.33333, d = -0.33333, f = 100 - 1.23456.
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder, new Matrix3x2(0.33333f, 0, 0, 0.33333f, 1.23456f, 1.23456f)));
        List<(int Number, string Dictionary, string Data)> patterns = Patterns(Export(builder.Build()));

        Assert.AreEqual("0.3333 0 0 -0.3333 1.2346 98.7654", Matrix(patterns.Single().Dictionary));
    }

    // The matrix ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-130")]
    [Requirement("SR-PDF-045")]
    public void Matrix_IsThePaintTransformTimesTheCtm_UnderNestedTransforms()
    {
        // A tile point p goes through the paint transform S (scale 2, move by 3, 4), then the inner transform (a quarter turn),
        // then the outer one (move by 10, 20), then the page flip (y becomes 100 - y):
        //   S: (2x + 3, 2y + 4)   turn (x, y) -> (-y, x): (-2y - 4, 2x + 3)   move: (-2y + 6, 2x + 23)   flip: (-2y + 6, 77 - 2x)
        // so x' = 0x - 2y + 6 and y' = -2x + 0y + 77, which is the matrix [a b c d e f] = [0 -2 -2 0 6 77].
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder, new Matrix3x2(2, 0, 0, 2, 3, 4));
        builder.PushTransform(Matrix3x2.CreateTranslation(10, 20));
        builder.PushTransform(new Matrix3x2(0, 1, -1, 0, 0, 0));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), paint);
        builder.PopTransform();
        builder.PopTransform();
        List<(int Number, string Dictionary, string Data)> patterns = Patterns(Export(builder.Build()));

        Assert.AreEqual("0 -2 -2 0 6 77", Matrix(patterns.Single().Dictionary));
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void Matrix_FollowsTheComposedTransformsOfAnArbitraryScene()
    {
        // The same composition computed with System.Numerics, whose product applies the left matrix first.
        Matrix3x2 paintTransform = new(1.5f, 0.5f, -0.25f, 2, 7, -3);
        Matrix3x2 outer = new(0.5f, 0, 0, 0.5f, 20, 30);
        Matrix3x2 inner = new(1, 0.25f, 0, 1, -5, 12);
        Matrix3x2 expected = paintTransform * inner * outer * new Matrix3x2(1, 0, 0, -1, 0, 100);

        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder, paintTransform);
        builder.PushTransform(outer);
        builder.PushTransform(inner);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), paint);
        builder.PopTransform();
        builder.PopTransform();
        List<(int Number, string Dictionary, string Data)> patterns = Patterns(Export(builder.Build()));

        string[] actual = Matrix(patterns.Single().Dictionary).Split(' ');
        float[] wanted = [expected.M11, expected.M12, expected.M21, expected.M22, expected.M31, expected.M32];
        Assert.HasCount(6, actual);
        for (int i = 0; i < 6; i++)
        {
            Assert.AreEqual(wanted[i], float.Parse(actual[i], System.Globalization.CultureInfo.InvariantCulture), 1e-4f, "entry " + i);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void MatrixOfAStrokeWithAPattern_UsesTheSameCtm()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder);
        builder.PushTransform(Matrix3x2.CreateTranslation(10, 20));
        builder.StrokePath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddStroke(new StrokeStyle(2)), paint);
        builder.PopTransform();
        byte[] file = Export(builder.Build());

        // Move by (10, 20), then flip: y' = 100 - (y + 20) = 80 - y.
        Assert.AreEqual("1 0 0 -1 10 80", Matrix(Patterns(file).Single().Dictionary));
    }

    [TestMethod]
    [Requirement("FR-DLS-037")]
    [Requirement("FR-PDF-134")]
    public void MatrixThatRoundsToSingular_IsARasterIsland()
    {
        // The paint space is invertible, so the fill has a color, but the matrix would round to 0 0 0 0 0 100 in the file.
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder, Matrix3x2.CreateScale(0.00001f)));
        byte[] file = Export(builder.Build());

        Assert.IsEmpty(Patterns(file));
        Assert.IsNotEmpty(Images(file));
    }

    // Interning -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-132")]
    public void SamePaintAtTheSameMatrix_IsOnePattern()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder);
        PathId first = builder.AddPath(Rect(10, 10, 30, 20));
        PathId second = builder.AddPath(Rect(60, 10, 30, 20));
        builder.FillPath(first, paint);
        builder.FillPath(second, paint);
        byte[] file = Export(builder.Build());

        Assert.HasCount(1, Patterns(file));
        Assert.AreEqual(
            Flip + "q\n/Pattern cs\n/P1 scn\n" + FilledRect + "Q\nq\n/Pattern cs\n/P1 scn\n60 10 30 20 re\nf\nQ\n",
            ExportedPdf.ContentStreams(file).Single());
    }

    [TestMethod]
    [Requirement("FR-PDF-132")]
    public void SamePaintAtAnotherCtm_IsAnotherPattern()
    {
        // The pattern matrix depends on the CTM, so the same paint under another transform needs its own pattern object.
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder);
        PathId path = builder.AddPath(Rect(10, 10, 30, 20));
        builder.FillPath(path, paint);
        builder.PushTransform(Matrix3x2.CreateTranslation(50, 0));
        builder.FillPath(path, paint);
        builder.FillPath(path, paint);
        builder.PopTransform();
        byte[] file = Export(builder.Build());

        List<(int Number, string Dictionary, string Data)> patterns = Patterns(file);
        Assert.HasCount(2, patterns);
        Assert.AreEqual("1 0 0 -1 0 100", Matrix(patterns[0].Dictionary));
        Assert.AreEqual("1 0 0 -1 50 100", Matrix(patterns[1].Dictionary));
        Assert.Contains("/Resources<</Pattern<</P1 5 0 R/P2 7 0 R>>>>", ExportedPdf.ObjectBody(file, 3));
        Assert.AreEqual(
            Flip + "q\n/Pattern cs\n/P1 scn\n" + FilledRect + "Q\nq\n1 0 0 1 50 0 cm\nq\n/Pattern cs\n/P2 scn\n" + FilledRect + "Q\nq\n/Pattern cs\n/P2 scn\n" + FilledRect + "Q\nQ\n",
            ExportedPdf.ContentStreams(file).Single());
    }

    [TestMethod]
    [Requirement("FR-PDF-132")]
    public void PatternsOfTwoPagesWithTheSameTile_AreOneObjectWhenTheTilesHaveOneKey()
    {
        DisplayListBuilder firstBuilder = new(s_pageSize);
        PaintId firstPaint = PatternOf(firstBuilder);
        DisplayList first = firstBuilder.Build();
        DisplayListBuilder secondBuilder = new(s_pageSize);
        PaintId secondPaint = PatternOf(secondBuilder);
        DisplayList second = secondBuilder.Build();

        using MemoryStream output = new();
        using CountingOutput counting = new(output);
        PdfObjectWriter objects = new(counting);
        using PdfStreamWriter streams = new(objects);
        PdfContentWriterSettings settings = new() { OneOperatorPerLine = true };

        // A key function that names equal tiles (spec 24 FR-SCN-260) makes the copies on the two pages one tile.
        FormXObjectRegistry registry = new(objects, streams, settings, PdfStreamFilter.None, identify: static (_, _) => "tile");
        TilingPatternWriter writer = new(objects, streams, settings, PdfStreamFilter.None, registry);
        PdfMatrix matrix = new(1, 0, 0, -1, 0, 100);
        PdfResourceScope firstScope = new();
        PdfResourceScope secondScope = new();

        Assert.IsTrue(writer.TryUse(first, (PatternPaint)first.Resources[firstPaint], matrix, 1, firstScope, CancellationToken.None, out string? firstName));
        Assert.IsTrue(writer.TryUse(second, (PatternPaint)second.Resources[secondPaint], matrix, 1, secondScope, CancellationToken.None, out string? secondName));
        Assert.AreEqual("P1", firstName);
        Assert.AreEqual("P1", secondName);
        Assert.AreEqual(1, writer.PatternCount);

        // Another matrix is another pattern even for the same tile.
        Assert.IsTrue(writer.TryUse(second, (PatternPaint)second.Resources[secondPaint], matrix with { E = 5 }, 1, secondScope, CancellationToken.None, out string? third));
        Assert.AreEqual("P2", third);
        Assert.AreEqual(2, writer.PatternCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-132")]
    public void PatternsOfTwoPagesWithTheirOwnTiles_AreTwoObjectsByDefault()
    {
        // By default a sub-list is known by its instance, and each page holds its own.
        DisplayListBuilder firstBuilder = new(s_pageSize);
        PaintId firstPaint = PatternOf(firstBuilder);
        DisplayList first = firstBuilder.Build();
        DisplayListBuilder secondBuilder = new(s_pageSize);
        PaintId secondPaint = PatternOf(secondBuilder);
        DisplayList second = secondBuilder.Build();

        using MemoryStream output = new();
        using CountingOutput counting = new(output);
        PdfObjectWriter objects = new(counting);
        using PdfStreamWriter streams = new(objects);
        PdfContentWriterSettings settings = new() { OneOperatorPerLine = true };
        TilingPatternWriter writer = new(objects, streams, settings, PdfStreamFilter.None);
        PdfMatrix matrix = new(1, 0, 0, -1, 0, 100);

        Assert.IsTrue(writer.TryUse(first, (PatternPaint)first.Resources[firstPaint], matrix, 1, new PdfResourceScope(), CancellationToken.None, out _));
        Assert.IsTrue(writer.TryUse(second, (PatternPaint)second.Resources[secondPaint], matrix, 1, new PdfResourceScope(), CancellationToken.None, out _));
        Assert.AreEqual(2, writer.PatternCount);
    }

    // Form XObjects and patterns --------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-130")]
    [Requirement("FR-PDF-135")]
    public void PatternInAFormXObject_IsRelativeToTheFormAndNamedInItsOwnResources()
    {
        // The logo is drawn twice, so it is one Form XObject; its pattern matrix maps to the form space, where the CTM starts as the
        // identity, whichever page matrix the form is drawn under. The page itself names no pattern.
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder logo = builder.BeginSubList();
        logo.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder, Matrix3x2.CreateTranslation(1, 2)));
        SubListId logoId = logo.EndSubList();
        builder.DrawList(logoId);
        builder.DrawList(logoId, Matrix3x2.CreateTranslation(50, 0));
        byte[] file = Export(builder.Build());

        List<(int Number, string Dictionary, string Data)> patterns = Patterns(file);
        Assert.HasCount(1, patterns);
        Assert.AreEqual("1 0 0 1 1 2", Matrix(patterns[0].Dictionary));
        List<(int Number, string Dictionary)> forms =
        [
            .. ExportedPdf.TopLevelStreams(file).Where(static s => s.Dictionary.Contains("/Subtype/Form", StringComparison.Ordinal)).Select(static s => (s.Number, s.Dictionary)),
        ];
        Assert.HasCount(1, forms);
        Assert.Contains("/Pattern<</P1 " + patterns[0].Number + " 0 R>>>>", forms[0].Dictionary);
        Assert.DoesNotContain("/Pattern", ExportedPdf.ObjectBody(file, 3));
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    [Requirement("FR-PDF-135")]
    public void PatternInATile_IsRelativeToTheOuterPatternAndNamedInItsResources()
    {
        // The tile of the outer pattern fills a square with an inner pattern; the inner matrix maps to the outer pattern space, in which the
        // CTM of the tile starts as the identity: it is the inner paint transform (scale 2).
        DisplayListBuilder builder = new(s_pageSize);
        PaintId inner = PatternOf(builder, Matrix3x2.CreateScale(2));
        DisplayListBuilder tile = builder.BeginSubList();
        tile.FillPath(builder.AddPath(Rect(0, 0, 8, 8)), inner);
        SubListId tileId = tile.EndSubList();
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(PatternPaint.FromSubList(tileId, s_tile)));
        byte[] file = Export(builder.Build());

        List<(int Number, string Dictionary, string Data)> patterns = Patterns(file);
        Assert.HasCount(2, patterns);

        // The outer pattern is numbered first (5), and the inner one while it is written (6).
        (int Number, string Dictionary, string Data) outer = patterns.Single(static p => p.Number == 5);
        (int Number, string Dictionary, string Data) innerPattern = patterns.Single(static p => p.Number == 6);
        Assert.AreEqual("1 0 0 -1 0 100", Matrix(outer.Dictionary));
        Assert.AreEqual("2 0 0 2 0 0", Matrix(innerPattern.Dictionary));
        Assert.AreEqual("q\n/GS1 gs\n/Pattern cs\n/P1 scn\n0 0 8 8 re\nf\nQ\n", outer.Data);
        Assert.Contains("/Pattern<</P1 6 0 R>>>>", outer.Dictionary);
        Assert.AreEqual(BlueSquare, innerPattern.Data);
    }

    [TestMethod]
    [Requirement("FR-DLS-036")]
    public void TileThatPaintsWithItself_Throws()
    {
        // Two sub-lists that one key function names alike: the tile of the outer pattern paints with a pattern of the same key.
        DisplayListBuilder builder = new(s_pageSize);
        PaintId inner = PatternOf(builder);
        DisplayListBuilder tile = builder.BeginSubList();
        tile.FillPath(builder.AddPath(Rect(0, 0, 8, 8)), inner);
        SubListId tileId = tile.EndSubList();
        PaintId outer = builder.AddPaint(PatternPaint.FromSubList(tileId, s_tile));
        DisplayList page = builder.Build();

        using MemoryStream output = new();
        using CountingOutput counting = new(output);
        PdfObjectWriter objects = new(counting);
        using PdfStreamWriter streams = new(objects);
        PdfContentWriterSettings settings = new() { OneOperatorPerLine = true };
        FormXObjectRegistry registry = new(objects, streams, settings, PdfStreamFilter.None, identify: static (_, _) => "same");
        TilingPatternWriter writer = new(objects, streams, settings, PdfStreamFilter.None, registry);
        registry.Patterns = writer;

        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => writer.TryUse(page, (PatternPaint)page.Resources[outer], PdfMatrix.Identity, 1, new PdfResourceScope(), CancellationToken.None, out _));
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void TilesThatNestTooDeep_Throw()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder);
        DisplayList page = builder.Build();

        using MemoryStream output = new();
        using CountingOutput counting = new(output);
        PdfObjectWriter objects = new(counting);
        using PdfStreamWriter streams = new(objects);
        TilingPatternWriter writer = new(objects, streams, new PdfContentWriterSettings(), PdfStreamFilter.None);

        _ = Assert.ThrowsExactly<ArgumentException>(
            () => writer.TryUse(page, (PatternPaint)page.Resources[paint], PdfMatrix.Identity, PdfPageEmitter.MaxSubListDepth + 1, new PdfResourceScope(), CancellationToken.None, out _));
    }

    // What a pattern fill leaves behind ------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void SolidColorAfterAPatternFill_IsNotLeftOutAsRedundant()
    {
        // The q and Q around the pattern restore the red that was in effect, so the second red fill writes no rg, and a blue one writes it.
        DisplayListBuilder builder = new(s_pageSize);
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        PaintId pattern = PatternOf(builder);
        PathId path = builder.AddPath(Rect(10, 10, 30, 20));
        builder.FillPath(path, red);
        builder.FillPath(path, pattern);
        builder.FillPath(path, red);
        byte[] file = Export(builder.Build());

        Assert.AreEqual(
            Flip + "1 0 0 rg\n" + FilledRect + "q\n/Pattern cs\n/P1 scn\n" + FilledRect + "Q\n" + FilledRect,
            ExportedPdf.ContentStreams(file).Single());
    }

    [TestMethod]
    [Requirement("SR-PDF-045")]
    public void StrokeWithAPattern_UsesTheStrokeColorSpaceInAnOwnScope()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.StrokePath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddStroke(new StrokeStyle(2)), PatternOf(builder));
        byte[] file = Export(builder.Build());

        Assert.AreEqual(Flip + "q\n2 w\n/Pattern CS\n/P1 SCN\n10 10 30 20 re\nS\nQ\n", ExportedPdf.ContentStreams(file).Single());
        Assert.HasCount(1, Patterns(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void EmptyPath_WritesNoPattern()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder));
        builder.FillPath(builder.AddPath(Rect(0, 0, 5, 5)), builder.AddPaint(new SolidPaint(s_red)));
        byte[] file = Export(builder.Build());
        Assert.HasCount(1, Patterns(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void PatternPaint_IsNotExpandedIntoClippedTiles()
    {
        // The writer declares the PatternPaint capability, so the planner leaves the paint alone: no clips, no DrawList of the tile.
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder));
        byte[] file = Export(builder.Build());

        string content = ExportedPdf.ContentStreams(file).Single();
        Assert.DoesNotContain(" W", content);
        Assert.DoesNotContain("W*", content);
        Assert.AreEqual(1, content.Split("scn", StringSplitOptions.None).Length - 1);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void ImageTile_WithoutAMaterializer_IsRefused()
    {
        DisplayListBuilder builder = new(s_pageSize);
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("tile"u8), ImageFormat.Png, new Size2I(10, 10), 72f, 72f));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(PatternPaint.FromImage(image, s_tile)));
        DisplayList page = builder.Build();

        NotSupportedException error = Assert.ThrowsExactly<NotSupportedException>(() => Export(page));
        Assert.Contains("materializer", error.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    [Requirement("FR-PDF-132")]
    public void ImageTile_IsOnePatternForEachMatrix_AndOneImage()
    {
        using var pictures = new PictureDeck();
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = ImagePattern(builder, pictures.Png(4, 4, static (x, y) => ((byte)(60 * x), (byte)(60 * y), 0, 255)), new RectangleF(1, 2, 8, 6));
        PathId path = builder.AddPath(Rect(10, 10, 30, 20));
        builder.FillPath(path, paint);
        builder.FillPath(path, paint);
        builder.PushTransform(Matrix3x2.CreateTranslation(50, 0));
        builder.FillPath(path, paint);
        builder.PopTransform();
        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null));

        List<(int Number, string Dictionary, string Data)> patterns = Patterns(file);
        Assert.HasCount(2, patterns);
        Assert.AreEqual("1 0 0 -1 0 100", Matrix(patterns[0].Dictionary));
        Assert.AreEqual("1 0 0 -1 50 100", Matrix(patterns[1].Dictionary));
        foreach ((_, string dictionary, string data) in patterns)
        {
            // The image has its first row at y = 1 of its unit square, and tile space has y down: the matrix flips it into (1, 2, 8, 6).
            Assert.Contains("/BBox[1 2 9 8]/XStep 8/YStep 6/", dictionary);
            Assert.AreEqual("q\n8 0 0 -6 1 8 cm\n/Im1 Do\nQ\n", data);
        }

        (int Number, string Dictionary, byte[] Data) image = Images(file).Single();
        Assert.Contains("/XObject<</Im1 " + image.Number + " 0 R>>", patterns[0].Dictionary);
        Assert.Contains("/XObject<</Im1 " + image.Number + " 0 R>>", patterns[1].Dictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    [DataRow(255, false)]
    [DataRow(128, true)]
    public void ImageTileWithAlpha_HasASoftMask_AndItsPageAGroup(int alpha, bool transparent)
    {
        using var pictures = new PictureDeck();
        byte[] file = ExportedPdf.Export([ImagePage(pictures.Png(4, 4, (x, y) => (200, 0, 0, (byte)alpha)))], pictures.Settings(null));

        Assert.AreEqual(transparent, Images(file).Any(static s => s.Dictionary.Contains("/SMask", StringComparison.Ordinal)));
        if (transparent)
        {
            Assert.Contains("/S/Transparency", ExportedPdf.ObjectBody(file, 3));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    [DataRow(1, 4)]
    [DataRow(2, 7)]
    public void ImageTile_InPdfA_HasNoInterpolation_AndNoSoftMaskInPart1(int part, int minor)
    {
        using var pictures = new PictureDeck();
        PdfDocumentWriterSettings settings = pictures.Settings(null) with
        {
            MinorVersion = minor,
            Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfAPart = part, PdfAConformance = "B" } },
        };
        byte[] file = ExportedPdf.Export([ImagePage(pictures.Png(4, 4, static (x, y) => (200, 0, 0, 128)))], settings);

        Assert.HasCount(1, Patterns(file));
        Assert.DoesNotContain("/Interpolate true", ExportedPdf.Latin1(file));
        Assert.AreEqual(part != 1, ExportedPdf.Latin1(file).Contains("/SMask", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-130")]
    [Requirement("FR-PDF-155")]
    public void VectorImageTile_IsAFormInThePattern()
    {
        using var pictures = new PictureDeck();
        DisplayListBuilder builder = new(s_pageSize);
        var image = ImageResource.CreateVector(BlobId.Compute([1]), ImageFormat.Svg, BlueTile(builder), new SizeF(4, 4));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), ImagePattern(builder, image, s_tile));
        byte[] file = ExportedPdf.Export([builder.Build()], pictures.Settings(null));

        // The picture of 4 x 4 fills the tile of 8 x 8.
        Assert.AreEqual("q\n2 0 0 2 0 0 cm\n/X1 Do\nQ\n", Patterns(file).Single().Data);
        Assert.IsEmpty(Images(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    public void ImageTileThatRoundsToNoWidth_IsARasterIsland()
    {
        using var pictures = new PictureDeck();
        byte[] file = ExportedPdf.Export([ImagePage(pictures.Png(4, 4, static (x, y) => (200, 0, 0, 255)), new RectangleF(0, 0, 0.00001f, 8))], pictures.Settings(null));

        Assert.IsEmpty(Patterns(file));
        Assert.IsNotEmpty(Images(file));
    }

    /// <summary>The page as a renderer that is not ours draws it, against the managed rasterizer, at the centres of the quarters of the tiles.</summary>
    [TestMethod]
    [Requirement("FR-PDF-130")]
    public void ImageTile_LooksLikeTheManagedRasterizer()
    {
        string? program = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(static directory => System.IO.Path.Combine(directory, OperatingSystem.IsWindows() ? "pdftoppm.exe" : "pdftoppm"))
            .FirstOrDefault(File.Exists);
        if (program is null)
        {
            Assert.Inconclusive("pdftoppm is not installed; a machine that has it runs this check.");
        }

        // Tiles of 40 x 20 from (5, 10), each with a red, green, blue and half transparent black quarter.
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(80, 40, static (x, y) => y < 20 ? (x < 40 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)255, (byte)0, (byte)255)) : x < 40 ? ((byte)0, (byte)0, (byte)255, (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)128));
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(0, 0, 200, 100)), builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 1))));
        builder.FillPath(builder.AddPath(Rect(5, 10, 160, 80)), ImagePattern(builder, image, new RectangleF(5, 10, 40, 20)));
        DisplayList page = builder.Build();

        string directory = Directory.CreateTempSubdirectory("powersharp-tile-").FullName;
        try
        {
            string path = System.IO.Path.Combine(directory, "tile.pdf");
            File.WriteAllBytes(path, ExportedPdf.Export([page], pictures.Settings(null)));
            using Process process = Process.Start(new ProcessStartInfo(program, ["-r", "72", "-singlefile", path, System.IO.Path.Combine(directory, "tile")]))!;
            process.WaitForExit();
            Assert.AreEqual(0, process.ExitCode);
            byte[] theirs = File.ReadAllBytes(System.IO.Path.Combine(directory, "tile.ppm"))[^(200 * 100 * 3)..];

            var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = pictures });
            using RasterIsland ours = backend.Render(IslandRequest.ForPage(page, new RectangleF(0, 0, 200, 100), 72), CancellationToken.None);
            for (int y = 15; y < 90; y += 10)
            {
                for (int x = 15; x < 165; x += 20)
                {
                    ReadOnlySpan<byte> expected = ours.Image.Pixels.Slice((y * ours.Image.Stride) + (4 * x), 3);
                    for (int channel = 0; channel < 3; channel++)
                    {
                        Assert.AreEqual(expected[channel], theirs[(((y * 200) + x) * 3) + channel], 2.0, $"({x}, {y}) channel {channel}");
                    }
                }
            }

            // Both start with the red quarter at the top left and hold the green one to its right.
            Assert.AreEqual("FF000000FF00", Convert.ToHexString(theirs.AsSpan(((15 * 200) + 15) * 3, 3)) + Convert.ToHexString(theirs.AsSpan(((15 * 200) + 35) * 3, 3)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-134")]
    [DataRow(0.00001f, 1f)]
    [DataRow(0.00001f, 1e6f)]
    public void TileThatRoundsToNoWidth_IsARasterIsland(float width, float scale)
    {
        // The second tile is ten points wide on the page, but its box would have no width in the file.
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder, Matrix3x2.CreateScale(scale, 1f), new RectangleF(0, 0, width, 8)));
        byte[] file = Export(builder.Build());

        Assert.IsEmpty(Patterns(file));
        Assert.IsNotEmpty(Images(file));
    }

    // Limits and output ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-043")]
    public void MatrixBeyondTheRealLimit_IsClampedAndCounted()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder);
        DisplayList page = builder.Build();

        using MemoryStream output = new();
        using CountingOutput counting = new(output);
        PdfObjectWriter objects = new(counting);
        using PdfStreamWriter streams = new(objects);
        PdfContentWriterSettings settings = new() { OneOperatorPerLine = true, MaxRealMagnitude = PdfContentWriterSettings.Pdf14MaxRealMagnitude };
        TilingPatternWriter writer = new(objects, streams, settings, PdfStreamFilter.None);

        Assert.IsTrue(writer.TryUse(page, (PatternPaint)page.Resources[paint], new PdfMatrix(1, 0, 0, -1, 40000, 100), 1, new PdfResourceScope(), CancellationToken.None, out _));
        counting.Flush();
        Assert.AreEqual(1, writer.TakeClampedValueCount());
        Assert.AreEqual(0, writer.TakeClampedValueCount());
        Assert.Contains("/Matrix[1 0 0 -1 32767 100]", System.Text.Encoding.Latin1.GetString(output.ToArray()));
    }

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void Export_IsDeterministic()
    {
        DisplayListBuilder builder = new(s_pageSize);
        PaintId paint = PatternOf(builder, Matrix3x2.CreateRotation(0.3f));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), paint);
        DisplayList page = builder.Build();
        CollectionAssert.AreEqual(ExportedPdf.Export([page], ExportedPdf.Packed), ExportedPdf.Export([page], ExportedPdf.Packed));
    }

    [TestMethod]
    [Requirement("FR-PDF-390")]
    public void PatternContent_IsCompressedLikePageContent()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), PatternOf(builder));
        byte[] file = ExportedPdf.Export([builder.Build()], ExportedPdf.CompressedClassic);

        List<(int Number, string Dictionary, string Data)> patterns = Patterns(file);
        Assert.HasCount(1, patterns);
        Assert.Contains("/Filter/FlateDecode", patterns[0].Dictionary);
        Assert.AreEqual("0 0 1 rg /GS1 gs 0 0 4 4 re f", patterns[0].Data.Replace("\n", " ", StringComparison.Ordinal).Trim());
    }
}
