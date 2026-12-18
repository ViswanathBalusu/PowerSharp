// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The PDF object syntax of the importer (T31.02.04, T31.02.06; spec 31 FR-IMP-025 to FR-IMP-027, FR-IMP-030, FR-IMP-032): <see cref="PdfObjectParser"/> reads
/// the input as a sequence of indirect objects and direct objects, resolving indirect stream lengths to the objects read before, and every string goes through
/// <see cref="PdfTextString"/> and <see cref="PdfDate"/>; <see cref="PdfHeader"/> looks for the header. The limits are small (nesting 16, strings 256 bytes) so
/// that inputs of the engine's length reach them.
/// </summary>
/// <remarks>
/// A run fails (an <see cref="InvalidOperationException"/>, which the oracle does not accept) when a result breaks a promise of the parser: a stream range or an
/// object outside the input, nesting deeper than the limit, a string or name longer than the limit, a null value in a dictionary, a text longer than its
/// bytes, a date that does not read back from its own text, or a header outside the first 1,024 bytes.
/// </remarks>
internal sealed class PdfObjectTarget : IFuzzTarget
{
    // The offset that the input is given in the file, so that every offset the parser returns is checked against a span that does not start at zero.
    private const long BaseOffset = 1_000;

    private static readonly PdfImportLimits s_limits = new() { MaxObjectNesting = 16, MaxStringBytes = 256 };

    /// <summary>Gets the limits that the target parses under.</summary>
    internal static PdfImportLimits Limits => s_limits;

