// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Pptx;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>The load benchmark of <see cref="LoadBenchmarks"/> (NFR-PPTX-001) on the harness.</summary>
internal sealed class PptxLoadBenchmark : IBenchmark
{
    private readonly Lazy<byte[]> _deck = new(LoadBenchmarks.CreateDeck);

    public BenchmarkDescriptor Descriptor => HarnessDeck.Describe("load.pptx.text100", "load", "NFR-PPTX-001", _deck.Value);

    public void Setup(int degreeOfParallelism)
    {
        _ = _deck.Value;
    }

    public void Run(int worker)
    {
        LoadBenchmarks.Load(_deck.Value);
    }
}

/// <summary>The unchanged save of <see cref="SaveBenchmarks"/> (NFR-PPTX-002) on the harness, one presentation per worker.</summary>
internal sealed class PptxSaveUnchangedBenchmark : IBenchmark
{
    private readonly Lazy<byte[]> _deck = new(LoadBenchmarks.CreateDeck);
    private (Presentation Presentation, MemoryStream Target)[] _workers = [];

    public BenchmarkDescriptor Descriptor => HarnessDeck.Describe("save.pptx.unchanged.text100", "save", "NFR-PPTX-002", _deck.Value);

    public void Setup(int degreeOfParallelism)
    {
        _workers = [.. Enumerable.Range(0, degreeOfParallelism).Select(_ => (SaveBenchmarks.LoadDeck(_deck.Value), new MemoryStream()))];
    }

    public void Run(int worker)
    {
        SaveBenchmarks.SaveUnchanged(_workers[worker].Presentation, _workers[worker].Target);
    }

    public void Teardown()
    {
        foreach ((Presentation presentation, MemoryStream target) in _workers)
        {
            presentation.Dispose();
            target.Dispose();
        }

        _workers = [];
    }
}

/// <summary>The text scanner of <see cref="TextScannerBenchmarks"/> (NFR-PPTX-005) and the parser of <see cref="ParseThroughputBenchmarks"/> (NFR-PPTX-007) on the harness.</summary>
internal static class PptxPartBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var text = Input.Built("generated:text-500", "none", TextScannerBenchmarks.CreateDeck);
        yield return new Case<MemoryStream>(
            () => text.Describe("text.scan.500", "text", "NFR-PPTX-005"),
            () => new MemoryStream(text.Bytes, writable: false),
            static stream => TextScannerBenchmarks.Extract(stream),
            before: static stream => stream.Position = 0);

        // The throughput is the size of the slide parts, which ParseThroughputBenchmarks.Measure reports, divided by the time.
        var slides = Input.Built("generated:text-heavy-100", "none", LoadBenchmarks.CreateDeck);
        yield return new Case<ParseThroughputBenchmarks.SlideParts>(
            () => slides.Describe("parse.pptx.slides", "load", "NFR-PPTX-007"),
            () => new ParseThroughputBenchmarks.SlideParts(slides.Bytes),
            static parts => _ = parts.Parse());
    }
}

internal static class HarnessDeck
{
    public static BenchmarkDescriptor Describe(string id, string category, string budget, byte[] deck)
    {
        // The deck is built in code, so its ID names the builder and its hash shows when the builder changes (FR-NFR-052).
        return new BenchmarkDescriptor(id, category, "none", "generated:text-heavy-100", Convert.ToHexStringLower(SHA256.HashData(deck)), [budget]);
    }
}
