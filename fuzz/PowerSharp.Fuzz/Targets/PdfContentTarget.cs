// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The content streams of the PDF import (T31.07.01, T31.09.02; spec 31 FR-IMP-120, FR-IMP-131, FR-IMP-161). The input is a decoded content stream, which
/// <see cref="ContentParser"/> splits into operators and inline images. The input is also read as what follows <c>BI</c>, directly by
/// <see cref="InlineImageParser"/>, so that every input reaches it.
/// </summary>
/// <remarks>
/// A run fails (an <see cref="InvalidOperationException"/>, which the oracle does not accept) when the parser returns an operator without moving on, or an
/// inline image outside of the input.
/// </remarks>
internal sealed class PdfContentTarget : IFuzzTarget
{
    private static readonly PdfImportLimits s_limits = new() { MaxObjectNesting = 8 };

    public string Name => "pdf-content";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed("q 1 0 0 1 10 20 cm 0 0 m 5 5 l 1 2 3 4 5 6 c h W n Q"),
        Seed("/P << /MCID 0 >> BDC BT /F1 12 Tf 1 0 0 1 0 0 Tm [(a) -20 <62>] TJ (x) ' 1 2 (y) \" ET EMC"),
        Seed("/CS0 cs 0.5 /P0 scn [3 2] 0 d 0 0 10 10 re B* /GS gs /Im Do /Sh sh"),
        Seed("BX 1 2 foo EX bar"),
        Seed("BI /W 2 /H 2 /BPC 8 /CS /G ID abcd EI Q"),
        Seed("BI /W 2 /H 2 /F [/AHx /Fl] /CS [/I /RGB 1 <000000FFFFFF>] ID 6162> EI Q"),
        Seed("BI /W 2 /H 2 /F /DCT ID ab EI cd EI q BI /L 3 /F /RL ID abc EI"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        .. Operators.All.Select(static info => info.Name), "ID ", " EI ", "/W 1", "/H 1", "/BPC 1", "/CS /G", "/IM true", "/F /AHx", "/F /A85", "/F /RL", "/L 1", "[", "]", "<<",
        ">>", "(", ")", "<", ">", "~>", "%", "\n", "\u0080", "-1", "0", "2147483647", "1e300", "null", "true",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name) };
        var names = new PdfNameTable(s_limits, guard);
        var parser = new ContentParser(input, names, guard, s_limits);
        var digest = new StringBuilder();
        int operators = 0;
        int images = 0;
        int position = 0;
        while (parser.TryRead(out PdfOperatorInfo info))
        {
            Require(parser.Position > position && parser.Position <= input.Length, "The parser returned an operator without moving on.");
            position = parser.Position;
            operators++;
            _ = digest.Append(info.Name).Append(parser.Operands.Length);
            if (parser.Image is { } image)
            {
                images++;
                Require(image.Offset >= 0 && image.Length >= 0 && image.Offset <= position - image.Length, "The inline image is not inside the content.");
                _ = digest.Append(':').Append(image.Offset).Append(':').Append(image.Length);
            }
        }

        bool recovered = guard.Aggregator.Counts.Count != 0;
        InlineImage? direct = InlineImageParser.Read(input, 0, names, guard, s_limits, out int end);
        Require(end >= 0 && end <= input.Length, "The end of the inline image is not inside the input.");
        Require(direct is null || (direct.Offset >= 0 && direct.Length >= 0 && direct.Offset <= end - direct.Length), "The inline image is not inside the input.");
        _ = digest.Append('|').Append(direct?.Offset).Append(':').Append(direct?.Length).Append(':').Append(end);

        string outcome = string.Create(
            CultureInfo.InvariantCulture, $"{TextInput.Ok}-{(operators == 0 ? "empty" : "operators")}{(images == 0 ? string.Empty : "-images")}{(recovered ? "-recovered" : string.Empty)}");
        return new FuzzRunResult(operators, outcome, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(digest.ToString()))));
    }

    private static ReadOnlyMemory<byte> Seed(string content)
    {
        return Encoding.ASCII.GetBytes(content);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
