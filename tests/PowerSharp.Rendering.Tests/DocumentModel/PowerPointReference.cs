// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Rendering.Tests.DocumentModel;

/// <summary>
/// Compares rendered slides with the pictures that PowerPoint exported of the same deck. The pictures are corpus files <c>team-authored/&lt;name&gt;-&lt;slide&gt;</c>; without them a test
/// is inconclusive. With <c>POWERSHARP_VISUAL_OUT</c> set the deck is also written there, for PowerPoint to open, and with <c>POWERSHARP_VISUAL_REFERENCES</c> set the pictures are
/// read from that folder.
/// </summary>
internal static class PowerPointReference
{
    public const int Width = 960;

    public static RasterImage[] Render(Presentation presentation, string name)
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } folder)
        {
            presentation.Save(Path.Combine(folder, name + ".pptx"));
        }

        return [.. presentation.RenderPages(PageSelection.AllSlides, new RasterOptions { Width = Width }).Select(static image => image.Pixels)];
    }

    public static RasterImage[] Load(string name, int count, string feature = "fixture-document-model")
    {
        string? folder = Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_REFERENCES");
        var images = new RasterImage[count];
        for (int i = 0; i < count; i++)
        {
            string file = FormattableString.Invariant($"{name}-{i + 1}");
            // Equal files: the corpus holds each content once.
            string entry = file switch
            {
                "docmodel-layering-4" => "docmodel-layering-2",
                "theme-style-matrix-8" => "theme-style-matrix-6",
                "summary-zoom-3" or "zoom-slide-section-2" or "zoom-slide-section-3" or "zoom-slide-section-4" => "summary-zoom-2",
                _ => file,
            };
            byte[]? bytes = !string.IsNullOrEmpty(folder)
                ? Read(Path.Combine(folder, file + ".png"))
                : Corpus.Query("format:png and feature:" + feature).FirstOrDefault(item => item.IsCached && item.Id == "team-authored/" + entry)?.ReadAllBytes();
            if (bytes is null)
            {
                Assert.Inconclusive("The corpus holds no PowerPoint picture " + file + " (not added to the manifests, or corpus fetch has not run).");
            }

            images[i] = RasterImage.Decode(bytes);
        }

        return images;
    }

    public static (byte R, byte G, byte B) Pixel(RasterImage image, int x, int y)
    {
        Span<byte> row = image.GetRowSpan(y);
        return image.PixelFormat switch
        {
            PixelFormat.Bgra32Premultiplied => (row[(x * 4) + 2], row[(x * 4) + 1], row[x * 4]),
            PixelFormat.Rgba32 or PixelFormat.Rgba32Premultiplied => (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2]),
            PixelFormat.Rgb24 => (row[x * 3], row[(x * 3) + 1], row[(x * 3) + 2]),
            _ => throw new NotSupportedException("The picture has the pixel format " + image.PixelFormat + "."),
        };
    }

    /// <summary>The mean structural similarity of the luma of two pictures of one size, over windows of 8 by 8 pixels.</summary>
    public static double Ssim(RasterImage expected, RasterImage actual)
    {
        Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height));
        const int Window = 8;
        const double C1 = 6.5025;
        const double C2 = 58.5225;
        double sum = 0;
        int windows = 0;
        for (int top = 0; top + Window <= expected.Height; top += Window)
        {
            for (int left = 0; left + Window <= expected.Width; left += Window)
            {
                double a = 0;
                double b = 0;
                double aa = 0;
                double bb = 0;
                double ab = 0;
                for (int y = top; y < top + Window; y++)
                {
                    for (int x = left; x < left + Window; x++)
                    {
                        double first = Luma(Pixel(expected, x, y));
                        double second = Luma(Pixel(actual, x, y));
                        a += first;
                        b += second;
                        aa += first * first;
                        bb += second * second;
                        ab += first * second;
                    }
                }

                const int N = Window * Window;
                a /= N;
                b /= N;
                double varianceA = (aa / N) - (a * a);
                double varianceB = (bb / N) - (b * b);
                double covariance = (ab / N) - (a * b);
                sum += ((2 * a * b) + C1) * ((2 * covariance) + C2) / (((a * a) + (b * b) + C1) * (varianceA + varianceB + C2));
                windows++;
            }
        }

        return sum / windows;
    }

    private static double Luma((byte R, byte G, byte B) pixel)
    {
        return (0.299 * pixel.R) + (0.587 * pixel.G) + (0.114 * pixel.B);
    }

    private static byte[]? Read(string path)
    {
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
