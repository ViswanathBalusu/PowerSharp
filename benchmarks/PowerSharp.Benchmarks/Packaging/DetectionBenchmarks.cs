// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Benchmarks.Packaging;

/// <summary>
/// T06.14.03: format detection of a ZIP package (PPTX and ODP), a compound file (PPT) and a flat XML document (under 1 ms each,
/// NFR-PKG-007), and 1,000 parses and comparisons of part names (no allocation beyond the names, NFR-PKG-008).
/// </summary>
internal static class DetectionBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        foreach ((string name, DocumentFormat format) in new[] { ("pptx", DocumentFormat.Pptx), ("odp", DocumentFormat.Odp), ("ppt", DocumentFormat.Ppt), ("fodp", DocumentFormat.Fodp) })
        {
            var deck = Input.Deck(SizeClass.XS, format);
            yield return new Case<MemoryStream>(
                () => deck.Describe("pkg.detect." + name, "packaging", "NFR-PKG-007"),
                () => new MemoryStream(deck.Bytes),
                static stream => _ = FormatDetector.Detect(stream),
                before: static stream => stream.Position = 0);
        }

        const string Text = "/ppt/slides/slide12.xml";
        var other = PartName.Parse("/ppt/slides/slide13.xml");
        yield return Micro.Of("pkg.partname.parse-compare.x1000", "packaging", () =>
        {
            for (int i = 0; i < Micro.Batch; i++)
            {
                if (!PartName.TryParse(Text.AsSpan(), out PartName name, out _) || name.Equals(other) || name.CompareTo(other) >= 0)
                {
                    throw new InvalidOperationException("The names compare wrongly.");
                }
            }
        }, "NFR-PKG-008");
    }
}
