// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Codecs.Jbig2;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The JBIG2 decoder of the PDF import (T31.10.05, T31.10.06; spec 31 FR-IMP-069, TR-IMP-010). The input is a sequence of segments without a file header, as
/// <c>JBIG2Decode</c> streams have them. The seeds are the pages of the test sequence of ITU-T T.88 section H.1, which use every kind of segment.
/// </summary>
/// <remarks>A run fails when the page has more pixels than the decoder may give, or when the samples do not have the length that its size implies.</remarks>
internal sealed class PdfJbig2Target : IFuzzTarget
{
    private static readonly PdfImportLimits s_limits = new() { MaxImagePixels = 64 * 1024 };

    public string Name => "pdf-jbig2";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Convert.FromHexString(
            "000000000001000000001800010000000100000001E9CBF40026AF04BFF0782FE000400000000130000100000013000000400000003800000000000000000100"
            + "00000000020001010000001C00010000000200000002E5CDF80079E0841081F08210861079F00080000000030742000201000000310000002500000008000000"
            + "0400000001000C0900100000000501100000000000000000000000000000000C4007087041D0000000042700010000002C000000360000002C00000004000000"
            + "0B000126A071CEA7FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF8F0000000051001010000002D0104040000000F20D184611845F2F97C8F11C39E45F2F97D"
            + "42850AAA84622FEEEC446222352A0A83B9DCEE77800000000617200501000000570000002000000024000000100000000F000100000008000000090000000000"
            + "00000004000000AAAAAAAA8008008036D5556B5AD40040042EE952D2D2D28AA54A00200223E09524B4928A4A925492D24A292A49400400400000000731000100"
            + "000000"),
        Convert.FromHexString(
            "000000000001000000001800010000000100000001E9CBF40026AF04BFF0782FE000400000000830000200000013000000400000003800000000000000000100"
            + "00000000090001020000001B080002FF00000002000000024FE78C200E1DC7CF0111C4B26FFFAC0000000A07400009020000001F000000250000000800000004"
            + "00000001000C08000000058D6E5A124085FFAC0000000B27000200000023000000360000002C000000040000000B000803FFFDFF02FEFEFE04EEED87FBCB2BFF"
            + "AC0000000C1001020000001C0604040000000F90716B6D99A7AA497DF2E5481FDC68BC6E40BBFFAC0000000D17200C020000003E000000200000002400000010"
            + "0000000F0002000000080000000900000000000000000400000087CB821E66A414EB3C4A15FACCD6F3B16F4CEDBFA7BFFFAC0000000E31000200000000"),
        Convert.FromHexString(
            "0000001000010000000016080002FF00000001000000014FE78D681B142F3FFFAC0000000F300003000000130000002500000008000000000000000001000000"
            + "0000110021100300000020080202FFFFFFFFFF00000003000000024FE9D7D590C3B526A7FB6D14983FFFAC000000120720110300000025000000250000000800"
            + "00000000000000008C1200000004A95C8BF4C37D966A28E5768FFFAC0000001331000300000000"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\u0000\u0000\u0000\u0001", "\u00FF\u00FF\u00FF\u00FF", "\u007F\u00FF\u00FF\u00FF", "\u00FF\u00AC", "\u0000\u0000", "\u0000\u0010\u0001", "\u00E0\u0000\u0000\u0005",
        "\u0004", "\u0006", "\u0010", "\u0014", "\u0016", "\u0024", "\u0026", "\u0028", "\u002A", "\u0030", "\u0031", "\u0032", "\u0035",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name) };
        var output = new FilterOutput(guard, s_limits, input.Length, checkRatio: false);
        PdfImageSamples? samples = Jbig2Filter.Decode(input.ToArray(), default, output, guard, s_limits);
        string outcome = $"{TextInput.Ok}-{(output.IsDamaged ? "damaged" : "complete")}{(samples is null ? string.Empty : "-samples")}";
        if (samples is null)
        {
            return new FuzzRunResult(1, outcome, string.Empty);
        }

        if ((long)samples.Width * samples.Height > s_limits.MaxImagePixels * Jbig2Work.Oversize)
        {
            throw new InvalidOperationException("The image has more pixels than the limit.");
        }

        if (samples.Data.Length != (samples.Width + 7L) / 8 * samples.Height)
        {
            throw new InvalidOperationException("The samples do not have the length that the size of the image implies.");
        }

        string size = string.Create(CultureInfo.InvariantCulture, $"{samples.Width}x{samples.Height} ");
        return new FuzzRunResult(1, outcome, size + Convert.ToHexString(SHA256.HashData(samples.Data.Span)));
    }
}
