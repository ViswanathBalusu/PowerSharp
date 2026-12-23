// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Tables.Visual;

/// <summary>The corpus decks and PowerPoint renders of the table visual tests, and their comparison (RR-TBL-016, TR-TBL-002, TR-TBL-007).</summary>
internal static class TableVisuals
{
    /// <summary>How far a fill may be from PowerPoint's, of 255.</summary>
    public const int FillLimit = 2;

    /// <summary>How far a pixel at an edge may be from the most similar one beside it: less than half of the contrast of black on white.</summary>
    public const int EdgeLimit = 125;

    /// <summary>The smallest SSIM of the fills and borders of a table. An exception has a name, a measured value and a reason where it is used.</summary>
    public const double SsimLimit = 0.98;

    public const int Width = PowerPointRenders.Width;

    public const int Height = PowerPointRenders.Height;

    /// <summary>The luma of a picture.</summary>
    public static double[] Luma(RgbaImage image)
    {
        double[] luma = new double[Width * Height];
        for (int i = 0; i < luma.Length; i++)
        {
            luma[i] = (0.2126 * image.Pixels[4 * i]) + (0.7152 * image.Pixels[(4 * i) + 1]) + (0.0722 * image.Pixels[(4 * i) + 2]);
        }

        return luma;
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

        double[] Part(double[] luma)
        {
            double[] part = new double[columns * rows];
            for (int j = 0; j < rows; j++)
            {
                Array.Copy(luma, ((minY + j) * Width) + minX, part, j * columns, columns);
            }

            return part;
        }

        return PowerSharp.Testing.Imaging.Ssim.Compute(Part(x), Part(y), columns, rows);
    }

    /// <summary>
    /// Compares the fills and borders of a part of two pictures without text. A fill must have PowerPoint's color to the rounding; a pixel at an edge must have a similar one beside it,
    /// because PowerPoint draws a line of 1.33 pixels as one pixel and we cover two in part; and the SSIM must reach its limit, which finds a line that is missing or out of place.
    /// </summary>
    public static IReadOnlyList<string> FindFillFaults(RgbaImage reference, RgbaImage ours, int left, int top, int width, int height, int fillLimit, double ssimLimit)
    {
        List<string> faults = [];
        FlatAreaComparison areas = FlatAreas.Compare(reference.Crop(left, top, width, height), ours.Crop(left, top, width, height));
        if (areas.FlatDifference > fillLimit)
        {
            faults.Add($"a fill is {areas.FlatDifference} of 255 away");
        }

        if (areas.EdgeDifference > EdgeLimit)
        {
            faults.Add($"a line is {areas.EdgeDifference} of 255 away");
        }

        double score = Ssim(Luma(ours), Luma(reference), left, top, width, height);
        if (score < ssimLimit)
        {
            faults.Add(string.Create(CultureInfo.InvariantCulture, $"SSIM {score:F4}"));
        }

        return faults;
    }

    /// <summary>Gives a cell one fault, to prove that a comparison finds it.</summary>
    public static void Spoil(TableCell cell, string fault)
    {
        switch (fault)
        {
            case "place":
                // One pixel.
                cell.Format.MarginLeft = Length.FromPoints(7.95);
                return;
            case "anchor":
                cell.Format.Anchor = cell.Format.Anchor == TextAnchor.Center ? TextAnchor.Top : TextAnchor.Center;
                return;
            case "direction":
                cell.Format.Vertical = VerticalTextKind.Horizontal;
                return;
        }

        foreach (Run run in cell.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            RunProperties properties = run.Properties;
            switch (fault)
            {
                case "size":
                    properties.Size = Length.FromPoints(properties.Size!.Value.ToPoints() + 0.5);
                    break;
                case "bold":
                    properties.Bold = true;
                    break;
                case "font":
                    properties.Latin = new TextFont("Times New Roman");
                    break;
                case "similar font":
                    properties.Latin = new TextFont("Verdana");
                    break;
                case "color":
                    properties.Fill = Fill.Solid(ColorSpec.FromSrgb(0xC0, 0x40, 0x00));
                    break;
                case "gray":
                    properties.Fill = Fill.Solid(ColorSpec.FromSrgb(0x40, 0x40, 0x40));
                    break;
                case "missing word":
                    run.Text = run.Text == "R1 C1" ? "R1" : run.Text;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(fault), fault, "Unknown fault.");
            }
        }
    }

    /// <summary>Writes the render, the reference and their difference beside each other in the folder of the test results.</summary>
    public static void WriteDiff(TestContext context, string name, RgbaImage ours, RgbaImage reference)
    {
        string folder = Path.Combine(context.TestRunResultsDirectory ?? Path.GetTempPath(), "table-visual");
        _ = Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), TestPng.Write(SideBySide.Compose(reference, ours, Heatmap.Draw(reference, ours))));
    }
}
