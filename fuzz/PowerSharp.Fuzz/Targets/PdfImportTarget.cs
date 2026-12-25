// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The import of a PDF file with every combination of its options that is supported (S31.14 to S31.22; spec 31 section 3.4), which <see cref="PdfPageTarget"/> leaves at their defaults. The first four bytes of the
/// input choose the options, and the rest is the objects of a file from object 4 on: 4 is the content of the page, 5 its resources, 6 its annotations, 7 the outline, 8 the structure tree and 9 the
/// information of the document.
/// </summary>
/// <remarks>
/// A run fails when an import that is refused leaves something in the presentation, when the report does not count the slides, or when the presentation cannot be saved afterwards.
/// </remarks>
internal sealed class PdfImportTarget : IFuzzTarget
{
    private const int OptionBytes = 4;
    private const int MaxShapes = 20;

    // Where the choices of each option begin in the 32 bits of the four bytes. An option of several values takes the remainder of its bits.
    private const int ModeBits = 0;
    private const int TextModeBits = 2;
    private const int GroupingBits = 4;
    private const int InvisibleBits = 6;
    private const int AnnotationBits = 8;
    private const int FitBits = 10;
    private const int BoxBits = 12;
    private const int FlagBits = 16;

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

    private static readonly CreateOptions s_create = new() { TimeProvider = new FixedTime(), IdSeed = new Guid(28, 31, 23, 2, 0, 0, 0, 0, 0, 0, 1) };

    private static readonly byte[] s_start =
        ("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R /Outlines 7 0 R /StructTreeRoot 8 0 R /MarkInfo << /Marked true >> /Lang (en) >> endobj\n"u8
        + "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 100] /CropBox [5 5 195 95] /TrimBox [10 10 190 90] >> endobj\n"u8
        + "3 0 obj << /Type /Page /Parent 2 0 R /StructParents 0 /Contents 4 0 R /Resources 5 0 R /Annots 6 0 R >> endobj\n"u8).ToArray();

    private static readonly byte[] s_end = "\ntrailer << /Root 1 0 R /Info 9 0 R /Size 20 >>\n"u8.ToArray();

    /// <summary>What a bit of the last two bytes switches on.</summary>
    [Flags]
    internal enum Switches
    {
        Rasterizer = 1,
        UseStructureTree = 2,
        SemanticPlaceholders = 4,
        DetectTables = 8,
        DetectUnruledTables = 16,
        DetectBullets = 32,
        MergePaths = 64,
        GroupFormXObjects = 128,
        NotesToComments = 256,
        OutlinesToSections = 512,
        ImportDocumentInfo = 1024,
        RecordProvenance = 2048,
        DetectBackground = 4096,
        ResizeSlides = 8192,
        JpegPictures = 16384,
    }

    /// <inheritdoc />
    public string Name => "pdf-import";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // A tagged page with a heading, a list and a table without rules, its outline and its information.
        Input(PdfImportMode.Editable, Switches.Rasterizer | Switches.UseStructureTree | Switches.SemanticPlaceholders | Switches.DetectTables | Switches.DetectUnruledTables | Switches.DetectBullets
            | Switches.OutlinesToSections | Switches.ImportDocumentInfo | Switches.RecordProvenance | Switches.ResizeSlides,
            Content("/H1 << /MCID 0 >> BDC BT /F 12 Tf 20 75 Td (Title) Tj ET EMC /LBody << /MCID 1 >> BDC BT /F 6 Tf 20 60 Td (- one) Tj 0 -8 Td (- two) Tj ET EMC BT /F 6 Tf 20 40 Td (a) Tj 60 0 Td (1) Tj -60 -8 Td (b) Tj 60 0 Td (2) Tj"
                + " -60 -8 Td (c) Tj 60 0 Td (3) Tj ET", Font)
            + "7 0 obj << /Type /Outlines /First 10 0 R /Last 10 0 R /Count 1 >> endobj\n10 0 obj << /Title (Part one) /Parent 7 0 R /Dest [3 0 R /Fit] >> endobj\n"
            + "8 0 obj << /Type /StructTreeRoot /K [11 0 R 12 0 R] /ParentTree << /Nums [0 [11 0 R 12 0 R]] >> /RoleMap << /Head /H1 >> >> endobj\n"
            + "11 0 obj << /S /H1 /P 8 0 R /Pg 3 0 R /K 0 >> endobj\n12 0 obj << /S /L /P 8 0 R /Pg 3 0 R /K << /S /LI /K << /S /LBody /K 1 /Pg 3 0 R >> >> >> endobj\n"
            + "9 0 obj << /Title (Deck) /Author <FEFF00C4> /CreationDate (D:20260101000000Z) /Keywords (a, b) >> endobj\n"),

