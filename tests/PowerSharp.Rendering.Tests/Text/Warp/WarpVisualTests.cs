// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Text.Warp;

/// <summary>
/// The 41 text warps beside the pictures that PowerPoint made of them (TR-LYT-008, T12.11.04). The deck has a slide with one line of text in every cell, a slide with
/// two lines, and the picture of each; <c>tools/corpus-decks/text/GenerateTextDecks.cs</c> tells how it was made.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
public sealed class WarpVisualTests
{
    private const int Width = 1920;
    private const int Height = 1080;

    [TestMethod]
    [Requirement("FR-LYT-282")]
    [Requirement("TR-LYT-008")]
    [DataRow(0, 0.99, 0.86)]
    [DataRow(1, 0.98, 0.89)]
    public void Warps_LookAsInPowerPoint(int slide, double median, double least)
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(static candidate => candidate.Id == "team-authored/warps-powerpoint");
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/warps-powerpoint is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        using var deck = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
        AutoShape[] cells = [.. deck.Slides[slide].Shapes.Shapes.OfType<AutoShape>()];
        Assert.HasCount(41, cells.Select(static cell => cell.TextBody!.Properties.Warp?.Preset ?? TextWarpPreset.NoShape).Distinct());
        double[] actual = Draw(deck.Slides[slide]);
        double[] expected = Draw(deck.Slides[slide + 2]);

        var results = new List<(string Name, double Similarity)>();
        foreach (AutoShape cell in cells)
        {
            double scale = Width / deck.SlideSize.Width.ToPoints();
            int left = Math.Max(0, (int)(cell.GetSlideBounds().X.ToPoints() * scale) - 14);
            int top = Math.Max(0, (int)(cell.GetSlideBounds().Y.ToPoints() * scale) - 14);
            results.Add(((cell.TextBody!.Properties.Warp?.Preset ?? TextWarpPreset.NoShape).ToString(), GetSimilarity(expected, actual, left, top, 264, 172)));
        }

        results.Sort(static (first, second) => first.Similarity.CompareTo(second.Similarity));
        string report = string.Join(", ", results.Take(12).Select(static result => string.Create(CultureInfo.InvariantCulture, $"{result.Name} {result.Similarity:F3}")));
        Assert.IsGreaterThanOrEqualTo(median, results[results.Count / 2].Similarity, report);
        Assert.IsGreaterThanOrEqualTo(least, results[0].Similarity, report);

        // The text without a warp shows that font, size and place agree, so that the rest measures the warps.
        Assert.IsGreaterThanOrEqualTo(0.99, results.Single(static result => result.Name == nameof(TextWarpPreset.NoShape)).Similarity, report);
    }

    private static double[] Draw(Slide slide)
    {
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = Width, Height = Height, Backend = RasterBackendKind.Managed }, new RenderOptions { Fonts = TestFonts.Options });
        using RasterImage pixels = PixelConverter.Convert(image.Pixels, PixelFormat.Rgba32);
        double[] luma = new double[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<byte> row = pixels.GetRowSpan(y);
            for (int x = 0; x < Width; x++)
            {
                luma[(y * Width) + x] = (0.2126 * row[4 * x]) + (0.7152 * row[(4 * x) + 1]) + (0.0722 * row[(4 * x) + 2]);
            }
        }

        return luma;
    }

    // The mean SSIM (Wang et al. 2004) over windows of 8 by 8 pixels, every 4 pixels.
    private static double GetSimilarity(double[] first, double[] second, int left, int top, int width, int height)
    {
        double sum = 0;
        int windows = 0;
        for (int y = top; y + 8 <= Math.Min(top + height, Height); y += 4)
        {
            for (int x = left; x + 8 <= Math.Min(left + width, Width); x += 4)
            {
                (double a, double b, double aa, double bb, double ab) = (0, 0, 0, 0, 0);
                for (int i = 0; i < 64; i++)
                {
                    int at = ((y + (i / 8)) * Width) + x + (i % 8);
                    double p = first[at];
                    double q = second[at];
                    (a, b, aa, bb, ab) = (a + p, b + q, aa + (p * p), bb + (q * q), ab + (p * q));
                }

                (a, b) = (a / 64, b / 64);
                sum += ((2 * a * b) + 6.5025) * ((2 * ((ab / 64) - (a * b))) + 58.5225) / (((a * a) + (b * b) + 6.5025) * ((aa / 64) - (a * a) + (bb / 64) - (b * b) + 58.5225));
                windows++;
            }
        }

        return sum / windows;
    }
}
