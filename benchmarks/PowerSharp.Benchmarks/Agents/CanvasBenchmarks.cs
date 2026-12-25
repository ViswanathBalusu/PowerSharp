// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Agents;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Benchmarks.Agents;

/// <summary>
/// T41.05.08: a canvas image of the typical slide and the render and PNG encoding of the same slide without the host. The difference of the two
/// medians is what serving adds (under 15 ms, NFR-AGT-005). <c>agui.canvas.cached</c> is an image that the render cache of the host holds (under 10 ms).
/// </summary>
internal static class CanvasBenchmarks
{
    private static readonly SlideImageOptions s_box = new(1280, 720);

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("agui.canvas.image", "agent", static () => new AgentBenchmarkHost(1), static host => _ = Serve(host), "NFR-AGT-005");

        yield return Micro.Of("agui.canvas.cached", "agent", static () =>
        {
            var store = new MemoryRenderCacheStore();
            var host = new AgentBenchmarkHost(1, store);
            _ = Serve(host);
            _ = Serve(host);
            return store.Hits == 1 ? host : throw new InvalidOperationException("The second image did not come from the cache.");
        }, static host => _ = Serve(host), "NFR-AGT-005");

        // As the host opens it: the images are those of the file. RenderToImage and the encoder are what a program without an agent host calls.
        yield return Micro.Of("agui.canvas.render-only", "agent", static () => BenchmarkDeck.Create(1, seed: 1), static presentation =>
        {
            using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1280, Height = 720 });
            image.Pixels.Encode(Stream.Null, new PowerSharp.Imaging.PngEncoderOptions());
        }, "NFR-AGT-005");
    }

    private static SlideImage Serve(AgentBenchmarkHost host)
    {
        var slide = new ElementRef(RefScope.Slide(host.SlideId));
        return AgentBenchmarkHost.Wait(host.Host.Canvas.GetSlideImageAsync(AgentBenchmarkHost.User, host.Workspace, slide, s_box));
    }
}
