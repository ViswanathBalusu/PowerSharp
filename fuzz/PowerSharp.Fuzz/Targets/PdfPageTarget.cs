// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The interpretation of a page (S31.07 to S31.09, S31.13 to S31.15; spec 31 FR-IMP-120 to FR-IMP-169, FR-IMP-220 to FR-IMP-266 and section 7): graphics state, color
/// spaces, functions, images, text, shadings, patterns, soft masks, groups, links, appearances, the display list, the editable shapes (S31.16) and the words, paragraphs and tables made of the text (S31.17, S31.18). The input is the objects of a PDF file from object 4 on: 4 is the content of the page, 5
/// its resources and 6 the list of its annotations. The input is also compiled as a PostScript calculator function, so that every input reaches it.
/// </summary>
internal sealed class PdfPageTarget : IFuzzTarget
{
    private const int MaxMarks = 200;
    private const double ListDpi = 36;

    private static readonly PdfImportLimits s_limits = new()
    {
        MaxStreamDecodedBytes = 64 * 1024,
        MaxTotalDecodedBytes = 1024 * 1024,
        MaxObjects = 1000,
        MaxObjectNesting = 16,
        MaxPageTreeNodes = 50,
        MaxOperatorsPerPage = 500,
        MaxGraphicsStateDepth = 16,
        MaxFormDepth = 4,
        MaxPatternDepth = 3,
        MaxImagePixels = 4096,
        MaxFunctionSamples = 4096,
        MaxType4Operations = 500,
        MaxGlyphsPerPage = 500,
        MaxType3Depth = 2,
        MaxPathStepsPerPage = 100_000,
    };

    private static readonly byte[] s_start =
        ("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 100] >> endobj\n"u8
        + "3 0 obj << /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources 5 0 R /Annots 6 0 R >> endobj\n"u8).ToArray();

    private static readonly byte[] s_end = "\ntrailer << /Root 1 0 R /Size 20 >>\n"u8.ToArray();

