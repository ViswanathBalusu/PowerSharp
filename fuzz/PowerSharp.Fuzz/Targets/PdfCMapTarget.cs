// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>The parser of CMap files (<see cref="CMapParser"/>; T31.12.01, spec 31 FR-IMP-193 and FR-IMP-503, TR-IMP-010).</summary>
/// <remarks>
/// A run fails when the CMap has more ranges than the limit allows, when splitting text into codes does not advance by one to four bytes, or when a mapping
/// gives a CID that no font can have. The input itself is the text that is split.
/// </remarks>
internal sealed class PdfCMapTarget : IFuzzTarget
{
    private static readonly PdfImportLimits s_limits = new() { MaxCMapRanges = 512 };

    public string Name => "pdf-cmap";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Encoding.ASCII.GetBytes(
            "/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Test-H def /WMode 0 def 2 begincodespacerange <00> <80> <8140> <9FFC> endcodespacerange "
                + "1 begincidrange <20> <7e> 1 endcidrange 1 begincidchar <8140> 633 endcidchar 1 beginnotdefrange <00> <1f> 1 endnotdefrange endcmap"),
        Encoding.ASCII.GetBytes(
            "begincmap /WMode 1 def 1 begincodespacerange <00> <FF> endcodespacerange 2 beginbfchar <62> <0020> <65> <00660069> endbfchar "
                + "2 beginbfrange <30> <40> <0041> <66> <67> [<0061> /b] endbfrange endcmap"),
        Encoding.ASCII.GetBytes("/90ms-RKSJ-H usecmap 1 beginnotdefchar <01> 2 endnotdefchar 2 begincidrange <0010> <0030> 100 <0018> <0020> 500 endcidrange"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "begincodespacerange", "endcodespacerange", "begincidrange", "endcidrange", "begincidchar", "endcidchar", "beginbfrange", "endbfrange", "beginbfchar", "endbfchar",
        "beginnotdefrange", "endnotdefrange", "beginnotdefchar", "endnotdefchar", "usecmap", "/CMapName", "/WMode", "def", "<00>", "<FFFF>", "<FFFFFFFF>", "<D800>", "[", "]",
        "/Identity-V", "65535", "-1", "endcmap",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name) };
        CMap map = CMapParser.Parse(input, guard, s_limits, PredefinedCMaps.Find);

        // Splitting overlapping ranges adds at most two for each.
        if (map.RangeCount > 3 * s_limits.MaxCMapRanges)
        {
            throw new InvalidOperationException("The CMap has more ranges than the limit.");
        }

        int codes = 0;
        int cids = 0;
        int texts = 0;
        for (int position = 0; position < input.Length;)
        {
            PdfCode code = map.ReadCode(input[position..]);
            if (code.Length is < 1 or > 4 || code.Length > input.Length - position)
            {
                throw new InvalidOperationException("A code does not have one to four bytes of the text.");
            }

            position += code.Length;
            codes++;
            if (map.TryGetCid(code, out int cid))
            {
                cids++;
            }

            if (cid is < 0 or > ushort.MaxValue || map.GetNotdefCid(code) is < 0 or > ushort.MaxValue)
            {
                throw new InvalidOperationException("A CID is outside of its range.");
            }

            texts += map.GetText(code.Value, code.Length)?.Length ?? 0;
        }

        string outcome = $"{TextInput.Ok}{(map.Parent is null ? string.Empty : "-parent")}{(map.RangeCount > 0 ? "-ranges" : string.Empty)}{(cids > 0 ? "-cids" : string.Empty)}{(texts > 0 ? "-texts" : string.Empty)}";
        return new FuzzRunResult(1, outcome, string.Create(CultureInfo.InvariantCulture, $"{map.Name} {map.IsVertical} {map.Codespaces.Length} {map.RangeCount} {codes} {cids} {texts}"));
    }
}
