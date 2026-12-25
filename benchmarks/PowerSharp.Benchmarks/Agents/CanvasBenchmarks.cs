// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Agents;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Benchmarks.Agents;

/// <summary>
/// T41.05.08: a canvas image of the typical slide and the render and PNG encoding of the same slide without the host. The difference of the two
/// medians is what serving adds (under 15 ms, NFR-AGT-005). The host takes no render cache yet, so the time of a cached image is not measured.
/// </summary>
internal static class CanvasBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("agui.canvas.image", "agent", static () => new AgentBenchmarkHost(1), static host =>
        {
            var slide = new ElementRef(RefScope.Slide(host.SlideId));
            _ = AgentBenchmarkHost.Wait(host.Host.Canvas.GetSlideImageAsync(AgentBenchmarkHost.User, host.Workspace, slide, new SlideImageOptions(1280, 720)));
        }, "NFR-AGT-005");

        yield return Micro.Of("agui.canvas.render-only", "agent", static () => BenchmarkDeck.Create(1, seed: 1), static presentation =>
        {
            using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1280, Height = 720 });
            image.Pixels.Encode(Stream.Null, new PowerSharp.Imaging.PngEncoderOptions());
        }, "NFR-AGT-005");
    }
}