    public string Name => "pdf-page";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed("q 2 0 0 2 9 9 cm /C cs 0.5 0.5 scn 0 0 5 5 re W* n [1 2] 0 d 0 0 9 9 re B* Q", "/ColorSpace << /C [/DeviceN [/A /B] /DeviceRGB 7 0 R] >>")
            + Stream(7, "/FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1]", "{ 2 copy add 2 div dup 0.5 gt { sqrt } { neg abs } ifelse }"),
        Seed("/I cs 1 sc 0 0 9 9 re f 0.3 g 0 0 9 9 re f", "/ColorSpace << /I [/Indexed [/Lab << /WhitePoint [0.95 1 1.09] >>] 1 <000000FFFFFF>] /DefaultGray [/Separation /S /DeviceCMYK 7 0 R] >>")
            + Stream(7, "/FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1 0 1] /Size [2] /BitsPerSample 8", "abcdefgh"),
        Seed("20 0 0 10 5 5 cm /I Do 1 0 0 rg /M Do", "/XObject << /I 7 0 R /M 8 0 R >>")
            + Stream(7, "/Subtype /Image /Width 2 /Height 2 /BitsPerComponent 4 /ColorSpace /DeviceRGB /Decode [1 0 0 1 0 1] /SMask 9 0 R", "abcdef")
            + Stream(8, "/Subtype /Image /ImageMask true /Width 9 /Height 2", "abcd")
            + Stream(9, "/Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray /Matte [0 0 0]", "a"),
        Seed("/A sh /R sh /T sh /P sh", "/Shading << /A << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 9 9] /Extend [true true] /Function 7 0 R >> /R << /ShadingType 3 /ColorSpace /DeviceGray"
            + " /Coords [0 0 1 9 9 5] /Function << /FunctionType 3 /Domain [0 1] /Bounds [0.5] /Encode [0 1 1 0] /Functions [7 0 R 7 0 R] >> >> /T 8 0 R /P 9 0 R >>")
            + Encoding.ASCII.GetString("7 0 obj << /FunctionType 2 /Domain [0 1] /N 2 >> endobj\n"u8)
            + Stream(8, "/ShadingType 4 /ColorSpace /DeviceGray /BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 200 0 100 0 1]", "\0ab1\0cd2\0ef3\u0001gh4")
            + Stream(9, "/ShadingType 6 /ColorSpace /DeviceGray /BitsPerFlag 2 /BitsPerCoordinate 4 /BitsPerComponent 4 /Decode [0 200 0 100 0 1]", "abcdefghijklmnopqrstuvwxyzabcdefghij"),
        Seed("/Pattern cs /T scn 0 0 9 9 re f /G gs /F Do", "/Pattern << /T 7 0 R >> /ExtGState << /G << /ca 0.5 /BM /Screen /SMask << /S /Luminosity /G 8 0 R /BC [1] >> >> >> /XObject << /F 8 0 R >>")
            + Stream(7, "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 4 4] /XStep 4 /YStep 4 /Matrix [1 0 0 1 2 2]", "0 0 2 2 re f")
            + Stream(8, "/Subtype /Form /BBox [0 0 50 50] /Group << /S /Transparency /CS /DeviceGray /K true >>", "0.5 g 0 0 20 20 re f"),
        Seed("q Q", string.Empty, "[<< /Subtype /Link /Rect [0 0 9 9] /QuadPoints [0 9 9 9 0 0 9 0] /A << /S /URI /URI (https://a.example) /Next << /S /JavaScript >> >> >> << /Subtype /Stamp /F 4 /Rect [9 9 20 20]"
            + " /AP << /N 7 0 R >> >> << /Subtype /Link /Rect [0 0 9 9] /Dest [3 0 R /Fit] >>]")
            + Stream(7, "/Subtype /Form /BBox [0 0 5 5] /Matrix [0 1 -1 0 0 0]", "0 0 5 5 re f"),
        Seed("BT /F 9 Tf 1 Tc 80 Tz 2 Ts 12 TL 9 9 Td [(ab) -200 (c)] TJ T* /Span << /ActualText (x) >> BDC (a) Tj EMC 2 Tr 0 1 -1 0 40 9 Tm (b) ' 1 2 (c) \" /T 9 Tf 0 Tr (A) Tj 7 Tr (A) Tj ET", "/Font << /F << /Type /Font"
            + " /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding /FirstChar 97 /LastChar 99 /Widths [500 600 700] >> /T 7 0 R >>")
            + "7 0 obj << /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /FirstChar 65 /LastChar 65 /Widths [1] /Encoding << /Differences [65 /a] >> /CharProcs << /a 8 0 R >> >> endobj\n"
            + Stream(8, string.Empty, "1 0 0 0 1 1 d1 0 0 1 1 re f"),
        Seed("1 1 0 rg 10 50 80 20 re f 0 g 10 30 m 90 30 l 10 50 m 90 50 l 10 70 m 90 70 l 10 30 m 10 70 l 50 30 m 50 70 l 90 30 m 90 70 l S BT /F 9 Tf 12 57 Td (ab) Tj 40 0 Td (c) Tj -40 -20 Td (b) Tj"
            + " 40 0 Td (a) Tj 60 0 Td (- a b) Tj 0 -10 Td (c a) Tj ET", "/Font << /F << /Type /Font /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding /FirstChar 97 /LastChar 99 /Widths [500 600 700] >> >>"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        .. PostScriptCalculator.OperatorNames, "4 0 obj << >> stream\n", "\nendstream endobj\n", "5 0 obj << ", " >> endobj\n", "/XObject << /X 7 0 R >>", "/ColorSpace << /C ", "[/Separation /S /DeviceRGB 7 0 R]",
        "[/Indexed /DeviceRGB 1 7 0 R]", "[/ICCBased 7 0 R]", "/DefaultRGB", "/Pattern << /P 7 0 R >>", "/Shading << /S 7 0 R >>", "/ExtGState << /G << ", "/SMask", "/Group << /S /Transparency >>",
        "/Matrix [1 0 0 1 0 0]", "/BBox [0 0 9 9]", "/Function 7 0 R", "/FunctionType 0", "/FunctionType 3", "/FunctionType 4", "/Domain [0 1]", "/Range [0 1]", "/Decode [0 1]", "/BitsPerComponent 16",
        "/BitsPerCoordinate 32", "/ShadingType 7", "/VerticesPerRow 2", "/XStep 1", "/PaintType 2", "/ImageMask true", "/Mask [0 1]", "/Width 1", "/Height 1", "/AP << /N 7 0 R >>", "/QuadPoints", "7 0 R", "8 0 R",
        "/Font << /F 7 0 R >>", "/Subtype /Type3", "BT /F 9 Tf ", "(a) Tj", " Tm", " Tr", " Tz", "ET", "/P scn", "/S sh", "/X Do", "/G gs", "q", "Q", "-1", "1e300", "0.5", "null", "true",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name) };
        var digest = new StringBuilder();
        string kinds;
        int marks = 0;
        try
        {
            Compile(input, guard, digest);
            byte[] file = [.. s_start, .. input, .. s_end];
            using var presentation = Presentation.Create();
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            using var document = new PdfDocument(DocumentOpener.Open(file, null, scope.Diagnostics, guard, s_limits));
            var interpreter = new ContentInterpreter(document);
            var images = new ImageStore(document, interpreter.Spaces, presentation.Blobs);
            var seen = new SortedSet<string>(StringComparer.Ordinal);
            foreach (PdfPage page in document.Pages.Pages.Take(2))
            {
                PageContent content = interpreter.Interpret(page, PdfAnnotationPolicy.AllAppearances);
                _ = digest.Append(content.OperatorCount).Append(content.IsTruncated);
                Visit(content.Marks, images, seen, digest, ref marks);
                Graphics.DisplayList list = new DisplayListAdapter(images, guard).Convert(content.Marks, new PdfMatrix(1, 0, 0, -1, 0, 100), new SizeF(200, 100), ListDpi);
                _ = digest.Append(list.CommandCount).Append(list.ContentHash).Append(PagePictureStrategy.CreateAltText(content, 1));
                AddShapes(content, presentation, slide, images, guard, digest);
                IReadOnlyList<PdfLink> links = new LinkAnnotations(document, new Actions(document.Store)).Read(page);
                IReadOnlyList<PlacedLink> placed = LinkPlacement.Place(links, TextNormalization.Normalize(content.Marks, guard).Select(static text => text.Mark));
                _ = digest.Append(placed.Count(static link => link.IsShape));
                AddText(content, slide, guard, digest);
                foreach (PdfLink link in links)
                {
                    _ = seen.Add("link");
                    _ = digest.Append(link.Kind).Append(link.Address).Append(link.PageIndex).Append(link.Areas.Length);
                }
            }

            PdfImportResult imported = new PdfImportRun(
                presentation,
                new PdfImportOptions
                {
                    Limits = s_limits,
                    MaxShapesPerSlide = 20,
                    Fit = PageFit.Cover,
                    Annotations = PdfAnnotationPolicy.AllAppearances,
                    Picture = new PagePictureOptions((int)ListDpi, MaxPixels: 10_000),
                    Rasterizer = static blobs => new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) }),
                },
                scope).Import(file);
            foreach (ImportedUnitReport unit in imported.Report.Units)
            {
                Require(unit.Shapes + unit.TextBoxes + unit.Tables + unit.Pictures <= 20 || unit.ModeUsed != "editable", "A slide has too many shapes.");
                _ = digest.Append(unit.ModeUsed).Append(unit.Shapes).Append(unit.Pictures);
            }

            kinds = seen.Count == 0 ? "empty" : string.Join('-', seen);
        }
        catch (PowerSharpException exception)
        {
            return new FuzzRunResult(marks, "rejected-" + exception.Code, exception.Message);
        }

        foreach (KeyValuePair<string, int> count in guard.Aggregator.Counts)
        {
            _ = digest.Append(count.Key).Append(':').Append(count.Value);
        }

        return new FuzzRunResult(marks, $"{TextInput.Ok}-{kinds}", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(digest.ToString()))));
    }

    // With a rasterizer and without one, as each has its own ways to show what shapes cannot.
    private static void AddShapes(PageContent content, Presentation presentation, Slide slide, ImageStore images, LimitGuard guard, StringBuilder digest)
    {
        foreach (bool hasRasterizer in (ReadOnlySpan<bool>)[false, true])
        {
            ManagedRasterBackend? rasterizer = hasRasterizer ? new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = presentation.Blobs }) }) : null;
            var raster = new RasterApproximation(rasterizer, images, guard, new PagePictureOptions((int)ListDpi, MaxPixels: 10_000));
            EditablePlan plan = new EditableStrategy(images, presentation.Images, raster, s_limits, guard).Plan(
                content.Marks, new PagePlacement(new PdfMatrix(1, 0, 0, -1, 0, 100), new PdfRectangle(0, 0, 200, 100), new SizeF(200, 100)));
            int before = slide.Shapes.Shapes.Count;
            EditableCounts counts = plan.AddTo(slide.Shapes.Shapes, MaxMarks);
            Require(counts.Shapes <= Math.Min(plan.Count, MaxMarks) && slide.Shapes.Shapes.Count - before == counts.Shapes, "The number of shapes is wrong.");
            foreach (Shape shape in slide.Shapes.Shapes.Skip(before))
            {
                _ = digest.Append(shape.Name).Append(shape.DeclaredTransform);
            }
        }
    }

    // The text of a page is the same with tables and without them, and every shape can be written.
    private static void AddText(PageContent content, Slide slide, LimitGuard guard, StringBuilder digest)
    {
        List<PageMark> marks = [];
        Flatten(content.Marks, marks);
        string[] texts = new string[2];
        for (int i = 0; i < texts.Length; i++)
        {
            TextPlan plan = new TextConverter(new TextConversionOptions { DetectTables = i == 1, DetectBullets = false, Limits = s_limits }, guard).Plan(marks, new PdfMatrix(1, 0, 0, -1, 0, 100));
            Require(plan.Consumed.All(marks.Contains) && plan.Items.All(item => item.Order >= 0 && item.Order < marks.Count), "The text has a mark that the page does not have.");

            // Soft hyphens go away where lines are joined.
            texts[i] = new string([.. string.Concat(plan.Items.Select(static item => item.Text)).Where(static c => c is not ('\t' or '\n' or ' ' or '\u00AD')).Order()]);
            foreach (TextItem item in plan.Items.Take(MaxMarks))
            {
                Shape shape = item.AddTo(slide.Shapes.Shapes);
                _ = digest.Append(shape.Name).Append(shape.DeclaredTransform).Append(item.Text).Append(item.Order);
            }
        }

        Require(texts[0] == texts[1], "The tables of a page lose text.");
    }

    private static void Flatten(IReadOnlyList<PageMark> marks, List<PageMark> flat)
    {
        foreach (PageMark mark in marks)
        {
            if (mark is GroupMark group)
            {
                Flatten(group.Marks, flat);
            }
            else
            {
                flat.Add(mark);
            }
        }
    }

    private static void Compile(ReadOnlySpan<byte> input, LimitGuard guard, StringBuilder digest)
    {
        if (PostScriptCalculator.Compile(input, [0, 1, 0, 1], [0, 1], guard, s_limits) is { } function)
        {
            double[] output = [0];
            function.Evaluate([0.25, 0.75], output);
            Require(output[0] is >= 0 and <= 1, "The result of a function is outside of its range.");
            _ = digest.Append(output[0].ToString("R", CultureInfo.InvariantCulture)).Append('|');
        }
    }

    private static void Visit(IReadOnlyList<PageMark> list, ImageStore images, SortedSet<string> seen, StringBuilder digest, ref int marks)
    {
        foreach (PageMark mark in list)
        {
            if (++marks > MaxMarks)
            {
                return;
            }

            _ = digest.Append(mark.GetType().Name).Append(mark.Alpha.ToString("R", CultureInfo.InvariantCulture)).Append(mark.BlendMode);
            if (mark.SoftMask is { } mask)
            {
                Require(mask.Content is not null, "The soft mask of a mark was not read.");
                _ = seen.Add("mask");
                Visit(mask.Content.Content.Marks, images, seen, digest, ref marks);
            }

            switch (mark)
            {
                case PathMark path:
                    _ = seen.Add("path");
                    _ = digest.Append(path.Path.Points.Length);
                    VisitPaint(path.Fill, images, seen, digest, ref marks);
                    VisitPaint(path.Stroke?.Paint, images, seen, digest, ref marks);
                    break;

                case ImageMark image:
                    StoredImage? stored = images.Store(image);
                    _ = seen.Add(stored?.IsPlaceholder == true ? "placeholder" : "image");
                    _ = digest.Append(stored?.Blob).Append(stored?.Width).Append('x').Append(stored?.Height);
                    break;

                case TextMark text:
                    Require(!text.Glyphs.IsEmpty, "A text mark is empty.");
                    _ = seen.Add(text.Glyphs.Any(static glyph => glyph.Drawing is not null) ? "drawnText" : "text");
                    foreach (TextGlyph glyph in text.Glyphs)
                    {
                        _ = digest.Append(glyph.GlyphId).Append(glyph.Text).Append(glyph.Origin).Append(glyph.Advance);
                    }

                    VisitPaint(text.Fill, images, seen, digest, ref marks);
                    VisitPaint(text.Stroke?.Paint, images, seen, digest, ref marks);
                    break;

                case ShadingMark:
                    _ = seen.Add("shading");
                    break;

                case GroupMark group:
                    Require(group.Marks.Count != 0, "A group is empty.");
                    _ = seen.Add("group");
                    Visit(group.Marks, images, seen, digest, ref marks);
                    break;
            }
        }
    }

    private static void VisitPaint(PdfPaint? paint, ImageStore images, SortedSet<string> seen, StringBuilder digest, ref int marks)
    {
        if (paint is null)
        {
            return;
        }

        Require(!paint.IsNone && paint.Pattern?.IsRead != false, "A mark has a paint that paints nothing, or a pattern that was not read.");
        _ = digest.Append(paint.Color);
        if (paint.Pattern?.Tiling is { } tiling)
        {
            Require(tiling.XStep > 0 && tiling.YStep > 0, "The cells of a pattern do not move on.");
            _ = seen.Add("tiling");
            Visit(tiling.Cell.Marks, images, seen, digest, ref marks);
        }
    }

    private static string Stream(int number, string entries, string data)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj << {entries} /Length {data.Length} >> stream\n{data}\nendstream endobj\n");
    }

    private static SeedText Seed(string content, string resources, string annotations = "[]")
    {
        return new SeedText(Stream(4, string.Empty, content) + $"5 0 obj << {resources} >> endobj\n6 0 obj {annotations} endobj\n");
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    // The text of a seed, one character for each byte.
    private readonly record struct SeedText(string Text)
    {
        public static SeedText operator +(SeedText seed, string more)
        {
            return new SeedText(seed.Text + more);
        }

        public static implicit operator ReadOnlyMemory<byte>(SeedText seed)
        {
            return Encoding.Latin1.GetBytes(seed.Text);
        }
    }
}
