// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Rendering;

/// <summary>
/// T35.05.01: 1080p, 4K, thumbnail, encoding, cold first render, effects and scene construction (NFR-NFR-020 to 026). A raster render includes
/// the construction of the scene. The native backend is measured when its library is present. The fonts are those of the computer.
/// </summary>
internal static class RenderBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var xs = Input.Deck(SizeClass.XS);
        List<(string Suffix, RasterBackendKind Backend)> backends = [("", RasterBackendKind.Managed)];
        if (NativeRenderCore.IsAvailable)
        {
            backends.Add((".native", RasterBackendKind.Native));
        }

        foreach ((string suffix, RasterBackendKind backend) in backends)
        {
            string name = backend == RasterBackendKind.Managed ? "managed" : "native";
            yield return Render(xs, "render.1080p" + suffix, Options(1920, 1080, backend), name, "NFR-NFR-020");
            yield return Render(xs, "render.4k" + suffix, Options(3840, 2160, backend), name, "NFR-NFR-021");
            yield return Render(xs, "render.thumbnail" + suffix, Options(320, 180, backend), name, "NFR-NFR-022");
        }

        yield return Encode(xs, "encode.png.1080p", new PngEncoderOptions());
        yield return Encode(xs, "encode.jpeg.1080p", new JpegEncoderOptions { Quality = 85 });

        var s = Input.Deck(SizeClass.S);
        yield return new Case<Holder>(
            () => s.Describe("render.first.S", "render", "NFR-NFR-024"),
            static () => new Holder(),
            static holder =>
            {
                using RenderedImage image = holder.Presentation!.Slides[0].RenderToImage(Options(1920, 1080, RasterBackendKind.Managed));
            },
            before: holder => holder.Presentation = Presentation.Load(s.Bytes),
            after: static holder => holder.Dispose());

        var effects = Input.Built("built/effects-slide.pptx", "XS", EffectsDeck);
        yield return Render(effects, "render.effects.1080p", Options(1920, 1080, RasterBackendKind.Managed), "managed", "NFR-NFR-025");

        yield return new Case<Presentation>(
            () => xs.Describe("scene.typical", "render", "NFR-NFR-026"),
            () => Presentation.Load(xs.Bytes),
            static presentation => _ = presentation.Slides[0].BuildScene());
    }

    public static RasterOptions Options(int width, int height, RasterBackendKind backend)
    {
        return new RasterOptions { Width = width, Height = height, Backend = backend };
    }

    /// <summary>A benchmark that renders the first slide of a deck.</summary>
    public static IBenchmark Render(Input deck, string id, RasterOptions options, string backend, string budget)
    {
        return new Case<Presentation>(
            () => deck.Describe(id, "render", budget) with { Backend = backend },
            () =>
            {
                var presentation = Presentation.Load(deck.Bytes);
                using RenderedImage first = presentation.Slides[0].RenderToImage(options);
                return presentation;
            },
            presentation =>
            {
                using RenderedImage image = presentation.Slides[0].RenderToImage(options);
            });
    }

    private static Case<Tuple<RasterImage, MemoryStream>> Encode(Input deck, string id, EncoderOptions options)
    {
        return new Case<Tuple<RasterImage, MemoryStream>>(
            () => deck.Describe(id, "render", "NFR-NFR-023"),
            () =>
            {
                using var presentation = Presentation.Load(deck.Bytes);
                using RenderedImage image = presentation.Slides[0].RenderToImage(Options(1920, 1080, RasterBackendKind.Managed));
                var pixels = RasterImage.Create(image.Pixels.Width, image.Pixels.Height, image.Pixels.PixelFormat);
                for (int y = 0; y < pixels.Height; y++)
                {
                    image.Pixels.GetRowSpan(y).CopyTo(pixels.GetRowSpan(y));
                }

                return Tuple.Create(pixels, new MemoryStream());
            },
            state => state.Item1.Encode(state.Item2, options),
            before: static state => state.Item2.SetLength(0));
    }

    // Ten rounded rectangles with a shadow, a glow and soft edges.
    private static byte[] EffectsDeck()
    {
        (Presentation presentation, Slide slide) = Input.OneSlide();
        using Presentation owned = presentation;
        var effects = new EffectList(
            OuterShadow: OuterShadow.Default(ColorSpec.FromScheme(SchemeColor.Dark1)),
            Glow: new Glow(ColorSpec.FromScheme(SchemeColor.Accent2), Length.FromPoints(8)),
            SoftEdge: new SoftEdge(Length.FromPoints(4)));
        for (int i = 0; i < 10; i++)
        {
            PowerSharp.Primitives.Geometry.Rect2D bounds = TypicalSlide.Box(40 + ((i % 5) * 180), 80 + ((i / 5) * 220), 140, 140);
            slide.Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.RoundRectangle, bounds).Format.Effects = effects;
        }

        return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
    }

    private sealed class Holder : IDisposable
    {
        public Presentation? Presentation { get; set; }

        public void Dispose()
        {
            Presentation?.Dispose();
            Presentation = null;
        }
    }
}