    public string Name => "pdf-objects";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "%PDF-1.7\n%\u00E2\u00E3\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R /Version /2.0 >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
        "4 0 obj\n12\nendobj\n5 0 obj\n<< /Length 4 0 R /Filter /FlateDecode >>\nstream\r\nHello world!\r\nendstream\nendobj\n",
        "6 0 obj <</Length 99>>stream\nabc\nendstream endobj 7 0 obj <</Length 3>>stream\rabc\rendstream\rendobj",
        "8 0 obj << /Title (Report \\(draft\\)\\101\\\n) /Author <FEFF001B656E5553001B00480069> /CreationDate (D:20231005143015+05'30) /ModDate (D:2023) /Subject <EFBBBF4772C3BC> >> endobj",
        "[[[[[[[[[[[[[[[[[[1]]]]]]]]]]]]]]]]]] << /A << /B << /C 1 >> >> >>",
        "<< /A [1 2 >> /B (unterminated",
        "9 0 obj << /K 5 /K null 1 /X 3 0 R -1 0 R >> endobj trailer << /Root 1 0 R >> startxref 0 %%EOF",
        "<< /N#20a 1.5 /H <4142 4> /E 1e3 /S --5 /T true /F false /Z null /D (D:20161231235960Z) >>",
        "10 0 obj << /Length 5 >> stream\nab\nendstream 11 0 obj (no endobj) 12 0 obj endobj");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "obj", "endobj", "stream", "endstream", "<<", ">>", "[", "]", "/Length", " 0 R", " R", "(", ")", "<", ">", "\\", "\r", "\n", "\r\n", "%PDF-1.7",
        "%PDF-2.0", "%", "D:", "+05'30", "-08'00'", "Z", "true", "false", "null", "/Type", "/Version", "xref", "trailer", "startxref", "#20", "<FEFF",
        "<EFBBBF", "001B", "2147483648", "-1", "1.5", "/", " ",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name);
        var guard = new LimitGuard(scope) { Aggregator = aggregator };
        var names = new PdfNameTable(s_limits, guard);
        Dictionary<PdfReference, PdfObject> objects = [];
        var parser = new PdfObjectParser(input, names, guard, s_limits, BaseOffset, reference => objects.GetValueOrDefault(reference));
        var digest = new StringBuilder();
        var state = new RunState(input.Length);
        int elements = 0;
        while (!parser.IsAtEnd)
        {
            int before = parser.Position;
            if (parser.TryReadIndirectObject(out PdfIndirectObject indirect))
            {
                Require(indirect.Offset >= BaseOffset + before && indirect.Offset < indirect.EndOffset && indirect.EndOffset <= BaseOffset + input.Length, "An indirect object lies outside the input.");
                objects[indirect.Reference] = indirect.Value;
                state.Flags |= Flags.Indirect;
                _ = digest.Append(indirect.Reference.ToString()).Append(" obj ");
                Describe(indirect.Value, digest, state, 0);
            }
            else
            {
                Describe(parser.ReadObject(), digest, state, 0);
                if (parser.Position == before)
                {
                    // A keyword between objects (endobj, stream, trailer and the others) that this loop does not handle.
                    parser.SkipToken();
                }
            }

            Require(parser.Position > before, "The parser did not move.");
            _ = digest.Append('\n');
            elements++;
        }

        if (PdfHeader.TryFind(input, out PdfHeader header, out _))
        {
            Require(header.Offset < PdfHeader.SearchBytes && input.Slice(header.Offset).StartsWith("%PDF-"u8), "The header is not where it was found.");
            state.Flags |= Flags.Header;
            _ = digest.Append("header ").Append(header.Offset.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(header.Version?.ToString() ?? "?");
        }

        state.Flags |= aggregator.GetCount(Codes.LengthCorrected) > 0 ? Flags.LengthCorrected : 0;
        state.Flags |= aggregator.GetCount(Codes.SyntaxRecovered) > 0 ? Flags.Recovered : 0;
        state.Flags |= aggregator.GetCount(Codes.LimitReached) > 0 ? Flags.Limit : 0;
        return new FuzzRunResult(elements, string.Concat(TextInput.Ok, "-", ((int)state.Flags).ToString("x2", CultureInfo.InvariantCulture)), digest.ToString());
    }

    // Writes a canonical form of a value and checks the promises of the parser on the way. The depth is bounded by the nesting limit.
    private static void Describe(PdfObject value, StringBuilder digest, RunState state, int depth)
    {
        switch (value)
        {
            case PdfArray array:
                Require(depth < s_limits.MaxObjectNesting, "An array is nested deeper than MaxObjectNesting.");
                _ = digest.Append('[');
                foreach (PdfObject item in array.Items)
                {
                    Describe(item, digest, state, depth + 1);
                    _ = digest.Append(' ');
                }

                _ = digest.Append(']');
                break;

            case PdfDictionary dictionary:
                Require(depth < s_limits.MaxObjectNesting, "A dictionary is nested deeper than MaxObjectNesting.");
                DescribeDictionary(dictionary, digest, state, depth);
                break;

            case PdfStream stream:
                Require(depth == 0, "A stream is not at the top of an indirect object.");
                Require(stream.DataOffset >= BaseOffset && stream.DataOffset + stream.DataLength <= BaseOffset + state.InputLength, "The data of a stream lies outside the input.");
                state.Flags |= Flags.Stream;
                DescribeDictionary(stream.Dictionary, digest, state, depth);
                _ = digest.Append(" stream ").Append(stream.DataOffset.ToString(CultureInfo.InvariantCulture)).Append('+').Append(stream.DataLength.ToString(CultureInfo.InvariantCulture));
                break;

            case PdfString text:
                Require(text.Length <= s_limits.MaxStringBytes, "A string is longer than MaxStringBytes.");
                DescribeString(text, digest, state);
                break;

            case PdfName name:
                Require(name.Length <= s_limits.MaxStringBytes, "A name is longer than MaxStringBytes.");
                _ = digest.Append('/').Append(Convert.ToHexString(name.Bytes));
                break;

            default:
                _ = digest.Append(value.ToString());
                break;
        }
    }

    private static void DescribeDictionary(PdfDictionary dictionary, StringBuilder digest, RunState state, int depth)
    {
        _ = digest.Append("<<");
        for (int i = 0; i < dictionary.Count; i++)
        {
            PdfObject entry = dictionary.Values[i];
            Require(entry.Kind != PdfObjectKind.Null, "A dictionary holds a null value.");
            Describe(dictionary.Keys[i], digest, state, depth + 1);
            _ = digest.Append(' ');
            Describe(entry, digest, state, depth + 1);
            _ = digest.Append(' ');
        }

        _ = digest.Append(">>");
    }

    // A string as a text string and, when it reads as one, as a date: both are total functions of the bytes, so their results go into the digest too.
    private static void DescribeString(PdfString value, StringBuilder digest, RunState state)
    {
        var text = PdfTextString.Decode(value.Bytes);
        Require(text.Text.Length <= value.Length, "A text string is longer than its bytes.");
        foreach (PdfLanguageMark mark in text.Languages)
        {
            Require(mark.Index >= 0 && mark.Index <= text.Text.Length && mark.Tag.Length is 2 or 5, "A language escape has a wrong position or tag.");
        }

        _ = digest.Append('(').Append(Convert.ToHexString(value.Bytes)).Append(")=").Append((int)text.Encoding).Append(':').Append(Convert.ToHexString(Encoding.UTF8.GetBytes(text.Text)));
        if (PdfDate.TryParse(text.Text, out PdfDate date, out _))
        {
            // The text of a date reads back as the same date.
            string written = date.ToString();
            Require(PdfDate.TryParse(written, out PdfDate again, out bool recovered) && !recovered && again == date, "A date does not read back from its own text.");
            state.Flags |= Flags.Date;
            _ = digest.Append(" date ").Append(written);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    [Flags]
    private enum Flags
    {
        Indirect = 1,
        Stream = 2,
        LengthCorrected = 4,
        Recovered = 8,
        Limit = 16,
        Header = 32,
        Date = 64,
    }

    private sealed class RunState(int inputLength)
    {
        public int InputLength { get; } = inputLength;

        public Flags Flags { get; set; }
    }

    // The codes that the outcome label reports, independent of the descriptors of the importer.
    private static class Codes
    {
        public static readonly DiagnosticCode LengthCorrected = DiagnosticCode.Parse("PS3102", CultureInfo.InvariantCulture);
        public static readonly DiagnosticCode SyntaxRecovered = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);
        public static readonly DiagnosticCode LimitReached = DiagnosticCode.Parse("PS3119", CultureInfo.InvariantCulture);
    }
}
