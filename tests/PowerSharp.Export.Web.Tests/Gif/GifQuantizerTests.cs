// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Web.Tests.Gif;

/// <summary>T30.23.03: the palettes and the dithering of GIF files.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-304")]
[Requirement("FR-WEB-306")]
[Requirement("FR-WEB-308")]
[Requirement("RR-WEB-004")]
public sealed class GifQuantizerTests
{
    [TestMethod]
    [DataRow(GifPalette.PerFrame, GifDither.FloydSteinberg)]
    [DataRow(GifPalette.PerFrame, GifDither.None)]
    [DataRow(GifPalette.Global, GifDither.FloydSteinberg)]
    [DataRow(GifPalette.Global, GifDither.None)]
    public void AFrame_HasAtMost255Colors_AndIsAlwaysReducedAlike(GifPalette palette, GifDither dither)
    {
        using RasterImage first = Noise(64, 48, seed: 1);
        using RasterImage second = Noise(64, 48, seed: 2);

        (byte[] Palette, byte[] Indices)[] once = Reduce(palette, dither, first, second);
        (byte[] Palette, byte[] Indices)[] again = Reduce(palette, dither, first, second);

        for (int i = 0; i < once.Length; i++)
        {
            Assert.HasCount(255 * 4, once[i].Palette);
            Assert.AreSequenceEqual(once[i].Palette, again[i].Palette);
            Assert.AreSequenceEqual(once[i].Indices, again[i].Indices);
        }

        Assert.AreEqual(palette == GifPalette.Global, once[0].Palette.AsSpan().SequenceEqual(once[1].Palette));
    }

    [TestMethod]
    [DataRow(GifPalette.PerFrame)]
    [DataRow(GifPalette.Global)]
    public void AFrameWithFewColors_KeepsThem(GifPalette palette)
    {
        // 200 colors in the first frame and 55 others in the second one.
        using RasterImage first = Colors(0, 200);
        using RasterImage second = Colors(200, 55);

        (byte[] Palette, byte[] Indices)[] reduced = Reduce(palette, GifDither.FloydSteinberg, first, second);

        RasterImage[] frames = [first, second];
        for (int i = 0; i < 2; i++)
        {
            byte[] shown = [.. reduced[i].Indices.SelectMany(index => reduced[i].Palette.AsSpan(index * 4, 4).ToArray())];
            Assert.AreSequenceEqual(frames[i].GetRowSpan(0).ToArray(), shown);
        }

        Assert.HasCount((palette == GifPalette.Global ? 255 : 200) * 4, reduced[0].Palette);
    }

    [TestMethod]
    public void ASharedPalette_IsThatOfAllPixelsTogether()
    {
        using RasterImage top = Noise(40, 20, seed: 3);
        using RasterImage bottom = Noise(40, 20, seed: 4);
        using var both = RasterImage.Create(40, 40, PixelFormat.Rgba32);
        for (int y = 0; y < 40; y++)
        {
            (y < 20 ? top : bottom).GetRowSpan(y % 20).CopyTo(both.GetRowSpan(y));
        }

        Assert.AreSequenceEqual(Reduce(GifPalette.PerFrame, GifDither.None, both)[0].Palette, Reduce(GifPalette.Global, GifDither.None, top, bottom)[0].Palette);
    }

    // The decoded pictures against those of the generator, at the size of a small GIF file.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow(GifPalette.PerFrame, GifDither.FloydSteinberg, 0.95)]
    [DataRow(GifPalette.Global, GifDither.FloydSteinberg, 0.95)]
    [DataRow(GifPalette.PerFrame, GifDither.None, 0.90)]
    [DataRow(GifPalette.Global, GifDither.None, 0.90)]
    public void DecodedFrames_LookLikeThoseOfTheGenerator(GifPalette palette, GifDither dither, double least)
    {
        using Presentation deck = GifShow.Create();
        deck.Slides[0].Background.SetFill(GifShow.Gradient());
        GifExportOptions options = GifShow.s_options with { FrameSize = new PixelSize(480, 270), TransitionFramesPerSecond = 5, Palette = palette, Dither = dither, OptimizeFrames = false };
        byte[] file = GifShow.Export(deck, options, out GifExportResult result);

        double worst = 1;
        int index = 0;
        foreach (RenderedFrame frame in FrameGenerator.Generate(deck, GifFramePlanner.ToFrameOptions(options)))
        {
            using (frame)
            {
                using var image = RasterImage.Decode(file, new DecodeOptions { FrameIndex = index++ });
                worst = Math.Min(worst, Ssim.Compute(Html5Deck.ToRgba(frame.Image!), Html5Deck.ToRgba(image)));
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{worst:0.0000}"));
        Assert.AreEqual(result.FrameCount, index);
        Assert.IsGreaterThanOrEqualTo(least, worst);
    }

    public TestContext TestContext { get; set; } = null!;

    private static (byte[] Palette, byte[] Indices)[] Reduce(GifPalette palette, GifDither dither, params RasterImage[] frames)
    {
        var quantizer = new GifQuantizer(palette, dither);
        if (palette == GifPalette.Global)
        {
            foreach (RasterImage frame in frames)
            {
                quantizer.Collect(frame, CancellationToken.None);
            }

            _ = quantizer.Complete();
        }

        return [.. frames.Select(frame =>
        {
            using IndexedImage reduced = quantizer.Reduce(frame, CancellationToken.None);
            byte[] indices = [.. Enumerable.Range(0, frame.Height).SelectMany(y => reduced.Indices.GetRowSpan(y).ToArray())];
            return (reduced.Palette.ToArray(), indices);
        })];
    }

    private static RasterImage Noise(int width, int height, int seed)
    {
        var random = new Random(seed);
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            random.NextBytes(row);
            for (int x = 3; x < row.Length; x += 4)
            {
                row[x] = 255;
            }
        }

        return image;
    }

    private static RasterImage Colors(int first, int count)
    {
        var image = RasterImage.Create(count, 1, PixelFormat.Rgba32);
        for (int x = 0; x < count; x++)
        {
            ((byte[])[(byte)(first + x), (byte)(x / 2), 7, 255]).CopyTo(image.GetRowSpan(0)[(x * 4)..]);
        }

        return image;
    }
}
