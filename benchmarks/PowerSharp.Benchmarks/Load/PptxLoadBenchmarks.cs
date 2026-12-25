// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;

namespace PowerSharp.Benchmarks.Load;

/// <summary>T35.04.01: PPTX load per size class, <c>Inspect</c> and flat OPC load (NFR-NFR-001 to 004, 008, 010).</summary>
internal static class PptxLoadBenchmarks
{
    private static readonly (SizeClass Size, string Budget)[] s_loads =
        [(SizeClass.XS, ""), (SizeClass.S, "NFR-NFR-001"), (SizeClass.M, "NFR-NFR-002"), (SizeClass.L, "NFR-NFR-003"), (SizeClass.XL, "NFR-NFR-004")];

    public static IEnumerable<IBenchmark> Create()
    {
        foreach ((SizeClass size, string budget) in s_loads)
        {
            var deck = Input.Deck(size);
            yield return new Case<byte[]>(
                () => deck.Describe("load.pptx." + size, "load", budget.Length == 0 ? [] : [budget]),
                () => deck.Bytes,
                static bytes => Load(bytes, DocumentFormat.Pptx));
            yield return new Case<MemoryStream>(
                () => deck.Describe("inspect.pptx." + size, "load", "NFR-NFR-008"),
                () => new MemoryStream(deck.Bytes, writable: false),
                static stream => _ = Presentation.Inspect(stream),
                before: static stream => stream.Position = 0);
        }

        var flat = Input.Built("corpusgen/m-1.fopc", "M", () => CorpusGenerator.Generate(SizeClass.M, DocumentFormat.PptxFlatXml));
        yield return new Case<byte[]>(
            () => flat.Describe("load.fopc.M", "load", "NFR-NFR-010"),
            () => flat.Bytes,
            static bytes => Load(bytes, DocumentFormat.PptxFlatXml));
    }

    public static void Load(byte[] deck, DocumentFormat format)
    {
        using var presentation = Presentation.Load(deck, new LoadOptions { Format = format });
        if (presentation.Slides.Count == 0)
        {
            throw new InvalidOperationException("The deck loaded without slides.");
        }
    }
}
