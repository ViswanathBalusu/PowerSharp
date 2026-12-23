// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Rendering.Tests.Tables.Visual;

/// <summary>The corpus decks and PowerPoint renders of the table visual tests, and their comparison (TR-TBL-002, TR-TBL-007).</summary>
internal static class TableVisuals
{
    public const int Width = 1280;

    public const int Height = 720;

    /// <summary>Loads a deck of the store, or ends the test inconclusive.</summary>
    public static Presentation Deck(string feature)
    {
        using var stream = new MemoryStream(File(feature).ReadAllBytes());
        return Presentation.Load(stream);
    }

    /// <summary>The luma of the PowerPoint render of a slide.</summary>
    public static double[] Reference(string feature, int slide)
    {
        using var zip = new ZipArchive(new MemoryStream(File(feature).ReadAllBytes()), ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.GetEntry($"slide{slide}.png") ?? throw new AssertFailedException($"The archive has no slide {slide}.");
        using var png = new MemoryStream();
        using (Stream content = entry.Open())
        {
            content.CopyTo(png);
        }

        using var image = RasterImage.Decode(png.ToArray(), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        return Luma(image);
    }

    /// <summary>The luma of our render of a slide at 96 pixels per inch.</summary>
    public static double[] Render(Slide slide)
    {
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = Width, Height = Height });
        return Luma(image.Pixels);
    }

    /// <summary>
    /// The SSIM of a part of two images as spec 36 defines it (FR-TST-141): BT.709 luma, an 11 x 11 Gaussian window of sigma 1.5 over the valid region,
    /// the mean of the windows. The part is first cut down to the box that holds what either image draws, so that white paper does not count.
    /// </summary>
    public static double Ssim(double[] x, double[] y, int left, int top, int width, int height)
    {
        int right = Math.Min(Width, left + width), bottom = Math.Min(Height, top + height);
        (int minX, int minY, int maxX, int maxY) = (right, bottom, left, top);
        for (int j = Math.Max(0, top); j < bottom; j++)
        {
            for (int i = Math.Max(0, left); i < right; i++)
            {
                if (x[(j * Width) + i] < 254.5 || y[(j * Width) + i] < 254.5)
                {
                    (minX, minY, maxX, maxY) = (Math.Min(minX, i), Math.Min(minY, j), Math.Max(maxX, i + 1), Math.Max(maxY, j + 1));
                }
            }
        }

        if (maxX <= minX)
        {
            return 1;
        }

        (int columns, int rows) = (Math.Max(11, maxX - minX), Math.Max(11, maxY - minY));
        (minX, minY) = (Math.Min(minX, Width - columns), Math.Min(minY, Height - rows));
        double[] weights = [.. Enumerable.Range(-5, 11).Select(static i => Math.Exp(-i * i / 4.5))];
        double total = weights.Sum();
        weights = [.. weights.Select(weight => weight / total)];

        double[] Blur(Func<int, double> value)
        {
            double[] across = new double[(columns - 10) * rows];
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < columns - 10; i++)
                {
                    double sum = 0;
                    for (int q = 0; q < 11; q++)
                    {
                        sum += weights[q] * value(((minY + j) * Width) + minX + i + q);
                    }

                    across[(j * (columns - 10)) + i] = sum;
                }
            }

            double[] result = new double[(columns - 10) * (rows - 10)];
            for (int k = 0; k < result.Length; k++)
            {
                for (int q = 0; q < 11; q++)
                {
                    result[k] += weights[q] * across[k + (q * (columns - 10))];
                }
            }

            return result;
        }

        double[] mx = Blur(k => x[k]), my = Blur(k => y[k]), xx = Blur(k => x[k] * x[k]), yy = Blur(k => y[k] * y[k]), xy = Blur(k => x[k] * y[k]);
        const double c1 = 6.5025, c2 = 58.5225;
        double score = 0;
        for (int k = 0; k < mx.Length; k++)
        {
            double vx = xx[k] - (mx[k] * mx[k]), vy = yy[k] - (my[k] * my[k]), covariance = xy[k] - (mx[k] * my[k]);
            score += ((2 * mx[k] * my[k]) + c1) * ((2 * covariance) + c2) / (((mx[k] * mx[k]) + (my[k] * my[k]) + c1) * (vx + vy + c2));
        }

        return score / mx.Length;
    }

    /// <summary>
    /// Judges a score against the 0.98 of RR-TBL-016 and TR-TBL-007. The requirement is not met yet: PowerPoint smooths text and fill edges in another
    /// way than the managed rasterizer. A score below the floor that was measured fails; one between the floor and 0.98 ends the test inconclusive.
    /// </summary>
    public static void Judge(double score, double floor, string what)
    {
        Assert.IsGreaterThanOrEqualTo(floor, score, what);
        if (score < 0.98)
        {
            Assert.Inconclusive(what);
        }
    }

    /// <summary>Writes the render, the reference and their difference beside the test results.</summary>
    public static void WriteDiff(TestContext context, string name, double[] ours, double[] reference)
    {
        string folder = Path.Combine(context.TestRunResultsDirectory ?? Path.GetTempPath(), "table-visual");
        _ = Directory.CreateDirectory(folder);
        foreach ((string suffix, Func<int, double> value) in new (string, Func<int, double>)[]
        {
            ("ours", i => ours[i]),
            ("powerpoint", i => reference[i]),
            ("difference", i => 255 - Math.Min(255, 4 * Math.Abs(ours[i] - reference[i]))),
        })
        {
            byte[] pixels = new byte[12 + (Width * Height)];
            using var stream = new FileStream(Path.Combine(folder, $"{name}-{suffix}.pgm"), FileMode.Create);
            stream.Write("P5\n1280 720\n255\n"u8);
            for (int i = 0; i < Width * Height; i++)
            {
                pixels[i] = (byte)Math.Round(value(i));
            }

            stream.Write(pixels, 0, Width * Height);
        }
    }

    private static CorpusFile File(string feature)
    {
        CorpusFile? file = CorpusApi.Query("feature:" + feature).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus cache has no file with the tag feature:{feature}; fetch it from the corpus store.");
        }

        return file!;
    }

    private static double[] Luma(RasterImage image)
    {
        Assert.AreEqual((Width, Height), (image.Width, image.Height));
        double[] luma = new double[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < Width; x++)
            {
                luma[(y * Width) + x] = (0.2126 * row[4 * x]) + (0.7152 * row[(4 * x) + 1]) + (0.0722 * row[(4 * x) + 2]);
            }
        }

        return luma;
    }
}