        // A form, a ruled table, invisible text, a sticky note and a stamp.
        Input(PdfImportMode.Editable, Switches.DetectTables | Switches.MergePaths | Switches.GroupFormXObjects | Switches.NotesToComments | Switches.DetectBackground | Switches.ResizeSlides,
            Content("0.9 1 0.9 rg 0 0 200 100 re f /X Do 0 G 20 20 m 100 20 l 20 40 m 100 40 l 20 60 m 100 60 l 20 20 m 20 60 l 60 20 m 60 60 l 100 20 m 100 60 l S BT 0 g /F 6 Tf 25 45 Td (a) Tj 40 0 Td (b) Tj -40 -20 Td (c) Tj 3 Tr 40 0 Td (d) Tj ET",
                Font + " /XObject << /X 13 0 R >>", "[<< /Subtype /Text /Rect [150 50 170 70] /Contents (Look here) /T (A) /M (D:20260101) >> << /Subtype /Stamp /F 4 /Rect [120 20 180 40] /AP << /N 13 0 R >> >>]")
            + Stream(13, "/Subtype /Form /BBox [0 0 50 50]", "1 0 0 rg 0 0 20 20 re f 0 0 1 rg 30 0 20 20 re f")),

        // The picture modes, with text over the picture in the second one, and an inline picture beside text.
        Input(PdfImportMode.Picture, Switches.Rasterizer | Switches.JpegPictures, Content("1 0 0 rg 20 20 90 50 re f", string.Empty)),
        Input(PdfImportMode.PictureWithText, Switches.Rasterizer | Switches.ImportDocumentInfo, Content("0 1 0 rg 20 20 90 50 re f BT 0 g /F 9 Tf 30 40 Td (over) Tj ET", Font)),
        Input(PdfImportMode.Editable, Switches.Rasterizer | Switches.MergePaths, Content("q 40 0 0 40 20 20 cm BI /W 2 /H 2 /BPC 8 /CS /G ID abcd EI Q BT /F 9 Tf 30 40 Td (beside) Tj ET", Font)),
    ];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "4 0 obj << >> stream\n", "\nendstream endobj\n", "5 0 obj << ", "6 0 obj [", "7 0 obj << /First 10 0 R >> endobj\n", "8 0 obj << /K ", "9 0 obj << /Title (a) >> endobj\n", " >> endobj\n", "/S /H1", "/S /P", "/S /L", "/S /Table",
        "/S /TR", "/S /TD", "/S /Figure /Alt (a)", "/MCID 0", "/K 0", "/K [", "/Pg 3 0 R", "/ParentTree << /Nums [0 [", "/RoleMap <<", "/Next 10 0 R", "/Dest [3 0 R /Fit]", "/Subtype /Text", "/Subtype /FreeText", "/Subtype /Link",
        "/Contents (a)", "/Rect [0 0 9 9]", "/P << /MCID 0 >> BDC ", " EMC ", "/Artifact BMC ", "BT /F 9 Tf ", "(a) Tj", "(- a) Tj", " Td", " Tr", "ET", " re f", " m ", " l S", "/X Do", "BI /W 1 /H 1 /BPC 8 /CS /G ID a EI", "q", "Q",
        "\u0000", "\u0001", "\u00FF", "7 0 R", "8 0 R", "10 0 R", "null", "-1",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        uint choices = 0;
        for (int i = 0; i < Math.Min(input.Length, OptionBytes); i++)
        {
            choices |= (uint)input[i] << (8 * i);
        }

        byte[] file = [.. s_start, .. input[Math.Min(input.Length, OptionBytes)..], .. s_end];
        PdfImportOptions options = Options(choices);
        using var presentation = Presentation.Create(s_create);
        PdfImportResult imported;
        try
        {
            imported = new PdfImportRun(presentation, options, scope).Import(file);
        }
        catch (PowerSharpException exception)
        {
            Require(presentation.Slides.Count == 0 && presentation.Sections.Count == 0, "A refused import left slides or sections.");
            return new FuzzRunResult(0, "rejected-" + exception.Code, exception.Message);
        }

        Require(imported.Slides.Count == presentation.Slides.Count && imported.Report.Units.Count == imported.Slides.Count, "The report does not count the slides.");
        var modes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ImportedUnitReport unit in imported.Report.Units)
        {
            Require(unit.Shapes + unit.TextBoxes + unit.Tables + unit.Pictures <= MaxShapes || unit.ModeUsed != "editable", "A slide has too many shapes.");
            _ = modes.Add(unit.ModeUsed + (unit.Tables > 0 ? "-table" : string.Empty) + (unit.TextBoxes > 0 ? "-text" : string.Empty));
        }

        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        string outcome = $"{TextInput.Ok}-{string.Join('-', modes)}{(presentation.Sections.Count > 0 ? "-sections" : string.Empty)}";
        return new FuzzRunResult(imported.Slides.Count, outcome, Convert.ToHexString(SHA256.HashData(saved.ToArray())));
    }

    /// <summary>Creates an input.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="switches">What is switched on; the options of several values keep their first one.</param>
    /// <param name="objects">The objects from 4 on.</param>
    /// <returns>The bytes.</returns>
    internal static ReadOnlyMemory<byte> Input(PdfImportMode mode, Switches switches, string objects)
    {
        uint choices = ((uint)mode << ModeBits) | ((uint)switches << FlagBits);
        return (byte[])[(byte)choices, (byte)(choices >> 8), (byte)(choices >> 16), (byte)(choices >> 24), .. Encoding.Latin1.GetBytes(objects)];
    }

    /// <summary>Gets the options that four bytes stand for; every value is one that the options accept.</summary>
    internal static PdfImportOptions Options(uint choices)
    {
        var on = (Switches)(choices >> FlagBits);
        bool Has(Switches option)
        {
            return (on & option) != 0;
        }

        // The public methods refuse Auto before the import begins, because it is not supported yet.
        PdfImportMode mode = Pick<PdfImportMode>(choices, ModeBits, 2);
        mode = mode == PdfImportMode.Auto ? PdfImportMode.Editable : mode;
        return new PdfImportOptions
        {
            Mode = mode,
            TextMode = Pick<PdfTextMode>(choices, TextModeBits, 2),
            TextGrouping = Pick<TextGrouping>(choices, GroupingBits, 2),
            InvisibleText = Pick<InvisibleTextPolicy>(choices, InvisibleBits, 2),
            Annotations = Pick<PdfAnnotationPolicy>(choices, AnnotationBits, 2),
            Fit = Pick<PageFit>(choices, FitBits, 2),
            PageBox = Pick<PdfPageBox>(choices, BoxBits, 4),
            UseStructureTree = Has(Switches.UseStructureTree),
            SemanticPlaceholders = Has(Switches.SemanticPlaceholders),
            DetectTables = Has(Switches.DetectTables),
            DetectUnruledTables = Has(Switches.DetectUnruledTables),
            DetectBullets = Has(Switches.DetectBullets),
            MergePaths = Has(Switches.MergePaths),
            GroupFormXObjects = Has(Switches.GroupFormXObjects),
            NotesToComments = Has(Switches.NotesToComments),
            OutlinesToSections = Has(Switches.OutlinesToSections),
            ImportDocumentInfo = Has(Switches.ImportDocumentInfo),
            RecordProvenance = Has(Switches.RecordProvenance),
            DetectBackground = Has(Switches.DetectBackground),
            ResizeSlides = Has(Switches.ResizeSlides),
            Picture = new PagePictureOptions(36, Has(Switches.JpegPictures) ? PagePictureFormat.Jpeg : PagePictureFormat.Png, MaxPixels: 10_000),
            MaxShapesPerSlide = MaxShapes,
            Limits = s_limits,

            // The picture modes need one; the public methods refuse them without it.
            Rasterizer = Has(Switches.Rasterizer) || mode is PdfImportMode.Picture or PdfImportMode.PictureWithText
                ? static blobs => new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) })
                : null,
        };
    }

    private const string Font = "/Font << /F << /Type /Font /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding >> >>";

    private static T Pick<T>(uint choices, int shift, int bits)
        where T : struct, Enum
    {
        T[] values = Enum.GetValues<T>();
        return values[(int)((choices >> shift) & ((1u << bits) - 1)) % values.Length];
    }

    private static string Content(string content, string resources, string annotations = "[]")
    {
        return Stream(4, string.Empty, content) + $"5 0 obj << {resources} >> endobj\n6 0 obj {annotations} endobj\n";
    }

    private static string Stream(int number, string entries, string data)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj << {entries} /Length {data.Length} >> stream\n{data}\nendstream endobj\n");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
