// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// A damaged font program, CMap or function in a page whose other content is sound (T31.23.03, spec 31 TR-IMP-010, FR-IMP-506). The first byte of an input says what the rest is: a Type 1, CFF or
/// TrueType program, a ToUnicode CMap, the CMap of a composite font, a CFF program with CIDs, or a type 4 function.
/// </summary>
/// <remarks>
/// The page draws a rectangle and text in a sound font, then text in the damaged font and a rectangle in the color of the function, then again a rectangle and sound text. A run fails when the sound content is
/// not exactly what it is in a page without the damage: a failure stays with the font or function that has it.
/// </remarks>
internal sealed class PdfFontIsolationTarget : IFuzzTarget
{
    private const string Content = "1 0 0 rg 0 0 5 5 re f BT /H 9 Tf 9 9 Td (abc) Tj ET BT /F 9 Tf 9 40 Td (AB) Tj <0041004200010002> Tj ET /C cs 0.5 scn 20 20 7 7 re f 0 0 1 rg 50 50 5 5 re f BT /H 9 Tf 90 9 Td (cba) Tj ET";
    private const string Descriptor = "10 0 obj << /Type /FontDescriptor /FontName /A /Flags 4 /FontBBox [0 0 1000 1000] /Ascent 800 /Descent -200 /CapHeight 700 /ItalicAngle 0 /StemV 80 ";
    private const string Simple = " /BaseFont /A /FirstChar 65 /LastChar 66 /Widths [500 600] /FontDescriptor 10 0 R ";

    private static readonly PdfImportLimits s_limits = new()
    {
        MaxStreamDecodedBytes = 64 * 1024,
        MaxTotalDecodedBytes = 1024 * 1024,
        MaxObjects = 1000,
        MaxObjectNesting = 16,
        MaxCMapRanges = 512,
        MaxType4Operations = 500,
    };

    // What the stream 7 is, the font F and the objects that lead to the stream.
    private static readonly (string Name, string Entries, string Font)[] s_kinds =
    [
        ("type1", string.Empty, "/Subtype /Type1" + Simple + ">> endobj " + Descriptor + "/FontFile 7 0 R"),
        ("cff", "/Subtype /Type1C", "/Subtype /Type1" + Simple + ">> endobj " + Descriptor + "/FontFile3 7 0 R"),
        ("truetype", string.Empty, "/Subtype /TrueType" + Simple + ">> endobj " + Descriptor + "/FontFile2 7 0 R"),
        ("tounicode", string.Empty, "/Subtype /TrueType /Encoding /WinAnsiEncoding /ToUnicode 7 0 R" + Simple + ">> endobj " + Descriptor),
        ("cmap", "/Type /CMap /CMapName /A", "/Subtype /Type0 /BaseFont /A /Encoding 7 0 R /DescendantFonts [11 0 R] >> endobj 11 0 obj << /Type /Font /Subtype /CIDFontType2 /CIDSystemInfo"
            + " << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /BaseFont /A /FontDescriptor 10 0 R >> endobj " + Descriptor),
        ("cid-cff", "/Subtype /CIDFontType0C", "/Subtype /Type0 /BaseFont /A /Encoding /Identity-H /DescendantFonts [11 0 R] >> endobj 11 0 obj << /Type /Font /Subtype /CIDFontType0 /CIDSystemInfo"
            + " << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /BaseFont /A /FontDescriptor 10 0 R >> endobj " + Descriptor + "/FontFile3 7 0 R"),
        ("function", "/FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1]", "/Subtype /TrueType" + Simple + ">> endobj " + Descriptor),
    ];

