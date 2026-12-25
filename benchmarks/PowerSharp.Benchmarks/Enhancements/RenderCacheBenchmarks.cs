// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>
/// T40.38.04: a render of an unchanged slide that the memory store already holds (NFR-ENH-004: the lookup adds under 1 ms per slide). The image
/// is 16 by 9 pixels, so the time is the lookup and next to nothing of decoding.
/// </summary>
internal static class RenderCacheBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("enh.rendercache.hit", "enhancements", static () => new Cached(), static cached => cached.Render(), "NFR-ENH-004");
    }

    private sealed class Cached : IDisposable
    {
        private readonly Presentation _presentation = BenchmarkDeck.Create(1, seed: 1);
        private readonly MemoryRenderCacheStore _store = new();
        private readonly RasterOptions _options = new() { Width = 16, Height = 9 };
        private readonly RenderOptions _render;

        public Cached()
        {
            _render = new RenderOptions { Cache = _store };
            Render();
            Render();
            if (_store.Hits == 0)
            {
                throw new InvalidOperationException("The second render did not hit the cache.");
            }
        }

        public void Render()
        {
            using RenderedImage image = _presentation.Slides[0].RenderToImage(_options, _render);
        }

        public void Dispose()
        {
            _presentation.Dispose();
        }
    }
}
