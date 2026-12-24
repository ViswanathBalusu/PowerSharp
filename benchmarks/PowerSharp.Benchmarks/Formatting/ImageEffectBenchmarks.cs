// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Benchmarks.Formatting;

/// <summary>
/// Times each image effect on a 4-megapixel image (NFR-FMT-003; T10.24.03, TR-FMT-017). The effects have no public call of their own, so the time of an
/// effect is that of materializing the image with it less that of materializing it without one; both include the decoding and the premultiplying.
/// </summary>
public static class ImageEffectBenchmarks
{
    /// <summary>The budget of one color effect, in milliseconds (NFR-FMT-003).</summary>
    public const double ColorBudgetMilliseconds = 30.0;

    /// <summary>The budget of a blur with a sigma of at most 20 pixels, in milliseconds (NFR-FMT-003).</summary>
    public const double BlurBudgetMilliseconds = 120.0;

    /// <summary>Times the effects.</summary>
    /// <param name="side">The width and the height of the square image; 2000 gives 4 megapixels.</param>
    /// <param name="runs">The measured runs of each; the fastest is used.</param>
    /// <returns>One result per effect.</returns>
    public static IReadOnlyList<BudgetResult> Measure(int side = 2000, int runs = 7)
    {
        using var blobs = new BlobStore();
        BlobId source = blobs.Add(Picture(side));
        // The kernel disposes of the image that paints the overlay, so that one is made for each run; its cost, about that of a fill, is part of the time.
        var materializer = new ImageMaterializer(new ImageMaterializerOptions
        {
            Blobs = blobs,
            BlurPixelsPerPoint = 1,
            OverlayPaint = static (_, pixels) =>
            {
                var overlay = RasterImage.Create(pixels.Width, pixels.Height, PixelFormat.Rgba32);
                for (int y = 0; y < pixels.Height; y++)
                {
                    overlay.GetRowSpan(y).Fill(128);
                }

                return overlay;
            },
        });
        var size = new Size2I(side, side);
        double none = Time(materializer, source, size, null, runs);

        // A radius of 40 pixels is a sigma of 20.
        (string Name, ImageEffect Effect, double Budget)[] effects =
        [
            ("grayscale", new GrayscaleEffect(), ColorBudgetMilliseconds),
            ("bi-level", new BiLevelEffect(0.5f), ColorBudgetMilliseconds),
            ("luminance", new LuminanceEffect(0.2f, 0.3f), ColorBudgetMilliseconds),
            ("hsl", new HslEffect(default, 0.2f, 0.1f), ColorBudgetMilliseconds),
            ("tint", new TintEffect(default, 0.5f), ColorBudgetMilliseconds),
            ("duotone", new DuotoneEffect(new ColorF(0, 0, 0.5f, 1), new ColorF(1, 1, 0.8f, 1)), ColorBudgetMilliseconds),
            ("color change", new ColorChangeEffect(new ColorF(1, 1, 1, 1), new ColorF(0, 0, 0, 0)), ColorBudgetMilliseconds),
            ("color replace", new ColorReplaceEffect(new ColorF(1, 0, 0, 1)), ColorBudgetMilliseconds),
            ("alpha modulate fixed", new AlphaModulateFixedEffect(0.5f), ColorBudgetMilliseconds),
            ("alpha bi-level", new AlphaBiLevelEffect(0.5f), ColorBudgetMilliseconds),
            ("alpha ceiling", new AlphaCeilingEffect(), ColorBudgetMilliseconds),
            ("alpha floor", new AlphaFloorEffect(), ColorBudgetMilliseconds),
            ("alpha inverse", new AlphaInverseEffect(), ColorBudgetMilliseconds),
            ("alpha modulate", new AlphaModulateEffect(ImageEffectChain.Create([new GrayscaleEffect()])), ColorBudgetMilliseconds),
            ("alpha replace", new AlphaReplaceEffect(0.5f), ColorBudgetMilliseconds),
            ("fill overlay", new FillOverlayImageEffect(new PaintId(0)), ColorBudgetMilliseconds),
            ("blur, sigma 20", new BlurImageEffect(40, grow: false), BlurBudgetMilliseconds),
        ];

        var results = new List<BudgetResult>(effects.Length);
        foreach ((string name, ImageEffect effect, double budget) in effects)
        {
            double with = Time(materializer, source, size, ImageEffectChain.Create([effect]), runs);

            // The time without the effect is taken again beside each effect, because the load of a machine changes.
            double without = Math.Min(none, Time(materializer, source, size, null, runs));
            results.Add(new BudgetResult(
                string.Create(CultureInfo.InvariantCulture, $"NFR-FMT-003 {name} on {side}x{side} (with {with:0.0} ms, without {without:0.0} ms)"),
                Math.Max(0, with - without),
                0,
                budget,
                0));
        }

        return results;
    }

    private static double Time(ImageMaterializer materializer, BlobId source, Size2I size, ImageEffectChain? effects, int runs)
    {
        var image = ImageResource.CreateRaster(source, ImageFormat.Bmp, size, effects: effects);
        return BudgetResult.Best(runs, static () => 0, unused => materializer.Materialize(image, size).Dispose()).Milliseconds;
    }

    // An uncompressed bitmap, so that the decoding, which is not what is measured, is cheap and disturbs the difference little.
    private static byte[] Picture(int side)
    {
        using var image = RasterImage.Create(side, side, PixelFormat.Rgba32);
        for (int y = 0; y < side; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < side; x++)
            {
                row[4 * x] = (byte)(x * 255 / side);
                row[(4 * x) + 1] = (byte)(y * 255 / side);
                row[(4 * x) + 2] = (byte)((x + y) & 255);
                row[(4 * x) + 3] = 255;
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new BmpEncoderOptions());
        return stream.ToArray();
    }
}