    // The page with a function that is right.
    private static readonly Lazy<(string Marks, string[] Codes)> s_sound = new(static () =>
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        (string sound, _, string[] codes) = Read(s_kinds.Length - 1, "{ dup dup }"u8, scope, "pdf-font-isolation");
        return (sound, codes);
    });

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "pdf-font-isolation";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\0", "\u0001", "\u0002", "\u0003", "\u0004", "\u0005", "\u0006", "eexec", "/CharStrings", "/Subrs", "\u0001\0\u0004\u0004", "glyf", "loca", "hmtx", "begincodespacerange", "endcodespacerange",
        "begincidrange", "beginbfchar", "endbfchar", "usecmap", "<0041>", "{", "}", "exch", "roll", "ifelse", "\nendstream endobj\n", "0 0 0 0",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        int kind = input.IsEmpty ? 0 : input[0] % s_kinds.Length;
        ReadOnlySpan<byte> data = input.IsEmpty ? default : input[1..];
        if (kind == 0 && PdfType1Target.TryEncrypt(data, out byte[]? font))
        {
            data = font;
        }

        (string sound, string damaged, string[] codes) = Read(kind, data, scope, Name);
        if (sound != s_sound.Value.Marks)
        {
            throw new InvalidOperationException("A " + s_kinds[kind].Name + " changes the other content of the page: " + sound);
        }

        // The diagnostics tell the paths of the readers apart, so inputs that reach another one stay in the corpus.
        string parts = (damaged.Contains(" #", StringComparison.Ordinal) ? "-glyphs" : string.Empty) + (damaged.Contains('T', StringComparison.Ordinal) ? "-text" : string.Empty) + (damaged.Contains('P', StringComparison.Ordinal) ? "-path" : string.Empty);
        return new FuzzRunResult(1, string.Join('-', (string[])[TextInput.Ok, s_kinds[kind].Name + parts, .. codes.Except(s_sound.Value.Codes)]), damaged);
    }

    private static (string Sound, string Damaged, string[] Codes) Read(int kind, ReadOnlySpan<byte> data, OperationScope scope, string name)
    {
        (_, string entries, string font) = s_kinds[kind];
        string function = kind == s_kinds.Length - 1 ? "7 0 R" : "<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 0 1] /N 1 >>";
        string start = "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 100] >> endobj\n"
            + "3 0 obj << /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /Font << /H 8 0 R /F 9 0 R >> /ColorSpace << /C [/Separation /S /DeviceRGB " + function + "] >> >> >> endobj\n"
            + "8 0 obj << /Type /Font /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding /FirstChar 97 /LastChar 99 /Widths [500 600 700] >> endobj\n"
            + "9 0 obj << /Type /Font " + font + " >> endobj\n"
            + string.Create(CultureInfo.InvariantCulture, $"4 0 obj << /Length {Content.Length} >> stream\n{Content}\nendstream endobj\n7 0 obj << {entries} /Length {data.Length} >> stream\n");
        byte[] head = Encoding.Latin1.GetBytes(start);

        // The table of the objects, so that an object inside the data is not taken for one of the file.
        var end = new StringBuilder("\nendstream endobj\n");
        int table = head.Length + data.Length + end.Length;
        _ = end.Append("xref\n0 12\n");
        for (int number = 0; number < 12; number++)
        {
            int at = number == 0 ? -1 : FindObject(start, number);
            _ = at < 0
                ? end.Append(CultureInfo.InvariantCulture, $"{0:D10} 65535 f \n")
                : end.Append(CultureInfo.InvariantCulture, $"{at:D10} 00000 n \n");
        }

        _ = end.Append(CultureInfo.InvariantCulture, $"trailer << /Root 1 0 R /Size 12 >>\nstartxref\n{table}\n%%EOF\n");
        byte[] file = [.. head, .. data, .. Encoding.Latin1.GetBytes(end.ToString())];

        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, name) };
        using var document = new PdfDocument(DocumentOpener.Open(file, null, scope.Diagnostics, guard, s_limits));
        IReadOnlyList<PageMark> marks = new ContentInterpreter(document).Interpret(document.Pages.Pages[0], PdfAnnotationPolicy.AllAppearances).Marks;
        string[] texts = [.. marks.Select(Describe)];
        return texts.Length < 4
            ? throw new InvalidOperationException("A " + s_kinds[kind].Name + " removes content of the page: " + string.Concat(texts))
            : (string.Concat(texts[..2]) + "..." + string.Concat(texts[^2..]), string.Concat(texts[2..^2]), [.. guard.Aggregator.Counts.Select(static count => count.Key).Order(StringComparer.Ordinal)]);
    }

    private static int FindObject(string text, int number)
    {
        string start = string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj ");
        int at = text.IndexOf("\n" + start, StringComparison.Ordinal);
        return at >= 0 ? at + 1 : text.IndexOf(" " + start, StringComparison.Ordinal) is >= 0 and int inline ? inline + 1 : -1;
    }

    private static string Describe(PageMark mark)
    {
        var text = new StringBuilder();
        switch (mark)
        {
            case PathMark path:
                _ = text.Append("P ").AppendJoin(' ', path.Path.Points.ToArray()).Append(' ').Append(path.Fill?.Color);
                break;

            case TextMark run:
                _ = text.Append("T ").Append(run.Fill?.Color);
                foreach (TextGlyph glyph in run.Glyphs)
                {
                    _ = text.Append(CultureInfo.InvariantCulture, $" {(glyph.GlyphId == 0 ? string.Empty : "#")}{glyph.GlyphId} {glyph.Text} {glyph.Origin} {glyph.Advance}");
                }

                break;

            default:
                _ = text.Append(mark.GetType().Name);
                break;
        }

        return text.Append(';').ToString();
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        IReadOnlyList<ReadOnlyMemory<byte>> cmaps = new PdfCMapTarget().Seeds;
        IReadOnlyList<ReadOnlyMemory<byte>> programs = EmbeddedProgramSeeds.Create();
        return
        [
            .. new PdfType1Target().Seeds.Select(static seed => Seed(0, seed.Span)),
            Seed(1, CffSeeds.NameKeyed()),
            Seed(2, programs[0].Span),
            Seed(3, cmaps[1].Span),
            Seed(4, cmaps[0].Span),
            Seed(5, CffSeeds.CidKeyed()),
            Seed(6, "{ dup 0.5 gt { sqrt } { neg abs } ifelse dup 2 copy add exch }"u8),
        ];
    }

    private static ReadOnlyMemory<byte> Seed(byte kind, ReadOnlySpan<byte> data)
    {
        return (byte[])[kind, .. data];
    }
}
