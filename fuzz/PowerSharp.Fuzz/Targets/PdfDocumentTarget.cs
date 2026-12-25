// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// Whole PDF files (S31.03, S31.06; spec 31 FR-IMP-040 to FR-IMP-055, FR-IMP-100 to FR-IMP-111): <see cref="PdfImporter"/> inspects the input, which opens or repairs
/// the file structure and reads the page tree, the metadata, the fonts and the content of all pages. The limits are small, so that short inputs reach them.
/// </summary>
internal sealed class PdfDocumentTarget : IFuzzTarget
{
    private const string Pages = "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 100] >> endobj\n";
    private const string Trailer = "trailer << /Root 1 0 R /Size 9 >>\n";

    private static readonly PdfInspectOptions s_options = new()
    {
        Limits = new PdfImportLimits
        {
            MaxStreamDecodedBytes = 256 * 1024,
            MaxTotalDecodedBytes = 1024 * 1024,
            MaxObjects = 1000,
            MaxObjectNesting = 16,
            MaxPageTreeNodes = 200,
            MaxOperatorsPerPage = 1000,
            MaxFormDepth = 4,
        },
    };

    public string Name => "pdf-document";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed(
            "1 0 obj << /Type /Catalog /Pages 2 0 R /Lang (en) >> endobj\n" + Pages + "3 0 obj << /Type /Page /Parent 2 0 R /Rotate 90 /Contents 4 0 R /Resources << /Font << /F 5 0 R >> /XObject << /X 6 0 R >> >> >> endobj\n"
            + "4 0 obj << /Length 33 >> stream\nBT /F 9 Tf (Hi) Tj ET /X Do q Q  \nendstream endobj\n5 0 obj << /Type /Font /Subtype /Type1 /BaseFont /ABCDEF+F >> endobj\n"
            + "6 0 obj << /Subtype /Form /Matrix [1 0 0 1 0 0] /Length 5 >> stream\n/X Do\nendstream endobj\n" + Trailer),
        Seed(
            "1 0 obj << /Type /Catalog /Pages 2 0 R /Metadata 4 0 R /OCProperties << /D << /OFF [5 0 R] >> >> >> endobj\n" + Pages + "3 0 obj << /Type /Page >> endobj\n"
            + "4 0 obj << /Length 107 >> stream\n<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description xmlns:x='x' x:a=''/></r:RDF> \nendstream endobj\n" + Trailer),
        Seed(
            "1 0 obj << /Type /ObjStm /N 2 /First 8 /Length 69 >> stream\n4 0 5 34<< /Type /Catalog /Pages 5 0 R >> << /Type /Pages /Kids [] >>\nendstream endobj\n"
            + "6 0 obj << /Type /XRef /Size 7 /W [1 1 1] /Index [1 1 4 2] /Root 4 0 R /Filter /AHx /Length 19 >> stream\n010900020100020101>\nendstream endobj\nstartxref\n156\n%%EOF"),

        // Cross-reference tables: one, two of which the second replaces the page, one that points beside the objects, one whose older section cannot be read, and a loop.
        Tables(hasUpdate: false, shift: 0, previous: null),
        Tables(hasUpdate: true, shift: 0, previous: null),
        Tables(hasUpdate: false, shift: 3, previous: null),
        Tables(hasUpdate: false, shift: 0, previous: "/Prev 9 /XRefStm 9"),
        Tables(hasUpdate: false, shift: 0, previous: "/Prev TABLE"),

        // An object stream that extends another one, and one that says that it holds more than it does.
        Seed(
            "7 0 obj << /Type /ObjStm /N 1 /First 4 /Length 38 >> stream\n4 0 << /Type /Catalog /Pages 5 0 R >>  \nendstream endobj\n"
            + "8 0 obj << /Type /ObjStm /N 9 /First 4 /Extends 7 0 R /Length 34 >> stream\n5 0 << /Type /Pages /Kids [] >>   \nendstream endobj\ntrailer << /Root 4 0 R >>\n"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        " 0 obj ", " endobj", "stream\n", "\nendstream", "xref\n0 1\n", "0000000000 65535 f \n", "trailer", "startxref\n", "%%EOF", "/Type /ObjStm", "/Type /XRef", "/W [1 2 1]", "/Index", "/Prev",
        "/XRefStm", "/Root 1 0 R", "/Pages 2 0 R", "/Kids [", "/Contents", "/Resources", "/XObject", "/Subtype /Form", "/Subtype /Image", "/Font", "/Metadata", "/Extends", "/N 1", "/First 0",
        "/Length 1", "/Filter /FlateDecode", "/Encrypt", "1 0 R", "2 0 R", "<<", ">>", "[", "]", "null", "-1", "4294967295",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        PdfSourceInfo info;
        try
        {
            info = PdfImporter.InspectWithin(stream, s_options, scope);
        }
        catch (PowerSharpException exception)
        {
            return new FuzzRunResult(0, "rejected-" + exception.Code, exception.Message);
        }

        string outcome = $"{TextInput.Ok}-{(info.Repaired ? "repaired" : "intact")}{(info.PageCount == 0 ? "-empty" : "-pages")}{(info.Encrypted ? "-encrypted" : string.Empty)}";
        return new FuzzRunResult(info.PageCount, outcome, info.ToJson());
    }

    // A file with a cross-reference table, whose offsets are right unless they are shifted.
    private static ReadOnlyMemory<byte> Tables(bool hasUpdate, int shift, string? previous)
    {
        var file = new StringBuilder("%PDF-1.7\n");
        List<int> offsets = [];
        foreach (string item in (string[])["1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n", Pages, "3 0 obj << /Type /Page /Parent 2 0 R >> endobj\n"])
        {
            offsets.Add(file.Length + shift);
            _ = file.Append(item);
        }

        int table = file.Length;
        _ = file.Append("xref\n0 4\n0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            _ = file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        _ = file.Append(CultureInfo.InvariantCulture, $"trailer << /Root 1 0 R /Size 4 {previous?.Replace("TABLE", table.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)} >>\nstartxref\n{table}\n%%EOF\n");
        if (hasUpdate)
        {
            int page = file.Length;
            _ = file.Append("3 0 obj << /Type /Page /Parent 2 0 R /Rotate 90 >> endobj\n");
            int update = file.Length;
            _ = file.Append(CultureInfo.InvariantCulture, $"xref\n3 1\n{page:D10} 00000 n \ntrailer << /Root 1 0 R /Size 4 /Prev {table} >>\nstartxref\n{update}\n%%EOF\n");
        }

        return Encoding.ASCII.GetBytes(file.ToString());
    }

    private static ReadOnlyMemory<byte> Seed(string body)
    {
        return Encoding.ASCII.GetBytes("%PDF-1.7\n" + body);
    }
}
