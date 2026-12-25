// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Rendering;

namespace PowerSharp.Benchmarks.Graphics;

/// <summary>
/// T03.11.02: the display list of the typical slide of <see cref="BenchmarkDeck"/> (40 shapes, 2 pictures, 500 characters) after warm-up
/// (under 2 ms and 512 KB, NFR-DLS-001).
/// </summary>
internal static class DisplayListBuildBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of(
            "dls.build.typical",
            "graphics",
            static () => BenchmarkDeck.Create(1, seed: 1),
            static presentation => _ = presentation.Slides[0].BuildDisplayList(),
            "NFR-DLS-001");
    }
}
