// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Codecs.Jbig2;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The stream filters of the PDF import (T31.04.01 to T31.04.06; spec 31 FR-IMP-060 to FR-IMP-067, FR-IMP-071, FR-IMP-073). The input is a stream dictionary
/// followed by one separator byte and the encoded data, so the engine changes the chain, the parameters and the data; <see cref="FilterPipeline"/> decodes
/// it as a stream and as an image. The limits are small, so that short inputs reach them.
/// </summary>
/// <remarks>
/// A run fails (an <see cref="InvalidOperationException"/>, which the oracle does not accept) when decoded data is longer than a limit, when a stream that is
/// not available has data, or when the samples of an image do not have the length that its size implies.
/// </remarks>
internal sealed class PdfFilterTarget : IFuzzTarget
{
    // The markers of a code stream of 1 by 1 pixels (SOC, SIZ, COD, QCD, SOT, SOD, EOC) with an empty packet; the targets pdf-jpx and pdf-jbig2 have real pictures.
    private const string JpxHeader = "FF4FFF510029000000000001000000010000000000000000000000010000000100000000000000000001070101FF52000C00000001000004040001FF5C00044040FF90000A0000000000000001FF9300FFD9";

    // The page information of 8 by 2 pixels and the end of the page (T.88 section 7.2).
    private const string Jbig2Page = "0000000030000100000013000000080000000200000000000000000000000000000131000100000000";

    // A page of 8 by 524,288 pixels, sixteen times the most that the decoder makes under the limits below: a finding of this target, which expected the limit itself.
    private const string TallJbig2Page = "0000000030000100000013000000080008000000000000000000000000000000000131000100000000";

    private static readonly PdfImportLimits s_limits = new() { MaxStreamDecodedBytes = 256 * 1024, MaxImagePixels = 64 * 1024, MaxObjectNesting = 8 };

    /// <summary>Gets the limits that the target decodes under.</summary>
    internal static PdfImportLimits Limits => s_limits;

    public string Name => "pdf-filters";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed("<< /Filter /FlateDecode >>", "78DA4B4C4A4E494D4BCFC8CCCA0600140F03FE"),
        Seed("<< /Filter /Fl /DecodeParms << /Predictor 15 /Columns 3 >> >>", "7801010800F7FF0201020302010101"),
        Seed("<< /Filter /LZWDecode /DecodeParms << /EarlyChange 0 /Predictor 2 /Columns 4 /BitsPerComponent 4 >> >>", "800B6050220C0C8501"),
        Seed("<< /Filter [/AHx /RL] >>", "4646343138303E"),
        Seed("<< /Filter /ASCII85Decode >>", "7A396A716F5E396A717E3E"),
        Seed("<< /Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns 8 >> >>", "98E001001000"),
        Seed("<< /Filter /CCF /DecodeParms << /K 0 /Columns 8 /Rows 2 /EndOfBlock false /BlackIs1 true >> >>", "9C70"),
        Seed("<< /Filter /CCF /DecodeParms << /K 4 /Columns 8 /EndOfLine true /DamagedRowsBeforeError 1 >> >>", "001CC00431E0"),
        Seed(
            "<< /Filter /DCTDecode /DecodeParms << /ColorTransform 0 >> >>",
            "FFD8FFDB0043000808080808080808080808080808080808080808080808080808080808080808080808080808080808080808080808080808080808080808080808080808080808"
            + "FFC0000B080008000801011100FFC4001C0000000009000000000000000000000000000102030405060708FFC400141001000000000000000000000000000000FFDA0008010100003F0066FFD9"),
        Seed("<< /Filter [/A85 /Unknown] >>", "7E3E"),
        Seed("<< /Filter [/Crypt /AHx] /DecodeParms [<< /Name /Identity >> null] >>", "3431343E"),
        Seed("<< /Filter /JPXDecode >>", JpxHeader),
        Seed("<< /Filter /JBIG2Decode /Width 8 /Height 2 >>", Jbig2Page),
        Seed("<< /Filter /JBIG2Decode >>", TallJbig2Page),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "/Filter", "/DecodeParms", "/FlateDecode", "/Fl", "/LZWDecode", "/LZW", "/ASCIIHexDecode", "/AHx", "/ASCII85Decode", "/A85", "/RunLengthDecode", "/RL",
        "/CCITTFaxDecode", "/CCF", "/DCTDecode", "/DCT", "/JPXDecode", "/Crypt", "/Predictor", "/Colors", "/BitsPerComponent", "/Columns", "/EarlyChange", "/K",
        "/Rows", "/EndOfLine", "/EndOfBlock", "/EncodedByteAlign", "/BlackIs1", "/DamagedRowsBeforeError", "/ColorTransform", "null", "true", "false", "[", "]",
        "<<", ">>", ">", "~>", "z", "-1", "0", "1", "2", "4", "8", "12", "15", "16", "2147483647", "x\u0001", "\u0080", "\u0000",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name) };
        var parser = new PdfObjectParser(input, new PdfNameTable(s_limits, guard), guard, s_limits, 0, null);
        PdfDictionary dictionary = parser.ReadObject().AsDictionary() ?? PdfDictionary.Empty;
        byte[] encoded = input[Math.Min(parser.Position + 1, input.Length)..].ToArray();
        var pipeline = new FilterPipeline(guard, s_limits);

        PdfDecodedData all = pipeline.Decode(dictionary, encoded);
        Check(all);
        PdfDecodedData image = pipeline.DecodeImageData(dictionary, encoded, inline: true);
        Check(image);
        PdfImageSamples? samples = image.ImageFilter == PdfFilterKind.Unknown ? null : pipeline.DecodeSamples(image, dictionary);
        if (samples is not null)
        {
            long row = (((long)samples.Width * samples.Components * samples.BitsPerComponent) + 7) / 8;
            Require(samples.Data.Length >= row * samples.Height, "The samples are shorter than the size of the image implies.");

            // JBIG2 has no lower resolutions, so the caller reduces the image afterwards; until then it may have more pixels, of one bit each.
            long most = s_limits.MaxImagePixels * (image.ImageFilter == PdfFilterKind.Jbig2 ? Jbig2Work.Oversize : 1);
            Require((long)samples.Width * samples.Height <= most, "The image has more pixels than the limit.");
        }

        var digest = new StringBuilder();
        foreach (ReadOnlyMemory<byte> data in (ReadOnlyMemory<byte>[])[all.Data, image.Data, samples?.Data ?? default])
        {
            _ = digest.Append(data.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(Convert.ToHexString(SHA256.HashData(data.Span))).Append(' ');
        }

        string outcome = $"{TextInput.Ok}-{all.Status}-{image.ImageFilter}{(samples is null ? string.Empty : "-samples")}".ToLowerInvariant();
        return new FuzzRunResult(1, outcome, digest.ToString());
    }

    private static void Check(PdfDecodedData data)
    {
        // The input of an image filter that has no filter in front of it is the encoded data itself.
        Require(data.Data.Length <= s_limits.MaxStreamDecodedBytes || data.Status == PdfDecodeStatus.Complete, "The data is longer than MaxStreamDecodedBytes.");
        Require(data.Status != PdfDecodeStatus.Unavailable || data.Data.IsEmpty, "A stream that is not available has data.");
    }

    private static ReadOnlyMemory<byte> Seed(string dictionary, string data)
    {
        return (byte[])[.. Encoding.ASCII.GetBytes(dictionary + "\n"), .. Convert.FromHexString(data)];
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
