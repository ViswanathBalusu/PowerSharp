// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Benchmarks.Agent;

/// <summary>T35.06.03: a vision render with marks, a 50-slide contact sheet, a 20-slide outline build and chunking (NFR-NFR-085 to 087).</summary>
internal static class VisionAndBuilderBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var xs = Input.Deck(SizeClass.XS);
        var m = Input.Deck(SizeClass.M);
        var vision = new VisionRenderOptions { MaxLongEdge = 1568, MaxPixels = 1568L * 1568, Marks = true };
        yield return new Case<Presentation>(
            () => xs.Describe("agent.vision.1568", "agent", "NFR-NFR-085"),
            () => Presentation.Load(xs.Bytes),
            presentation => _ = presentation.Slides[0].RenderForVision(vision));
        yield return new Case<Presentation>(
            () => m.Describe("agent.contactsheet.M", "agent", "NFR-NFR-085"),
            () => Presentation.Load(m.Bytes),
            static presentation => _ = presentation.RenderContactSheet());

        yield return new Case<DeckOutline>(
            () => new BenchmarkDescriptor("agent.build.outline20", "agent", "none", "built/outline-20", "not-hashed", ["NFR-NFR-086"]),
            Outline,
            static outline =>
            {
                DeckBuildResult result = DeckBuilder.Build(outline);
                using Presentation presentation = result.Presentation ?? throw new InvalidOperationException("The outline did not build.");
            });

        yield return new Case<Presentation>(
            () => m.Describe("agent.chunk.M", "agent", "NFR-NFR-087"),
            () => Presentation.Load(m.Bytes),
            static presentation => _ = DeckChunker.Chunk(presentation));
    }

    private static DeckOutline Outline()
    {
        var random = new CorpusRandom(1);
        return new DeckOutline
        {
            Title = "Benchmark",
            Slides =
            [
                .. Enumerable.Range(1, 20).Select(i => new OutlineSlide
                {
                    Title = "Slide " + i.ToString(CultureInfo.InvariantCulture),
                    Bullets = [.. Enumerable.Range(0, 5).Select(_ => new OutlineBullet { Text = random.Words(40) })],
                    Notes = random.Words(60),
                }),
            ],
        };
    }
}
